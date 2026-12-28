using System.Data;
using System.Security.Claims;
using System.Text.Json;
using AlFares.Api.Data;
using AlFares.Api.Domain;
using AlFares.Api.Services;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace AlFares.Api.Endpoints;

public static partial class AttendanceEndpoints
{
    private static void MapAttendanceBreakEndpoints(RouteGroupBuilder attendance)
    {
        attendance.MapGet("/breaks", async (
            DateOnly? workDate,
            ClaimsPrincipal principal,
            AlFaresDbContext db,
            CancellationToken cancellationToken) =>
        {
            if (!TryGetCompanyId(principal, out var companyId))
                return Results.Unauthorized();

            var isStaff = principal.IsInRole(AppRoles.Manager) || principal.IsInRole(AppRoles.Supervisor);
            var isEmployee = principal.IsInRole(AppRoles.Employee);
            if (!isStaff && !isEmployee)
                return Results.Forbid();

            var company = await db.Companies.AsNoTracking()
                .FirstOrDefaultAsync(item => item.Id == companyId, cancellationToken);
            if (company is null)
                return Results.Forbid();

            DateOnly targetDate;
            if (workDate is { } suppliedDate)
                targetDate = suppliedDate;
            else
            {
                var timeZone = TimeZoneInfo.FindSystemTimeZoneById(company.TimeZoneId);
                targetDate = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(DateTimeOffset.UtcNow, timeZone).DateTime);
            }

            var query = db.BreakRecords.AsNoTracking()
                .Where(item => item.AttendanceSession.Employee.CompanyId == companyId
                    && item.AttendanceSession.WorkDate == targetDate);

            if (isEmployee && !isStaff)
            {
                if (!TryGetEmployeeId(principal, out var employeeId))
                    return Results.Forbid();
                query = query.Where(item => item.AttendanceSession.EmployeeId == employeeId);
            }

            var rows = await query.OrderByDescending(item => item.StartedAtUtc)
                .Select(item => new AttendanceBreakListItem(
                    item.Id, item.AttendanceSessionId, item.AttendanceSession.EmployeeId,
                    item.AttendanceSession.Employee.EmployeeCode, item.AttendanceSession.Employee.FullName,
                    item.AttendanceSession.WorkDate, item.Type, item.Status, item.StartedAtUtc,
                    item.EndedAtUtc, item.IsPaid, item.Reason))
                .ToListAsync(cancellationToken);

            return Results.Ok(rows);
        })
        .RequireAuthorization(policy => policy.RequireRole(AppRoles.Manager, AppRoles.Supervisor, AppRoles.Employee))
        .WithName("ListAttendanceBreaks");

