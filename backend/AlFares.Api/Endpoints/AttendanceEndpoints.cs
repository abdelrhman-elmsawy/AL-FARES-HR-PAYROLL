using System.Data;
using System.Security.Claims;
using System.Text.Json;
using AlFares.Api.Data;
using AlFares.Api.Domain;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace AlFares.Api.Endpoints;

public static class AttendanceEndpoints
{
    public static IEndpointRouteBuilder MapAttendanceEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var managerGroup = endpoints.MapGroup("/api/employees")
            .WithTags("Attendance PIN")
            .RequireAuthorization(policy => policy.RequireRole(AppRoles.Manager));

        managerGroup.MapPut("/{employeeId:guid}/attendance-pin", async (
            Guid employeeId,
            SetAttendancePinRequest request,
            ClaimsPrincipal principal,
            AlFaresDbContext db,
            IPasswordHasher<EmployeeAttendancePin> hasher,
            CancellationToken cancellationToken) =>
        {
            if (!TryGetCompanyId(principal, out var companyId)
                || !TryGetActorId(principal, out var actorId))
                return Results.Unauthorized();

            if (request.Pin is null || request.Pin.Length != 6 || request.Pin.Any(character => character is < '0' or > '9'))
                return Results.ValidationProblem(new Dictionary<string, string[]>
                {
                    ["pin"] = ["الرقم السري يجب أن يتكون من 6 أرقام."]
                });

            var employee = await db.Employees.FirstOrDefaultAsync(
                item => item.Id == employeeId && item.CompanyId == companyId && item.Status == EmploymentStatus.Active,
                cancellationToken);
            if (employee is null)
                return Results.NotFound();

            var pinRecord = await db.EmployeeAttendancePins
                .FirstOrDefaultAsync(item => item.EmployeeId == employeeId, cancellationToken);

            if (pinRecord is null)
            {
                pinRecord = new EmployeeAttendancePin
                {
                    Id = Guid.NewGuid(),
                    EmployeeId = employee.Id,
                    Employee = employee,
                    PinHash = string.Empty
                };
                db.EmployeeAttendancePins.Add(pinRecord);
            }

            pinRecord.PinHash = hasher.HashPassword(pinRecord, request.Pin);
            pinRecord.IsActive = true;
            pinRecord.FailedAttempts = 0;
            pinRecord.LockedUntilUtc = null;
            pinRecord.UpdatedAtUtc = DateTimeOffset.UtcNow;

            db.AuditLogs.Add(new AuditLog
            {
                Id = Guid.NewGuid(),
                ActorUserId = actorId,
                EntityName = "EmployeeAttendancePin",
                EntityId = employeeId.ToString(),
                Action = "SetOrReset",
                Reason = "Manager set or reset the shared-device attendance PIN."
            });

            try
            {
                await db.SaveChangesAsync(cancellationToken);
            }
            catch (Exception exception) when (
                PostgresErrorHelper.HasError(exception, PostgresErrorCodes.UniqueViolation))
            {
                return Results.Conflict(new { message = "تم إعداد الرقم السري لهذا العامل بالتزامن؛ حدّث السجل قبل المتابعة." });
            }

            return Results.NoContent();
        }).WithName("SetEmployeeAttendancePin");

        var attendance = endpoints.MapGroup("/api/attendance")
            .WithTags("Attendance")
            .RequireAuthorization();

