using System.Data;
using System.Security.Claims;
using System.Text.Json;
using AlFares.Api.Data;
using AlFares.Api.Domain;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace AlFares.Api.Endpoints;

public static partial class AttendanceEndpoints
{
    private static void MapAttendanceSessionEndpoints(RouteGroupBuilder attendance)
    {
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
}