        attendance.MapPost("/{sessionId:guid}/breaks/start", async (
            Guid sessionId,
            StartBreakRequest request,
            ClaimsPrincipal principal,
            AlFaresDbContext db,
            CancellationToken cancellationToken) =>
        {
            if (!TryGetCompanyId(principal, out var companyId)
                || !TryGetActorId(principal, out var actorId))
                return Results.Unauthorized();

            if (!Enum.IsDefined(request.Type))
                return Results.ValidationProblem(new Dictionary<string, string[]>
                {
                    ["type"] = ["نوع الاستراحة غير صحيح."]
                });

            if (request.Reason?.Length > 500)
                return Results.ValidationProblem(new Dictionary<string, string[]>
                {
                    ["reason"] = ["سبب الاستراحة لا يزيد عن 500 حرف."]
                });

            await using var transaction = await db.Database.BeginTransactionAsync(
                IsolationLevel.Serializable, cancellationToken);

            var session = await db.AttendanceSessions
                .Include(item => item.Employee)
                .FirstOrDefaultAsync(item =>
                    item.Id == sessionId && item.Employee.CompanyId == companyId,
                    cancellationToken);

            if (session is null)
                return Results.NotFound();

            if (session.CheckOutUtc is not null)
                return Results.Conflict(new { message = "لا يمكن تسجيل خروج أثناء جلسة حضور مغلقة." });

            if (!CanAccessEmployeeSession(principal, session.EmployeeId))
                return Results.Forbid();

            if (await db.BreakRecords.AnyAsync(
                item => item.AttendanceSessionId == sessionId && item.Status == BreakStatus.Open,
                cancellationToken))
                return Results.Conflict(new { message = "يوجد خروج مفتوح بالفعل. سجّل العودة أولاً." });

            var policy = await db.EmployeeSalaryRules
                .Where(item => item.EmployeeId == session.EmployeeId
                    && item.EffectiveFrom <= session.WorkDate
                    && (item.EffectiveTo == null || item.EffectiveTo >= session.WorkDate))
                .OrderByDescending(item => item.EffectiveFrom)
                .FirstOrDefaultAsync(cancellationToken);

            var isPaid = request.Type switch
            {
                BreakType.Lunch => policy?.LunchIsPaid ?? false,
                BreakType.PersonalPermission => policy?.PersonalPermissionIsPaid ?? false,
                BreakType.OfficialMission => true,
                _ => false
            };

            var now = DateTimeOffset.UtcNow;
            var breakRecord = new BreakRecord
            {
                Id = Guid.NewGuid(),
                AttendanceSessionId = session.Id,
                AttendanceSession = session,
                Type = request.Type,
                Status = BreakStatus.Open,
                StartedAtUtc = now,
                IsPaid = isPaid,
                Reason = string.IsNullOrWhiteSpace(request.Reason) ? null : request.Reason.Trim(),
                RecordedByUserId = actorId
            };

            db.BreakRecords.Add(breakRecord);
            db.AuditLogs.Add(new AuditLog
            {
                Id = Guid.NewGuid(),
                ActorUserId = actorId,
                EntityName = "BreakRecord",
                EntityId = breakRecord.Id.ToString(),
                Action = "Started",
                Reason = breakRecord.Reason
            });

            try
            {
                await db.SaveChangesAsync(cancellationToken);
                await transaction.CommitAsync(cancellationToken);
            }
            catch (Exception exception) when (
                PostgresErrorHelper.HasError(
                    exception, PostgresErrorCodes.UniqueViolation, "IX_break_records_OneOpenPerSession"))
            {
                await PostgresErrorHelper.SafeRollbackAsync(transaction);
                return Results.Conflict(new { message = "يوجد خروج مفتوح بالفعل لهذه الجلسة؛ سجّل العودة أولاً." });
            }
            catch (Exception exception) when (PostgresErrorHelper.HasError(exception, "40001"))
            {
                await PostgresErrorHelper.SafeRollbackAsync(transaction);
                return Results.Conflict(new { message = "تغيرت حالة جلسة الحضور بالتزامن؛ حدّث السجل وحاول مرة أخرى." });
            }

            return Results.Created(
                $"/api/attendance/{sessionId}/breaks/{breakRecord.Id}",
                ToBreakResponse(breakRecord));
        })
        .WithName("StartAttendanceBreak");

