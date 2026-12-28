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
                    item.Breaks.Count(breakRecord => breakRecord.Status == BreakStatus.Completed || breakRecord.Status == BreakStatus.Corrected),
                    item.Notes))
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
                        0,
                        null))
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
                    item.Breaks.Count(breakRecord => breakRecord.Status == BreakStatus.Completed || breakRecord.Status == BreakStatus.Corrected),
                    item.Notes))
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

        attendance.MapGet("/{sessionId:guid}/events", async (
            Guid sessionId,
            ClaimsPrincipal principal,
            AlFaresDbContext db,
            CancellationToken cancellationToken) =>
        {
            if (!TryGetCompanyId(principal, out var companyId))
                return Results.Unauthorized();

            var exists = await db.AttendanceSessions.AsNoTracking()
                .AnyAsync(item => item.Id == sessionId && item.Employee.CompanyId == companyId, cancellationToken);
            if (!exists)
                return Results.NotFound();

            var events = await db.AttendanceEvents.AsNoTracking()
                .Where(item => item.AttendanceSessionId == sessionId)
                .OrderBy(item => item.OccurredAtUtc)
                .Select(item => new AttendanceEventHistoryItem(
                    item.Id,
                    item.EventType,
                    item.OccurredAtUtc,
                    item.Source,
                    item.RecordedByUserId,
                    item.CorrectionReason))
                .ToListAsync(cancellationToken);

            return Results.Ok(events);
        })
        .RequireAuthorization(policy => policy.RequireRole(AppRoles.Manager, AppRoles.Accountant, AppRoles.Supervisor))
        .WithName("GetAttendanceSessionEvents");

        attendance.MapPost("/employees/{employeeId:guid}/manual", async (
            Guid employeeId,
            ManualAttendanceRequest request,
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
                    ["reason"] = ["سبب التسجيل اليدوي مطلوب ولا يزيد عن 500 حرف."]
                });

            if (request.WorkDate == default)
                return Results.ValidationProblem(new Dictionary<string, string[]>
                {
                    ["workDate"] = ["تاريخ يوم العمل مطلوب."]
                });

            var source = principal.IsInRole(AppRoles.Manager)
                ? AttendanceSource.Administrator
                : AttendanceSource.Supervisor;

            await using var transaction = await db.Database.BeginTransactionAsync(
                IsolationLevel.Serializable, cancellationToken);

            var employee = await db.Employees
                .Include(item => item.Company)
                .FirstOrDefaultAsync(item =>
                    item.Id == employeeId
                    && item.CompanyId == companyId
                    && item.Status == EmploymentStatus.Active,
                    cancellationToken);
            if (employee is null)
                return Results.NotFound(new { message = "العامل غير موجود أو غير نشط." });

            TimeZoneInfo timeZone;
            try
            {
                timeZone = TimeZoneInfo.FindSystemTimeZoneById(employee.Company.TimeZoneId);
            }
            catch (TimeZoneNotFoundException)
            {
                return Results.Problem(title: "Company timezone is not configured", statusCode: 500);
            }

            var cairoToday = PeriodLockService.ToLocalDate(DateTimeOffset.UtcNow, timeZone);
            if (request.WorkDate > cairoToday)
                return Results.ValidationProblem(new Dictionary<string, string[]>
                {
                    ["workDate"] = ["لا يمكن تسجيل حضور ليوم مستقبلي."]
                });

            if (await PeriodLockService.IsEmployeeDateLockedAsync(db, companyId, employeeId, request.WorkDate, cancellationToken))
                return Results.Conflict(new { message = "لا يمكن تسجيل حضور في تاريخ يتبع فترة رواتب معتمدة أو مدفوعة." });

            DateTimeOffset checkInUtc;
            DateTimeOffset? checkOutUtc = null;
            try
            {
                checkInUtc = PeriodLockService.ConvertLocalDateTimeToUtc(request.WorkDate, request.CheckInLocalTime, timeZone);
                if (request.CheckOutLocalTime is { } checkOutLocal)
                {
                    var checkOutDate = request.CheckOutNextDay ? request.WorkDate.AddDays(1) : request.WorkDate;
                    checkOutUtc = PeriodLockService.ConvertLocalDateTimeToUtc(checkOutDate, checkOutLocal, timeZone);
                }
            }
            catch (InvalidOperationException ex)
            {
                return Results.ValidationProblem(new Dictionary<string, string[]>
                {
                    ["time"] = [ex.Message]
                });
            }

            if (checkOutUtc.HasValue)
            {
                if (checkOutUtc.Value < checkInUtc)
                    return Results.ValidationProblem(new Dictionary<string, string[]>
                    {
                        ["checkOutLocalTime"] = ["وقت الانصراف لا يمكن أن يسبق وقت الحضور. فعّل خيار «اليوم التالي» للوردية الليلية."]
                    });

                if ((checkOutUtc.Value - checkInUtc) > TimeSpan.FromHours(24))
                    return Results.ValidationProblem(new Dictionary<string, string[]>
                    {
                        ["checkOutLocalTime"] = ["مدة جلسة الحضور الواحدة لا يمكن أن تتجاوز 24 ساعة."]
                    });
            }
            else
            {
                var hasOpenSession = await db.AttendanceSessions.AnyAsync(
                    item => item.EmployeeId == employeeId && item.CheckOutUtc == null,
                    cancellationToken);
                if (hasOpenSession)
                    return Results.Conflict(new { message = "يوجد سجل حضور مفتوح للعامل بالفعل. أغلقه أو حدّد وقت انصراف للسجل اليدوي." });
            }

            var schedule = await GetScheduleForDateAsync(db, employeeId, companyId, request.WorkDate, cancellationToken);
            var status = await ComputeAttendanceStatusAsync(
                db, employeeId, request.WorkDate, schedule?.IsRestDay == true, schedule?.StartTime, checkInUtc, timeZone, cancellationToken);

            var session = new AttendanceSession
            {
                Id = Guid.NewGuid(),
                EmployeeId = employeeId,
                Employee = employee,
                WorkDate = request.WorkDate,
                ShiftCode = schedule?.ShiftCode,
                WorkShiftId = schedule?.WorkShiftId,
                ScheduledStartLocal = schedule?.StartTime,
                ScheduledEndLocal = schedule?.EndTime,
                ExpectedPaidHours = schedule?.ExpectedPaidHours,
                IsOvernightShift = schedule?.IsOvernight ?? request.CheckOutNextDay,
                Status = status,
                CheckInUtc = checkInUtc,
                CheckOutUtc = checkOutUtc,
                CheckInSource = source,
                CheckOutSource = checkOutUtc.HasValue ? source : null,
                CheckInRecordedByUserId = actorId,
                CheckOutRecordedByUserId = checkOutUtc.HasValue ? actorId : null,
                Notes = reason
            };

            session.Events.Add(new AttendanceEvent
            {
                Id = Guid.NewGuid(),
                AttendanceSessionId = session.Id,
                AttendanceSession = session,
                EventType = AttendanceEventType.CheckIn,
                OccurredAtUtc = checkInUtc,
                Source = source,
                RecordedByUserId = actorId,
                CorrectionReason = reason
            });

            if (checkOutUtc.HasValue)
            {
                session.Events.Add(new AttendanceEvent
                {
                    Id = Guid.NewGuid(),
                    AttendanceSessionId = session.Id,
                    AttendanceSession = session,
                    EventType = AttendanceEventType.CheckOut,
                    OccurredAtUtc = checkOutUtc.Value,
                    Source = source,
                    RecordedByUserId = actorId,
                    CorrectionReason = reason
                });
            }

            db.AttendanceSessions.Add(session);
            db.AuditLogs.Add(new AuditLog
            {
                Id = Guid.NewGuid(),
                ActorUserId = actorId,
                EntityName = "AttendanceSession",
                EntityId = session.Id.ToString(),
                Action = "ManualRecorded",
                Reason = reason,
                AfterJson = JsonSerializer.Serialize(new
                {
                    employeeId,
                    session.WorkDate,
                    session.CheckInUtc,
                    session.CheckOutUtc,
                    session.Status,
                    source
                })
            });

            try
            {
                await db.SaveChangesAsync(cancellationToken);
                await transaction.CommitAsync(cancellationToken);
            }
            catch (Exception exception) when (
                PostgresErrorHelper.HasError(exception, PostgresErrorCodes.UniqueViolation)
                || PostgresErrorHelper.HasError(exception, "40001"))
            {
                await PostgresErrorHelper.SafeRollbackAsync(transaction);
                return Results.Conflict(new { message = "تعارض متزامن مع جلسة حضور مفتوحة للعامل؛ حدّث السجل وحاول مرة أخرى." });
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
        })
        .RequireAuthorization(policy => policy.RequireRole(AppRoles.Manager, AppRoles.Supervisor))
        .WithName("RecordManualAttendance");

        attendance.MapPatch("/{sessionId:guid}", async (
            Guid sessionId,
            CorrectAttendanceSessionRequest request,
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
                    ["reason"] = ["سبب تعديل وقت الحضور/الانصراف مطلوب ولا يزيد عن 500 حرف."]
                });

            if (request.CheckInLocalTime is null && request.CheckOutLocalTime is null && !request.ClearCheckOut)
                return Results.ValidationProblem(new Dictionary<string, string[]>
                {
                    ["time"] = ["حدّد وقت الحضور أو وقت الانصراف المراد تعديله."]
                });

            if (request.ClearCheckOut && request.CheckOutLocalTime is not null)
                return Results.ValidationProblem(new Dictionary<string, string[]>
                {
                    ["checkOutLocalTime"] = ["لا يمكن مسح وقت الانصراف وتحديده في نفس الطلب."]
                });

            var source = principal.IsInRole(AppRoles.Manager)
                ? AttendanceSource.Administrator
                : AttendanceSource.Supervisor;

            await using var transaction = await db.Database.BeginTransactionAsync(
                IsolationLevel.Serializable, cancellationToken);

            var session = await db.AttendanceSessions
                .Include(item => item.Employee)
                    .ThenInclude(employee => employee.Company)
                .Include(item => item.Breaks)
                .FirstOrDefaultAsync(item =>
                    item.Id == sessionId && item.Employee.CompanyId == companyId,
                    cancellationToken);

            if (session is null)
                return Results.NotFound();

            if (await PeriodLockService.IsEmployeeDateLockedAsync(db, companyId, session.EmployeeId, session.WorkDate, cancellationToken))
                return Results.Conflict(new { message = "لا يمكن تعديل سجل حضور داخل فترة رواتب معتمدة أو مدفوعة." });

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
                session.WorkDate,
                session.CheckInUtc,
                session.CheckOutUtc,
                session.Status,
                session.Notes
            };

            DateTimeOffset? newCheckInUtc = session.CheckInUtc;
            DateTimeOffset? newCheckOutUtc = session.CheckOutUtc;

            try
            {
                if (request.CheckInLocalTime is { } checkInLocal)
                    newCheckInUtc = PeriodLockService.ConvertLocalDateTimeToUtc(session.WorkDate, checkInLocal, timeZone);

                if (request.ClearCheckOut)
                    newCheckOutUtc = null;
                else if (request.CheckOutLocalTime is { } checkOutLocal)
                {
                    var checkOutDate = request.CheckOutNextDay ? session.WorkDate.AddDays(1) : session.WorkDate;
                    newCheckOutUtc = PeriodLockService.ConvertLocalDateTimeToUtc(checkOutDate, checkOutLocal, timeZone);
                }
            }
            catch (InvalidOperationException ex)
            {
                return Results.ValidationProblem(new Dictionary<string, string[]>
                {
                    ["time"] = [ex.Message]
                });
            }

            if (newCheckInUtc is null)
                return Results.ValidationProblem(new Dictionary<string, string[]>
                {
                    ["checkInLocalTime"] = ["وقت الحضور مطلوب."]
                });

            if (newCheckOutUtc.HasValue)
            {
                if (newCheckOutUtc.Value < newCheckInUtc.Value)
                    return Results.ValidationProblem(new Dictionary<string, string[]>
                    {
                        ["checkOutLocalTime"] = ["وقت الانصراف لا يمكن أن يسبق وقت الحضور. فعّل خيار «اليوم التالي» للوردية الليلية."]
                    });

                if ((newCheckOutUtc.Value - newCheckInUtc.Value) > TimeSpan.FromHours(24))
                    return Results.ValidationProblem(new Dictionary<string, string[]>
                    {
                        ["checkOutLocalTime"] = ["مدة جلسة الحضور الواحدة لا يمكن أن تتجاوز 24 ساعة."]
                    });

                if (session.Breaks.Any(b => b.Status == BreakStatus.Open))
                    return Results.Conflict(new { message = "توجد فترة خروج مفتوحة في هذه الجلسة؛ أنهِها أو صحّحها من شاشة الغداء والاستئذان قبل إغلاق الانصراف." });
            }
            else
            {
                var otherOpenExists = await db.AttendanceSessions.AnyAsync(
                    item => item.EmployeeId == session.EmployeeId
                        && item.Id != session.Id
                        && item.CheckOutUtc == null,
                    cancellationToken);
                if (otherOpenExists)
                    return Results.Conflict(new { message = "توجد جلسة حضور مفتوحة أخرى للعامل، لا يمكن إعادة فتح هذه الجلسة." });
            }

            var checkInChanged = newCheckInUtc != session.CheckInUtc;
            var checkOutChanged = newCheckOutUtc != session.CheckOutUtc;

            var scheduledStart = session.ScheduledStartLocal;
            var isRestDay = session.Status == AttendanceStatus.RestDay;
            if (scheduledStart is null && !isRestDay)
            {
                var schedule = await GetScheduleForDateAsync(db, session.EmployeeId, companyId, session.WorkDate, cancellationToken);
                if (schedule is not null)
                {
                    isRestDay = schedule.IsRestDay;
                    scheduledStart = schedule.StartTime;
                    session.ScheduledStartLocal = schedule.StartTime;
                    session.ScheduledEndLocal = schedule.EndTime;
                    session.ExpectedPaidHours ??= schedule.ExpectedPaidHours;
                }
            }

            var newStatus = await ComputeAttendanceStatusAsync(
                db, session.EmployeeId, session.WorkDate, isRestDay, scheduledStart, newCheckInUtc.Value, timeZone, cancellationToken);

            session.CheckInUtc = newCheckInUtc;
            session.CheckOutUtc = newCheckOutUtc;
            session.Status = newStatus;
            session.Notes = reason;
            if (checkInChanged)
            {
                session.CheckInSource = source;
                session.CheckInRecordedByUserId = actorId;
                db.AttendanceEvents.Add(new AttendanceEvent
                {
                    Id = Guid.NewGuid(),
                    AttendanceSessionId = session.Id,
                    AttendanceSession = session,
                    EventType = AttendanceEventType.CheckIn,
                    OccurredAtUtc = newCheckInUtc.Value,
                    Source = source,
                    RecordedByUserId = actorId,
                    CorrectionReason = reason
                });
            }

            if (checkOutChanged)
            {
                session.CheckOutSource = newCheckOutUtc.HasValue ? source : null;
                session.CheckOutRecordedByUserId = newCheckOutUtc.HasValue ? actorId : null;
                if (newCheckOutUtc.HasValue)
                {
                    db.AttendanceEvents.Add(new AttendanceEvent
                    {
                        Id = Guid.NewGuid(),
                        AttendanceSessionId = session.Id,
                        AttendanceSession = session,
                        EventType = AttendanceEventType.CheckOut,
                        OccurredAtUtc = newCheckOutUtc.Value,
                        Source = source,
                        RecordedByUserId = actorId,
                        CorrectionReason = reason
                    });
                }
            }

            db.AuditLogs.Add(new AuditLog
            {
                Id = Guid.NewGuid(),
                ActorUserId = actorId,
                EntityName = "AttendanceSession",
                EntityId = session.Id.ToString(),
                Action = "Corrected",
                Reason = reason,
                BeforeJson = JsonSerializer.Serialize(beforeSnapshot),
                AfterJson = JsonSerializer.Serialize(new
                {
                    session.WorkDate,
                    session.CheckInUtc,
                    session.CheckOutUtc,
                    session.Status,
                    session.Notes,
                    source
                })
            });

            try
            {
                await db.SaveChangesAsync(cancellationToken);
                await transaction.CommitAsync(cancellationToken);
            }
            catch (Exception exception) when (
                PostgresErrorHelper.HasError(exception, PostgresErrorCodes.UniqueViolation)
                || PostgresErrorHelper.HasError(exception, "40001"))
            {
                await PostgresErrorHelper.SafeRollbackAsync(transaction);
                return Results.Conflict(new { message = "تم تعديل سجل الحضور بالتزامن؛ حدّث السجل وحاول مرة أخرى." });
            }

            return Results.Ok(new AttendanceResult(
                session.Id,
                session.EmployeeId,
                session.Employee.FullName,
                session.WorkDate,
                session.CheckInUtc,
                session.CheckOutUtc,
                session.Status,
                session.CheckInSource,
                session.CheckOutSource,
                session.ScheduledStartLocal,
                session.ScheduledEndLocal));
        })
        .RequireAuthorization(policy => policy.RequireRole(AppRoles.Manager, AppRoles.Supervisor))
        .WithName("CorrectAttendanceSession");
    }

    private static async Task<AttendanceStatus> ComputeAttendanceStatusAsync(
        AlFaresDbContext db,
        Guid employeeId,
        DateOnly workDate,
        bool isRestDay,
        TimeOnly? scheduledStartLocal,
        DateTimeOffset checkInUtc,
        TimeZoneInfo timeZone,
        CancellationToken cancellationToken)
    {
        if (isRestDay)
            return AttendanceStatus.RestDay;

        if (scheduledStartLocal is null)
            return AttendanceStatus.Present;

        var salaryPolicy = await db.EmployeeSalaryRules.AsNoTracking()
            .Where(item => item.EmployeeId == employeeId
                && item.EffectiveFrom <= workDate
                && (item.EffectiveTo == null || item.EffectiveTo >= workDate))
            .OrderByDescending(item => item.EffectiveFrom)
            .FirstOrDefaultAsync(cancellationToken);

        if (salaryPolicy is null)
            return AttendanceStatus.Present;

        var scheduledStart = workDate.ToDateTime(scheduledStartLocal.Value, DateTimeKind.Unspecified);
        if (timeZone.IsInvalidTime(scheduledStart))
            return AttendanceStatus.Present;

        var scheduledStartUtc = TimeZoneInfo.ConvertTimeToUtc(scheduledStart, timeZone);
        var latestOnTimeUtc = scheduledStartUtc.AddMinutes(salaryPolicy.GraceMinutes);
        return checkInUtc.UtcDateTime > latestOnTimeUtc
            ? AttendanceStatus.Late
            : AttendanceStatus.Present;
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
        if (await PeriodLockService.IsEmployeeDateLockedAsync(db, companyId, employeeId, workDate, cancellationToken))
            return Results.Conflict(new { message = "لا يمكن تسجيل حضور في تاريخ يتبع فترة رواتب معتمدة أو مدفوعة." });

        var status = await ComputeAttendanceStatusAsync(
            db, employeeId, workDate, schedule?.IsRestDay == true, schedule?.StartTime, now, timeZone, cancellationToken);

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