        attendance.MapGet("/daily", async (
            DateOnly? workDate,
            ClaimsPrincipal principal,
            AlFaresDbContext db,
            CancellationToken cancellationToken) =>
        {
            if (!TryGetCompanyId(principal, out var companyId))
                return Results.Unauthorized();

            var company = await db.Companies.AsNoTracking()
                .FirstOrDefaultAsync(item => item.Id == companyId, cancellationToken);
            if (company is null)
                return Results.Forbid();

            DateOnly targetDate;
            if (workDate is { } suppliedDate)
            {
                targetDate = suppliedDate;
            }
            else
            {
                TimeZoneInfo timeZone;
                try
                {
                    timeZone = TimeZoneInfo.FindSystemTimeZoneById(company.TimeZoneId);
                }
                catch (TimeZoneNotFoundException)
                {
                    return Results.Problem(title: "Company timezone is not configured", statusCode: 500);
                }

                targetDate = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(DateTimeOffset.UtcNow, timeZone).DateTime);
            }

            var employees = await db.Employees
                .AsNoTracking()
                .Where(item => item.CompanyId == companyId && item.Status == EmploymentStatus.Active)
                .OrderBy(item => item.FullName)
                .Select(item => new
                {
                    item.Id,
                    item.EmployeeCode,
                    item.FullName
                })
                .ToListAsync(cancellationToken);

            var employeeIds = employees.Select(item => item.Id).ToArray();
            var sessions = await db.AttendanceSessions
                .AsNoTracking()
                .Where(item => employeeIds.Contains(item.EmployeeId) && item.WorkDate == targetDate)
                .OrderBy(item => item.CheckInUtc)
                .Select(item => new DailyAttendanceItem(
                    item.Id,
                    item.EmployeeId,
                    item.Employee.EmployeeCode,
                    item.Employee.FullName,
                    item.WorkDate,
                    item.CheckInUtc,
                    item.CheckOutUtc,
                    item.Status,
                    item.CheckInSource,
                    item.CheckOutSource,
                    item.ScheduledStartLocal,
                    item.ScheduledEndLocal,
                    item.Breaks.Count(breakRecord => breakRecord.Status == BreakStatus.Open),
                    item.Breaks.Count(breakRecord => breakRecord.Status == BreakStatus.Completed)))
                .ToListAsync(cancellationToken);

            // The domain permits multiple work sessions per employee/day. The daily
            // dashboard has one row per employee, so show the active session when present;
            // otherwise show the most recent completed session. The report endpoint retains all sessions.
            var sessionByEmployee = sessions
                .GroupBy(item => item.EmployeeId)
                .ToDictionary(
                    group => group.Key,
                    group => group
                        .OrderByDescending(item => item.CheckOutUtc is null)
                        .ThenByDescending(item => item.CheckInUtc)
                        .First());
            var rows = employees.Select(employee =>
                sessionByEmployee.TryGetValue(employee.Id, out var session)
                    ? session
                    : new DailyAttendanceItem(
                        null,
                        employee.Id,
                        employee.EmployeeCode,
                        employee.FullName,
                        targetDate,
                        null,
                        null,
                        null,
                        null,
                        null,
                        null,
                        null,
                        0,
                        0))
                .ToList();

            return Results.Ok(new DailyAttendanceResponse(targetDate, rows));
        })
        .RequireAuthorization(policy => policy.RequireRole(AppRoles.Manager, AppRoles.Accountant, AppRoles.Supervisor))
        .WithName("GetDailyAttendance");

        attendance.MapGet("/report", async (
            DateOnly? from,
            DateOnly? to,
            ClaimsPrincipal principal,
            AlFaresDbContext db,
            CancellationToken cancellationToken) =>
        {
            if (!TryGetCompanyId(principal, out var companyId))
                return Results.Unauthorized();
            if (from is null || to is null || from.Value > to.Value)
                return Results.ValidationProblem(new Dictionary<string, string[]>
                {
                    ["dateRange"] = ["حدد تاريخ بداية ونهاية صحيحين للتقرير."]
                });
            if (to.Value.DayNumber - from.Value.DayNumber > 30)
                return Results.ValidationProblem(new Dictionary<string, string[]>
                {
                    ["dateRange"] = ["نطاق تقرير الحضور لا يمكن أن يتجاوز 31 يومًا في المرة الواحدة."]
                });

            var rows = await db.AttendanceSessions.AsNoTracking()
                .Where(item => item.Employee.CompanyId == companyId
                    && item.WorkDate >= from.Value
                    && item.WorkDate <= to.Value)
                .OrderBy(item => item.WorkDate)
                .ThenBy(item => item.Employee.FullName)
                .Select(item => new AttendanceReportItem(
                    item.Id,
                    item.EmployeeId,
                    item.Employee.EmployeeCode,
                    item.Employee.FullName,
                    item.WorkDate,
                    item.CheckInUtc,
                    item.CheckOutUtc,
                    item.Status,
                    item.ScheduledStartLocal,
                    item.ScheduledEndLocal))
                .ToListAsync(cancellationToken);

            return Results.Ok(rows);
        })
        .RequireAuthorization(policy => policy.RequireRole(AppRoles.Manager, AppRoles.Accountant, AppRoles.Supervisor))
        .WithName("GetAttendanceReport");

        attendance.MapGet("/me", async (
            ClaimsPrincipal principal,
            AlFaresDbContext db,
            CancellationToken cancellationToken) =>
        {
            if (!TryGetCompanyId(principal, out var companyId)
                || !TryGetEmployeeId(principal, out var employeeId))
                return Results.Forbid();

            var company = await db.Companies.AsNoTracking()
                .FirstOrDefaultAsync(item => item.Id == companyId, cancellationToken);
            if (company is null)
                return Results.Forbid();

            var timeZone = TimeZoneInfo.FindSystemTimeZoneById(company.TimeZoneId);
            var today = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(DateTimeOffset.UtcNow, timeZone).DateTime);
            var session = await db.AttendanceSessions
                .AsNoTracking()
                .Where(item => item.EmployeeId == employeeId
                    && item.Employee.CompanyId == companyId
                    && item.WorkDate == today)
                .OrderByDescending(item => item.CheckInUtc)
                .Select(item => new DailyAttendanceItem(
                    item.Id,
                    item.EmployeeId,
                    item.Employee.EmployeeCode,
                    item.Employee.FullName,
                    item.WorkDate,
                    item.CheckInUtc,
                    item.CheckOutUtc,
                    item.Status,
                    item.CheckInSource,
                    item.CheckOutSource,
                    item.ScheduledStartLocal,
                    item.ScheduledEndLocal,
                    item.Breaks.Count(breakRecord => breakRecord.Status == BreakStatus.Open),
                    item.Breaks.Count(breakRecord => breakRecord.Status == BreakStatus.Completed)))
                .FirstOrDefaultAsync(cancellationToken);

            return session is null ? Results.NoContent() : Results.Ok(session);
        })
        .RequireAuthorization(policy => policy.RequireRole(AppRoles.Employee))
        .WithName("GetMyTodayAttendance");

        attendance.MapPost("/me/check-in", async (
            ClaimsPrincipal principal,
            AlFaresDbContext db,
            CancellationToken cancellationToken) =>
        {
            if (!TryGetCompanyId(principal, out var companyId)
                || !TryGetEmployeeId(principal, out var employeeId)
                || !TryGetActorId(principal, out var actorId))
                return Results.Forbid();

            return await CheckInAsync(
                employeeId, companyId, actorId, AttendanceSource.EmployeeAccount,
                db, cancellationToken);
        })
        .RequireAuthorization(policy => policy.RequireRole(AppRoles.Employee))
        .WithName("EmployeeCheckIn");

        attendance.MapPost("/me/check-out", async (
            ClaimsPrincipal principal,
            AlFaresDbContext db,
            CancellationToken cancellationToken) =>
        {
            if (!TryGetCompanyId(principal, out var companyId)
                || !TryGetEmployeeId(principal, out var employeeId)
                || !TryGetActorId(principal, out var actorId))
                return Results.Forbid();

            return await CheckOutAsync(
                employeeId, companyId, actorId, AttendanceSource.EmployeeAccount,
                db, cancellationToken);
        })
        .RequireAuthorization(policy => policy.RequireRole(AppRoles.Employee))
        .WithName("EmployeeCheckOut");

        attendance.MapPost("/employees/{employeeId:guid}/check-in", async (
            Guid employeeId,
            ClaimsPrincipal principal,
            AlFaresDbContext db,
            CancellationToken cancellationToken) =>
        {
            if (!TryGetCompanyId(principal, out var companyId)
                || !TryGetActorId(principal, out var actorId))
                return Results.Unauthorized();

            var source = principal.IsInRole(AppRoles.Manager)
                ? AttendanceSource.Administrator
                : AttendanceSource.Supervisor;

            return await CheckInAsync(employeeId, companyId, actorId, source, db, cancellationToken);
        })
        .RequireAuthorization(policy => policy.RequireRole(AppRoles.Manager, AppRoles.Supervisor))
        .WithName("StaffCheckIn");

        attendance.MapPost("/employees/{employeeId:guid}/check-out", async (
            Guid employeeId,
            ClaimsPrincipal principal,
            AlFaresDbContext db,
            CancellationToken cancellationToken) =>
        {
            if (!TryGetCompanyId(principal, out var companyId)
                || !TryGetActorId(principal, out var actorId))
                return Results.Unauthorized();

            var source = principal.IsInRole(AppRoles.Manager)
                ? AttendanceSource.Administrator
                : AttendanceSource.Supervisor;

            return await CheckOutAsync(employeeId, companyId, actorId, source, db, cancellationToken);
        })
        .RequireAuthorization(policy => policy.RequireRole(AppRoles.Manager, AppRoles.Supervisor))
        .WithName("StaffCheckOut");

        attendance.MapPost("/shared/check-in", async (
            SharedAttendanceRequest request,
            ClaimsPrincipal principal,
            AlFaresDbContext db,
            IPasswordHasher<EmployeeAttendancePin> hasher,
            CancellationToken cancellationToken) =>
        {
            return await SharedDeviceAttendanceAsync(
                request, principal, db, hasher, isCheckIn: true, cancellationToken);
        })
        .RequireAuthorization(policy => policy.RequireRole(AppRoles.Manager, AppRoles.Supervisor))
        .RequireRateLimiting("shared_pin")
        .WithName("SharedDeviceCheckIn");

        attendance.MapPost("/shared/check-out", async (
            SharedAttendanceRequest request,
            ClaimsPrincipal principal,
            AlFaresDbContext db,
            IPasswordHasher<EmployeeAttendancePin> hasher,
            CancellationToken cancellationToken) =>
        {
            return await SharedDeviceAttendanceAsync(
                request, principal, db, hasher, isCheckIn: false, cancellationToken);
        })
        .RequireAuthorization(policy => policy.RequireRole(AppRoles.Manager, AppRoles.Supervisor))
        .RequireRateLimiting("shared_pin")
        .WithName("SharedDeviceCheckOut");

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

        return endpoints;
    }

    private static async Task<IResult> SharedDeviceAttendanceAsync(
        SharedAttendanceRequest request,
        ClaimsPrincipal principal,
        AlFaresDbContext db,
        IPasswordHasher<EmployeeAttendancePin> hasher,
        bool isCheckIn,
        CancellationToken cancellationToken)
    {
        if (!TryGetCompanyId(principal, out var companyId)
            || !TryGetActorId(principal, out var actorId))
            return Results.Unauthorized();

        var employeeCode = request.EmployeeCode?.Trim();
        if (string.IsNullOrWhiteSpace(employeeCode)
            || string.IsNullOrWhiteSpace(request.Pin)
            || request.Pin.Length != 6
            || request.Pin.Any(character => character is < '0' or > '9'))
            return Results.Unauthorized();

        var employee = await db.Employees.FirstOrDefaultAsync(item =>
            item.CompanyId == companyId
            && item.EmployeeCode == employeeCode
            && item.Status == EmploymentStatus.Active,
            cancellationToken);

        if (employee is null)
            return Results.Unauthorized();

        var pinRecord = await db.EmployeeAttendancePins
            .FirstOrDefaultAsync(item => item.EmployeeId == employee.Id, cancellationToken);

        if (pinRecord is null || !pinRecord.IsActive)
            return Results.Unauthorized();

        var now = DateTimeOffset.UtcNow;
        if (pinRecord.LockedUntilUtc is { } lockedUntil && lockedUntil > now)
            return Results.Problem(
                title: "PIN temporarily locked",
                detail: "تم إيقاف استخدام الرقم السري مؤقتًا بعد محاولات غير صحيحة.",
                statusCode: StatusCodes.Status429TooManyRequests);

        var verification = hasher.VerifyHashedPassword(pinRecord, pinRecord.PinHash, request.Pin);
        if (verification == PasswordVerificationResult.Failed)
        {
            await db.EmployeeAttendancePins
                .Where(item => item.Id == pinRecord.Id
                    && item.IsActive
                    && item.PinHash == pinRecord.PinHash)
                .ExecuteUpdateAsync(setters => setters
                    .SetProperty(item => item.FailedAttempts,
                        item => item.FailedAttempts >= 4 ? 0 : item.FailedAttempts + 1)
                    .SetProperty(item => item.LockedUntilUtc,
                        item => item.FailedAttempts >= 4 ? now.AddMinutes(15) : item.LockedUntilUtc)
                    .SetProperty(item => item.UpdatedAtUtc, now),
                    cancellationToken);

            return Results.Unauthorized();
        }

        var successfulPinUpdate = db.EmployeeAttendancePins
            .Where(item => item.Id == pinRecord.Id
                && item.IsActive
                && item.PinHash == pinRecord.PinHash
                && (item.LockedUntilUtc == null || item.LockedUntilUtc <= now));

        var updatedPinRows = verification == PasswordVerificationResult.SuccessRehashNeeded
            ? await successfulPinUpdate.ExecuteUpdateAsync(setters => setters
                .SetProperty(item => item.PinHash, hasher.HashPassword(pinRecord, request.Pin))
                .SetProperty(item => item.FailedAttempts, 0)
                .SetProperty(item => item.LockedUntilUtc, (DateTimeOffset?)null)
                .SetProperty(item => item.UpdatedAtUtc, now), cancellationToken)
            : await successfulPinUpdate.ExecuteUpdateAsync(setters => setters
                .SetProperty(item => item.FailedAttempts, 0)
                .SetProperty(item => item.LockedUntilUtc, (DateTimeOffset?)null)
                .SetProperty(item => item.UpdatedAtUtc, now), cancellationToken);

        if (updatedPinRows == 0)
            return Results.Problem(
                title: "PIN temporarily locked",
                detail: "تم إيقاف استخدام الرقم السري مؤقتًا بعد محاولات غير صحيحة أو تغييره أثناء التحقق.",
                statusCode: StatusCodes.Status429TooManyRequests);

        return isCheckIn
            ? await CheckInAsync(employee.Id, companyId, actorId, AttendanceSource.SharedDevicePin, db, cancellationToken)
            : await CheckOutAsync(employee.Id, companyId, actorId, AttendanceSource.SharedDevicePin, db, cancellationToken);
    }

    private static async Task<IResult> CheckInAsync(
        Guid employeeId,
        Guid companyId,
        Guid actorId,
        AttendanceSource source,
        AlFaresDbContext db,
        CancellationToken cancellationToken)
    {
        var employee = await db.Employees
            .Include(item => item.Company)
            .FirstOrDefaultAsync(item =>
                item.Id == employeeId
                && item.CompanyId == companyId
                && item.Status == EmploymentStatus.Active,
                cancellationToken);

        if (employee is null)
            return Results.NotFound();

        if (await db.AttendanceSessions.AnyAsync(
            item => item.EmployeeId == employeeId && item.CheckOutUtc == null,
            cancellationToken))
            return Results.Conflict(new { message = "يوجد سجل حضور مفتوح للعامل بالفعل." });

        var now = DateTimeOffset.UtcNow;
        TimeZoneInfo timeZone;
        try
        {
            timeZone = TimeZoneInfo.FindSystemTimeZoneById(employee.Company.TimeZoneId);
        }
        catch (TimeZoneNotFoundException)
        {
            return Results.Problem(
                title: "Company timezone is not configured",
                statusCode: StatusCodes.Status500InternalServerError);
        }

        var localNow = TimeZoneInfo.ConvertTime(now, timeZone);
        var localDate = DateOnly.FromDateTime(localNow.DateTime);
        var schedule = await ResolveScheduleAsync(db, employee.Id, companyId, localDate, localNow.TimeOfDay, cancellationToken);

        var workDate = schedule?.WorkDate ?? localDate;
        var salaryPolicy = await db.EmployeeSalaryRules
            .Where(item => item.EmployeeId == employeeId
                && item.EffectiveFrom <= workDate
                && (item.EffectiveTo == null || item.EffectiveTo >= workDate))
            .OrderByDescending(item => item.EffectiveFrom)
            .FirstOrDefaultAsync(cancellationToken);

        var status = schedule?.IsRestDay == true
            ? AttendanceStatus.RestDay
            : AttendanceStatus.Present;

        if (schedule is { IsRestDay: false, StartTime: not null } && salaryPolicy is not null)
        {
            var scheduledStart = schedule.WorkDate.ToDateTime(schedule.StartTime.Value, DateTimeKind.Unspecified);
            if (!timeZone.IsInvalidTime(scheduledStart))
            {
                var scheduledStartUtc = TimeZoneInfo.ConvertTimeToUtc(scheduledStart, timeZone);
                var latestOnTimeUtc = scheduledStartUtc.AddMinutes(salaryPolicy.GraceMinutes);
                if (now.UtcDateTime > latestOnTimeUtc)
                    status = AttendanceStatus.Late;
            }
        }

        var session = new AttendanceSession
        {
            Id = Guid.NewGuid(),
            EmployeeId = employeeId,
            Employee = employee,
            WorkDate = workDate,
            ShiftCode = schedule?.ShiftCode,
            WorkShiftId = schedule?.WorkShiftId,
            ScheduledStartLocal = schedule?.StartTime,
            ScheduledEndLocal = schedule?.EndTime,
            ExpectedPaidHours = schedule?.ExpectedPaidHours,
            IsOvernightShift = schedule?.IsOvernight ?? false,
            Status = status,
            CheckInUtc = now,
            CheckInSource = source,
            CheckInRecordedByUserId = actorId
        };

        session.Events.Add(new AttendanceEvent
        {
            Id = Guid.NewGuid(),
            AttendanceSessionId = session.Id,
            AttendanceSession = session,
            EventType = AttendanceEventType.CheckIn,
            OccurredAtUtc = now,
            Source = source,
            RecordedByUserId = actorId
        });

        db.AttendanceSessions.Add(session);
        db.AuditLogs.Add(new AuditLog
        {
            Id = Guid.NewGuid(),
            ActorUserId = actorId,
            EntityName = "AttendanceSession",
            EntityId = session.Id.ToString(),
            Action = "CheckIn",
            AfterJson = JsonSerializer.Serialize(new
            {
                employeeId,
                workDate,
                source,
                status,
                session.ScheduledStartLocal,
                session.IsOvernightShift
            })
        });

        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (Exception exception) when (
            PostgresErrorHelper.HasError(exception, PostgresErrorCodes.UniqueViolation))
        {
            return Results.Conflict(new { message = "تم تسجيل حضور مفتوح للعامل بالتزامن. حدّث السجل وحاول مرة أخرى." });
        }

        return Results.Created(
            $"/api/attendance/{session.Id}",
            new AttendanceResult(
                session.Id,
                employee.Id,
                employee.FullName,
                session.WorkDate,
                session.CheckInUtc,
                session.CheckOutUtc,
                session.Status,
                session.CheckInSource,
                session.CheckOutSource,
                session.ScheduledStartLocal,
                session.ScheduledEndLocal));
    }

    private static async Task<IResult> CheckOutAsync(
        Guid employeeId,
        Guid companyId,
        Guid actorId,
        AttendanceSource source,
        AlFaresDbContext db,
        CancellationToken cancellationToken)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(
            IsolationLevel.Serializable, cancellationToken);

        var session = await db.AttendanceSessions
            .Include(item => item.Employee)
            .FirstOrDefaultAsync(item =>
                item.EmployeeId == employeeId
                && item.Employee.CompanyId == companyId
                && item.CheckOutUtc == null,
                cancellationToken);

        if (session is null)
            return Results.Conflict(new { message = "لا يوجد سجل حضور مفتوح لتسجيل الانصراف." });

        if (await db.BreakRecords.AnyAsync(
            item => item.AttendanceSessionId == session.Id && item.Status == BreakStatus.Open,
            cancellationToken))
            return Results.Conflict(new { message = "يجب تسجيل العودة من الغداء أو الاستئذان قبل الانصراف." });

        var now = DateTimeOffset.UtcNow;
        if (session.CheckInUtc is null || now < session.CheckInUtc)
            return Results.Conflict(new { message = "وقت الانصراف غير صحيح." });

        session.CheckOutUtc = now;
        session.CheckOutSource = source;
        session.CheckOutRecordedByUserId = actorId;

        db.AttendanceEvents.Add(new AttendanceEvent
        {
            Id = Guid.NewGuid(),
            AttendanceSessionId = session.Id,
            AttendanceSession = session,
            EventType = AttendanceEventType.CheckOut,
            OccurredAtUtc = now,
            Source = source,
            RecordedByUserId = actorId
        });

        db.AuditLogs.Add(new AuditLog
        {
            Id = Guid.NewGuid(),
            ActorUserId = actorId,
            EntityName = "AttendanceSession",
            EntityId = session.Id.ToString(),
            Action = "CheckOut",
            AfterJson = JsonSerializer.Serialize(new { employeeId, source, checkOutUtc = now })
        });

        try
        {
            await db.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
        }
        catch (Exception exception) when (PostgresErrorHelper.HasError(exception, "40001"))
        {
            await PostgresErrorHelper.SafeRollbackAsync(transaction);
            return Results.Conflict(new { message = "تم تسجيل الانصراف بالتزامن؛ حدّث السجل قبل المتابعة." });
        }

        return Results.Ok(new AttendanceResult(
            session.Id,
            employeeId,
            session.Employee.FullName,
            session.WorkDate,
            session.CheckInUtc,
            session.CheckOutUtc,
            session.Status,
            session.CheckInSource,
            session.CheckOutSource,
            session.ScheduledStartLocal,
            session.ScheduledEndLocal));
    }

    private static async Task<ScheduleSnapshot?> ResolveScheduleAsync(
        AlFaresDbContext db,
        Guid employeeId,
        Guid companyId,
        DateOnly localDate,
        TimeSpan localTime,
        CancellationToken cancellationToken)
    {
        var previousDate = localDate.AddDays(-1);
        var previousSchedule = await GetScheduleForDateAsync(
            db, employeeId, companyId, previousDate, cancellationToken);

        if (previousSchedule is { IsRestDay: false, IsOvernight: true, EndTime: not null }
            && localTime < previousSchedule.EndTime.Value.ToTimeSpan())
            return previousSchedule;

        return await GetScheduleForDateAsync(db, employeeId, companyId, localDate, cancellationToken);
    }

    private static async Task<ScheduleSnapshot?> GetScheduleForDateAsync(
        AlFaresDbContext db,
        Guid employeeId,
        Guid companyId,
        DateOnly date,
        CancellationToken cancellationToken)
    {
        var dayOfWeek = (int)date.ToDateTime(TimeOnly.MinValue).DayOfWeek;

        var employeeSchedule = await db.EmployeeWorkSchedules
            .Include(item => item.WorkShift)
            .Where(item => item.EmployeeId == employeeId
                && item.DayOfWeek == dayOfWeek
                && item.EffectiveFrom <= date
                && (item.EffectiveTo == null || item.EffectiveTo >= date))
            .OrderByDescending(item => item.EffectiveFrom)
            .FirstOrDefaultAsync(cancellationToken);

        if (employeeSchedule is not null)
        {
            if (employeeSchedule.IsRestDay)
                return new ScheduleSnapshot(date, true, null, null, null, null, null, false);

            if (employeeSchedule.WorkShift is { } employeeShift)
                return new ScheduleSnapshot(
                    date, false, employeeShift.Id, employeeShift.Code,
                    employeeShift.StartTime, employeeShift.EndTime,
                    employeeShift.ExpectedPaidHours,
                    employeeShift.IsOvernight || employeeShift.EndTime <= employeeShift.StartTime);

            return new ScheduleSnapshot(
                date, false, null, null,
                employeeSchedule.StartTime, employeeSchedule.EndTime,
                employeeSchedule.ExpectedPaidHours,
                employeeSchedule.EndTime <= employeeSchedule.StartTime);
        }

        var companySchedule = await db.CompanyWorkSchedules
            .Include(item => item.WorkShift)
            .Where(item => item.CompanyId == companyId
                && item.DayOfWeek == dayOfWeek
                && item.EffectiveFrom <= date
                && (item.EffectiveTo == null || item.EffectiveTo >= date))
            .OrderByDescending(item => item.EffectiveFrom)
            .FirstOrDefaultAsync(cancellationToken);

        if (companySchedule is null)
            return null;

        if (!companySchedule.IsWorkDay || companySchedule.WorkShift is null)
            return new ScheduleSnapshot(date, true, null, null, null, null, null, false);

        var shift = companySchedule.WorkShift;
        return new ScheduleSnapshot(
            date, false, shift.Id, shift.Code,
            shift.StartTime, shift.EndTime,
            shift.ExpectedPaidHours,
            shift.IsOvernight || shift.EndTime <= shift.StartTime);
    }

    private static bool CanAccessEmployeeSession(ClaimsPrincipal principal, Guid employeeId)
    {
        if (principal.IsInRole(AppRoles.Manager) || principal.IsInRole(AppRoles.Supervisor))
            return true;

        return TryGetEmployeeId(principal, out var userEmployeeId) && userEmployeeId == employeeId;
    }

    private static bool TryGetCompanyId(ClaimsPrincipal principal, out Guid companyId) =>
        Guid.TryParse(principal.FindFirstValue("company_id"), out companyId);

    private static bool TryGetActorId(ClaimsPrincipal principal, out Guid actorId) =>
        Guid.TryParse(principal.FindFirstValue("sub"), out actorId);

    private static bool TryGetEmployeeId(ClaimsPrincipal principal, out Guid employeeId) =>
        Guid.TryParse(principal.FindFirstValue("employee_id"), out employeeId);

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

    public sealed record DailyAttendanceItem(
        Guid? Id,
        Guid EmployeeId,
        string EmployeeCode,
        string EmployeeName,
        DateOnly WorkDate,
        DateTimeOffset? CheckInUtc,
        DateTimeOffset? CheckOutUtc,
        AttendanceStatus? Status,
        AttendanceSource? CheckInSource,
        AttendanceSource? CheckOutSource,
        TimeOnly? ScheduledStartLocal,
        TimeOnly? ScheduledEndLocal,
        int OpenBreakCount,
        int CompletedBreakCount);
    public sealed record DailyAttendanceResponse(DateOnly WorkDate, IReadOnlyList<DailyAttendanceItem> Sessions);
    public sealed record AttendanceReportItem(
        Guid Id,
        Guid EmployeeId,
        string EmployeeCode,
        string EmployeeName,
        DateOnly WorkDate,
        DateTimeOffset? CheckInUtc,
        DateTimeOffset? CheckOutUtc,
        AttendanceStatus Status,
        TimeOnly? ScheduledStartLocal,
        TimeOnly? ScheduledEndLocal);
    public sealed record SetAttendancePinRequest(string? Pin);
    public sealed record SharedAttendanceRequest(string? EmployeeCode, string? Pin);
    public sealed record StartBreakRequest(BreakType Type, string? Reason);
    public sealed record AttendanceResult(
        Guid Id,
        Guid EmployeeId,
        string EmployeeName,
        DateOnly WorkDate,
        DateTimeOffset? CheckInUtc,
        DateTimeOffset? CheckOutUtc,
        AttendanceStatus Status,
        AttendanceSource? CheckInSource,
        AttendanceSource? CheckOutSource,
        TimeOnly? ScheduledStartLocal,
        TimeOnly? ScheduledEndLocal);
    public sealed record AttendanceBreakListItem(
        Guid Id, Guid AttendanceSessionId, Guid EmployeeId, string EmployeeCode,
        string EmployeeName, DateOnly WorkDate, BreakType Type, BreakStatus Status,
        DateTimeOffset StartedAtUtc, DateTimeOffset? EndedAtUtc, bool IsPaid, string? Reason);
    public sealed record BreakResponse(
        Guid Id,
        Guid AttendanceSessionId,
        BreakType Type,
        BreakStatus Status,
        DateTimeOffset StartedAtUtc,
        DateTimeOffset? EndedAtUtc,
        bool IsPaid,
        string? Reason);

    private sealed record ScheduleSnapshot(
        DateOnly WorkDate,
        bool IsRestDay,
        Guid? WorkShiftId,
        string? ShiftCode,
        TimeOnly? StartTime,
        TimeOnly? EndTime,
        decimal? ExpectedPaidHours,
        bool IsOvernight);
}