        attendance.MapPost("/{sessionId:guid}/breaks/{breakId:guid}/end", async (
            Guid sessionId,
            Guid breakId,
            ClaimsPrincipal principal,
            AlFaresDbContext db,
            CancellationToken cancellationToken) =>
        {
            if (!TryGetCompanyId(principal, out var companyId)
                || !TryGetActorId(principal, out var actorId))
                return Results.Unauthorized();

            await using var transaction = await db.Database.BeginTransactionAsync(
                IsolationLevel.Serializable, cancellationToken);

            var breakRecord = await db.BreakRecords
                .Include(item => item.AttendanceSession)
                .ThenInclude(item => item.Employee)
                .FirstOrDefaultAsync(item =>
                    item.Id == breakId
                    && item.AttendanceSessionId == sessionId
                    && item.AttendanceSession.Employee.CompanyId == companyId,
                    cancellationToken);

            if (breakRecord is null)
                return Results.NotFound();

            if (!CanAccessEmployeeSession(principal, breakRecord.AttendanceSession.EmployeeId))
                return Results.Forbid();

            if (breakRecord.Status != BreakStatus.Open || breakRecord.EndedAtUtc is not null)
                return Results.Conflict(new { message = "فترة الخروج دي مغلقة بالفعل أو تم إلغاؤها." });

            var now = DateTimeOffset.UtcNow;
            if (now < breakRecord.StartedAtUtc)
                return Results.Conflict(new { message = "وقت العودة لا يمكن أن يسبق وقت الخروج." });

            breakRecord.EndedAtUtc = now;
            breakRecord.Status = BreakStatus.Completed;

            db.AuditLogs.Add(new AuditLog
            {
                Id = Guid.NewGuid(),
                ActorUserId = actorId,
                EntityName = "BreakRecord",
                EntityId = breakRecord.Id.ToString(),
                Action = "Completed"
            });

            try
            {
                await db.SaveChangesAsync(cancellationToken);
                await transaction.CommitAsync(cancellationToken);
            }
            catch (Exception exception) when (PostgresErrorHelper.HasError(exception, "40001"))
            {
                await PostgresErrorHelper.SafeRollbackAsync(transaction);
                return Results.Conflict(new { message = "تم إنهاء الاستراحة بالتزامن؛ حدّث السجل قبل المتابعة." });
            }

            return Results.Ok(ToBreakResponse(breakRecord));
        })
        .WithName("EndAttendanceBreak");

