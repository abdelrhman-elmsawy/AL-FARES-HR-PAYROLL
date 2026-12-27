using System.Data;
using System.Security.Claims;
using AlFares.Api.Data;
using AlFares.Api.Domain;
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