        attendance.MapPatch("/{sessionId:guid}/breaks/{breakId:guid}", async (
            Guid sessionId,
            Guid breakId,
            CorrectBreakRequest request,
            ClaimsPrincipal principal,
            AlFaresDbContext db,
            CancellationToken cancellationToken) =>
        {
            if (!TryGetCompanyId(principal, out var companyId)
                || !TryGetActorId(principal, out var actorId))
                return Results.Unauthorized();

            var reason = request.Reason?.Trim();
            if (string.IsNullOrWhiteSpace(reason) || reason.Length > 500)
                return Results.ValidationProblem(new Dictionary<string, string[]>
                {
                    ["reason"] = ["سبب تصحيح فترة الخروج مطلوب ولا يزيد عن 500 حرف."]
                });

            if (request.Type.HasValue && !Enum.IsDefined(request.Type.Value))
                return Results.ValidationProblem(new Dictionary<string, string[]>
                {
                    ["type"] = ["نوع الاستراحة غير صحيح."]
                });

            await using var transaction = await db.Database.BeginTransactionAsync(
                IsolationLevel.Serializable, cancellationToken);

            var breakRecord = await db.BreakRecords
                .Include(item => item.AttendanceSession)
                    .ThenInclude(session => session.Employee)
                        .ThenInclude(employee => employee.Company)
                .FirstOrDefaultAsync(item =>
                    item.Id == breakId
                    && item.AttendanceSessionId == sessionId
                    && item.AttendanceSession.Employee.CompanyId == companyId,
                    cancellationToken);

            if (breakRecord is null)
                return Results.NotFound();

            var session = breakRecord.AttendanceSession;
            if (await PeriodLockService.IsEmployeeDateLockedAsync(db, companyId, session.EmployeeId, session.WorkDate, cancellationToken))
                return Results.Conflict(new { message = "لا يمكن تعديل فترة خروج داخل فترة رواتب معتمدة أو مدفوعة." });

            TimeZoneInfo timeZone;
            try
            {
                timeZone = TimeZoneInfo.FindSystemTimeZoneById(session.Employee.Company.TimeZoneId);
            }
            catch (TimeZoneNotFoundException)
            {
                return Results.Problem(title: "Company timezone is not configured", statusCode: 500);
            }

            var beforeSnapshot = new
            {
                breakRecord.Type,
                breakRecord.Status,
                breakRecord.StartedAtUtc,
                breakRecord.EndedAtUtc,
                breakRecord.IsPaid,
                breakRecord.Reason
            };

            if (request.CancelBreak)
            {
                breakRecord.Status = BreakStatus.Cancelled;
                breakRecord.Reason = reason;
            }
            else
            {
                DateTimeOffset newStart = breakRecord.StartedAtUtc;
                DateTimeOffset? newEnd = breakRecord.EndedAtUtc;

                try
                {
                    if (request.StartedLocalTime is { } startLocal)
                        newStart = PeriodLockService.ConvertLocalDateTimeToUtc(session.WorkDate, startLocal, timeZone);

                    if (request.EndedLocalTime is { } endLocal)
                    {
                        var endDate = request.EndedNextDay ? session.WorkDate.AddDays(1) : session.WorkDate;
                        newEnd = PeriodLockService.ConvertLocalDateTimeToUtc(endDate, endLocal, timeZone);
                    }
                }
                catch (InvalidOperationException ex)
                {
                    return Results.ValidationProblem(new Dictionary<string, string[]>
                    {
                        ["time"] = [ex.Message]
                    });
                }

                if (newEnd.HasValue && newEnd.Value < newStart)
                    return Results.ValidationProblem(new Dictionary<string, string[]>
                    {
                        ["endedLocalTime"] = ["وقت العودة لا يمكن أن يسبق وقت الخروج."]
                    });

                if (request.Type is { } newType && newType != breakRecord.Type)
                {
                    var policy = await db.EmployeeSalaryRules.AsNoTracking()
                        .Where(item => item.EmployeeId == session.EmployeeId
                            && item.EffectiveFrom <= session.WorkDate
                            && (item.EffectiveTo == null || item.EffectiveTo >= session.WorkDate))
                        .OrderByDescending(item => item.EffectiveFrom)
                        .FirstOrDefaultAsync(cancellationToken);

                    breakRecord.Type = newType;
                    breakRecord.IsPaid = newType switch
                    {
                        BreakType.Lunch => policy?.LunchIsPaid ?? false,
                        BreakType.PersonalPermission => policy?.PersonalPermissionIsPaid ?? false,
                        BreakType.OfficialMission => true,
                        _ => false
                    };
                }

                breakRecord.StartedAtUtc = newStart;
                breakRecord.EndedAtUtc = newEnd;
                if (newEnd.HasValue)
                    breakRecord.Status = BreakStatus.Corrected;
                breakRecord.Reason = reason;
            }

            db.AuditLogs.Add(new AuditLog
            {
                Id = Guid.NewGuid(),
                ActorUserId = actorId,
                EntityName = "BreakRecord",
                EntityId = breakRecord.Id.ToString(),
                Action = request.CancelBreak ? "Cancelled" : "Corrected",
                Reason = reason,
                BeforeJson = JsonSerializer.Serialize(beforeSnapshot),
                AfterJson = JsonSerializer.Serialize(new
                {
                    breakRecord.Type,
                    breakRecord.Status,
                    breakRecord.StartedAtUtc,
                    breakRecord.EndedAtUtc,
                    breakRecord.IsPaid,
                    breakRecord.Reason
                })
            });

            try
            {
                await db.SaveChangesAsync(cancellationToken);
                await transaction.CommitAsync(cancellationToken);
            }
            catch (Exception exception) when (
                PostgresErrorHelper.HasError(exception, "40001")
                || PostgresErrorHelper.HasError(exception, PostgresErrorCodes.UniqueViolation))
            {
                await PostgresErrorHelper.SafeRollbackAsync(transaction);
                return Results.Conflict(new { message = "تم تعديل الاستراحة بالتزامن؛ حدّث السجل وحاول مرة أخرى." });
            }

            return Results.Ok(ToBreakResponse(breakRecord));
        })
        .RequireAuthorization(policy => policy.RequireRole(AppRoles.Manager, AppRoles.Supervisor))
        .WithName("CorrectAttendanceBreak");
    }

    private static BreakResponse ToBreakResponse(BreakRecord record) =>
        new(
            record.Id,
            record.AttendanceSessionId,
            record.Type,
            record.Status,
            record.StartedAtUtc,
            record.EndedAtUtc,
            record.IsPaid,
            record.Reason);
}
