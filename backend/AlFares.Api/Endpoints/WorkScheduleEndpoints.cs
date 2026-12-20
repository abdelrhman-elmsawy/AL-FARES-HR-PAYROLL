using System.Data;
using System.Security.Claims;
using AlFares.Api.Data;
using AlFares.Api.Domain;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace AlFares.Api.Endpoints;

public static class WorkScheduleEndpoints
{
    public static IEndpointRouteBuilder MapWorkScheduleEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var settings = endpoints.MapGroup("/api/settings")
            .WithTags("Work Schedules")
            .RequireAuthorization();

        settings.MapGet("/shifts", async (
            ClaimsPrincipal principal,
            AlFaresDbContext db,
            CancellationToken cancellationToken) =>
        {
            if (!TryGetCompanyId(principal, out var companyId))
                return Results.Unauthorized();

            var shiftEntities = await db.WorkShifts.AsNoTracking()
                .Where(item => item.CompanyId == companyId)
                .OrderBy(item => item.StartTime)
                .ThenBy(item => item.Name)
                .ToListAsync(cancellationToken);

            return Results.Ok(shiftEntities.Select(ToShiftResponse).ToList());
        })
        .RequireAuthorization(policy => policy.RequireRole(AppRoles.Manager, AppRoles.Accountant, AppRoles.Supervisor))
        .WithName("ListWorkShifts");

        settings.MapPost("/shifts", async (
            CreateWorkShiftRequest request,
            ClaimsPrincipal principal,
            AlFaresDbContext db,
            CancellationToken cancellationToken) =>
        {
            if (!TryGetCompanyId(principal, out var companyId)
                || !TryGetActorId(principal, out var actorId))
                return Results.Unauthorized();

            var code = request.Code?.Trim().ToUpperInvariant();
            var name = request.Name?.Trim();
            if (string.IsNullOrWhiteSpace(code) || code.Length > 40)
                return Validation("code", "كود الوردية مطلوب ولا يزيد عن 40 حرفًا.");
            if (string.IsNullOrWhiteSpace(name) || name.Length > 120)
                return Validation("name", "اسم الوردية مطلوب ولا يزيد عن 120 حرفًا.");
            if (request.ExpectedPaidHours is <= 0 or > 24)
                return Validation("expectedPaidHours", "ساعات العمل المدفوعة يجب أن تكون أكبر من صفر ولا تزيد عن 24.");
            if (request.EffectiveTo is { } endDate && endDate < request.EffectiveFrom)
                return Validation("effectiveTo", "تاريخ نهاية الوردية لا يمكن أن يسبق تاريخ البداية.");
            if (!request.IsOvernight && request.EndTime <= request.StartTime)
                return Validation("endTime", "وقت نهاية الوردية يجب أن يكون بعد وقت البداية، أو فعّل الوردية الليلية.");

            var duplicate = await db.WorkShifts.AnyAsync(
                item => item.CompanyId == companyId && item.Code == code,
                cancellationToken);
            if (duplicate)
                return Results.Conflict(new { message = "كود الوردية مستخدم بالفعل." });

            var company = await db.Companies.FirstOrDefaultAsync(item => item.Id == companyId, cancellationToken);
            if (company is null)
                return Results.Forbid();

            var shift = new WorkShift
            {
                Id = Guid.NewGuid(),
                CompanyId = companyId,
                Company = company,
                Code = code,
                Name = name,
                StartTime = request.StartTime,
                EndTime = request.EndTime,
                ExpectedPaidHours = request.ExpectedPaidHours,
                IsOvernight = request.IsOvernight,
                IsActive = true,
                EffectiveFrom = request.EffectiveFrom,
                EffectiveTo = request.EffectiveTo
            };

            db.WorkShifts.Add(shift);
            db.AuditLogs.Add(new AuditLog
            {
                Id = Guid.NewGuid(),
                ActorUserId = actorId,
                EntityName = "WorkShift",
                EntityId = shift.Id.ToString(),
                Action = "Created",
                AfterJson = System.Text.Json.JsonSerializer.Serialize(ToShiftResponse(shift))
            });
            try
            {
                await db.SaveChangesAsync(cancellationToken);
            }
            catch (Exception exception) when (
                PostgresErrorHelper.HasError(exception, PostgresErrorCodes.UniqueViolation))
            {
                return Results.Conflict(new { message = "كود الوردية مستخدم بالفعل." });
            }

            return Results.Created($"/api/settings/shifts/{shift.Id}", ToShiftResponse(shift));
        })
        .RequireAuthorization(policy => policy.RequireRole(AppRoles.Manager))
        .WithName("CreateWorkShift");

        settings.MapPut("/shifts/{shiftId:guid}", async (
            Guid shiftId,
            UpdateWorkShiftRequest request,
            ClaimsPrincipal principal,
            AlFaresDbContext db,
            CancellationToken cancellationToken) =>
        {
            if (!TryGetCompanyId(principal, out var companyId)
                || !TryGetActorId(principal, out var actorId))
                return Results.Unauthorized();

            var code = request.Code?.Trim().ToUpperInvariant();
            var name = request.Name?.Trim();
            if (string.IsNullOrWhiteSpace(code) || code.Length > 40)
                return Validation("code", "كود الوردية مطلوب ولا يزيد عن 40 حرفًا.");
            if (string.IsNullOrWhiteSpace(name) || name.Length > 120)
                return Validation("name", "اسم الوردية مطلوب ولا يزيد عن 120 حرفًا.");
            if (request.ExpectedPaidHours is <= 0 or > 24)
                return Validation("expectedPaidHours", "ساعات العمل المدفوعة يجب أن تكون أكبر من صفر ولا تزيد عن 24.");
            if (!request.IsOvernight && request.EndTime <= request.StartTime)
                return Validation("endTime", "وقت نهاية الوردية يجب أن يكون بعد وقت البداية، أو فعّل الوردية الليلية.");

            var shift = await db.WorkShifts.FirstOrDefaultAsync(
                item => item.Id == shiftId && item.CompanyId == companyId,
                cancellationToken);
            if (shift is null)
                return Results.NotFound();

            var duplicateCode = await db.WorkShifts.AnyAsync(
                item => item.CompanyId == companyId && item.Id != shiftId && item.Code == code,
                cancellationToken);
            if (duplicateCode)
                return Results.Conflict(new { message = "كود الوردية مستخدم بالفعل." });

            var before = new
            {
                shift.Code, shift.Name, shift.StartTime, shift.EndTime,
                shift.ExpectedPaidHours, shift.IsOvernight
            };
            shift.Code = code;
            shift.Name = name;
            shift.StartTime = request.StartTime;
            shift.EndTime = request.EndTime;
            shift.ExpectedPaidHours = request.ExpectedPaidHours;
            shift.IsOvernight = request.IsOvernight;

            db.AuditLogs.Add(new AuditLog
            {
                Id = Guid.NewGuid(),
                ActorUserId = actorId,
                EntityName = "WorkShift",
                EntityId = shift.Id.ToString(),
                Action = "Updated",
                BeforeJson = System.Text.Json.JsonSerializer.Serialize(before),
                AfterJson = System.Text.Json.JsonSerializer.Serialize(ToShiftResponse(shift))
            });
            try
            {
                await db.SaveChangesAsync(cancellationToken);
            }
            catch (Exception exception) when (
                PostgresErrorHelper.HasError(exception, PostgresErrorCodes.UniqueViolation))
            {
                return Results.Conflict(new { message = "كود الوردية مستخدم بالفعل." });
            }

            return Results.Ok(ToShiftResponse(shift));
        })
        .RequireAuthorization(policy => policy.RequireRole(AppRoles.Manager))
        .WithName("UpdateWorkShift");

        settings.MapPut("/shifts/{shiftId:guid}/status", async (
            Guid shiftId,
            SetWorkShiftStatusRequest request,
            ClaimsPrincipal principal,
            AlFaresDbContext db,
            CancellationToken cancellationToken) =>
        {
            if (!TryGetCompanyId(principal, out var companyId)
                || !TryGetActorId(principal, out var actorId))
                return Results.Unauthorized();

            var shift = await db.WorkShifts.FirstOrDefaultAsync(
                item => item.Id == shiftId && item.CompanyId == companyId,
                cancellationToken);
            if (shift is null)
                return Results.NotFound();

            if (!request.IsActive)
            {
                var companyTimeZoneId = await db.Companies.AsNoTracking()
                    .Where(item => item.Id == companyId)
                    .Select(item => item.TimeZoneId)
                    .FirstOrDefaultAsync(cancellationToken);
                var today = DateOnly.FromDateTime(DateTime.UtcNow);
                if (!string.IsNullOrWhiteSpace(companyTimeZoneId))
                {
                    try
                    {
                        var zone = TimeZoneInfo.FindSystemTimeZoneById(companyTimeZoneId);
                        today = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(DateTimeOffset.UtcNow, zone).DateTime);
                    }
                    catch (TimeZoneNotFoundException) { }
                    catch (InvalidTimeZoneException) { }
                }

                var usedByCompanySchedule = await db.CompanyWorkSchedules.AnyAsync(item =>
                    item.CompanyId == companyId
                    && item.WorkShiftId == shiftId
                    && (item.EffectiveTo == null || item.EffectiveTo >= today),
                    cancellationToken);
                var usedByEmployeeSchedule = await db.EmployeeWorkSchedules.AnyAsync(item =>
                    item.Employee.CompanyId == companyId
                    && item.WorkShiftId == shiftId
                    && (item.EffectiveTo == null || item.EffectiveTo >= today),
                    cancellationToken);
                if (usedByCompanySchedule || usedByEmployeeSchedule)
                    return Results.Conflict(new
                    {
                        message = "لا يمكن تعطيل الوردية لأنها مستخدمة في جدول دوام سارٍ أو مستقبلي. حدّث الجداول أولًا."
                    });
            }

            if (shift.IsActive == request.IsActive)
                return Results.NoContent();

            var previousState = shift.IsActive;
            shift.IsActive = request.IsActive;
            db.AuditLogs.Add(new AuditLog
            {
                Id = Guid.NewGuid(),
                ActorUserId = actorId,
                EntityName = "WorkShift",
                EntityId = shift.Id.ToString(),
                Action = request.IsActive ? "Activated" : "Deactivated",
                BeforeJson = System.Text.Json.JsonSerializer.Serialize(new { isActive = previousState }),
                AfterJson = System.Text.Json.JsonSerializer.Serialize(new { isActive = shift.IsActive })
            });
            await db.SaveChangesAsync(cancellationToken);
            return Results.NoContent();
        })
        .RequireAuthorization(policy => policy.RequireRole(AppRoles.Manager))
        .WithName("SetWorkShiftStatus");

        settings.MapGet("/company-work-schedule", async (
            DateOnly? effectiveDate,
            ClaimsPrincipal principal,
            AlFaresDbContext db,
            CancellationToken cancellationToken) =>
        {
            if (!TryGetCompanyId(principal, out var companyId))
                return Results.Unauthorized();

            var date = effectiveDate ?? DateOnly.FromDateTime(DateTime.UtcNow);
            var rows = await db.CompanyWorkSchedules.AsNoTracking()
                .Include(item => item.WorkShift)
                .Where(item => item.CompanyId == companyId
                    && item.EffectiveFrom <= date
                    && (item.EffectiveTo == null || item.EffectiveTo >= date))
                .OrderBy(item => item.DayOfWeek)
                .Select(item => new CompanyScheduleDayResponse(
                    item.DayOfWeek,
                    item.IsWorkDay,
                    item.WorkShiftId,
                    item.WorkShift == null ? null : item.WorkShift.Code,
                    item.WorkShift == null ? null : item.WorkShift.Name,
                    item.WorkShift == null ? null : item.WorkShift.StartTime,
                    item.WorkShift == null ? null : item.WorkShift.EndTime,
                    item.WorkShift == null ? null : item.WorkShift.ExpectedPaidHours,
                    item.EffectiveFrom,
                    item.EffectiveTo))
                .ToListAsync(cancellationToken);

            return Results.Ok(new CompanyScheduleResponse(date, rows));
        })
        .RequireAuthorization(policy => policy.RequireRole(AppRoles.Manager, AppRoles.Accountant, AppRoles.Supervisor))
        .WithName("GetCompanyWorkSchedule");

        settings.MapPut("/company-work-schedule", async (
            SaveCompanyScheduleRequest request,
            ClaimsPrincipal principal,
            AlFaresDbContext db,
            CancellationToken cancellationToken) =>
        {
            if (!TryGetCompanyId(principal, out var companyId)
                || !TryGetActorId(principal, out var actorId))
                return Results.Unauthorized();

            var errors = ValidateWeek(request.Days);
            if (errors.Count > 0)
                return Results.ValidationProblem(errors);

            var company = await db.Companies.FirstOrDefaultAsync(
                item => item.Id == companyId, cancellationToken);
            if (company is null)
                return Results.Forbid();

            var requestedShiftIds = request.Days
                .Where(day => day.IsWorkDay)
                .Select(day => day.WorkShiftId!.Value)
                .Distinct()
                .ToArray();

            var shifts = await db.WorkShifts
                .Where(item => item.CompanyId == companyId && item.IsActive
                    && requestedShiftIds.Contains(item.Id)
                    && item.EffectiveFrom <= request.EffectiveFrom
                    && (item.EffectiveTo == null || item.EffectiveTo >= request.EffectiveFrom))
                .ToDictionaryAsync(item => item.Id, cancellationToken);

            if (shifts.Count != requestedShiftIds.Length)
                return Validation("days", "يوجد وردية غير موجودة أو غير مفعّلة أو غير سارية في تاريخ بداية الجدول.");

            await using var transaction = await db.Database.BeginTransactionAsync(
                IsolationLevel.Serializable, cancellationToken);
            foreach (var day in request.Days)
            {
                var existing = await db.CompanyWorkSchedules
                    .Where(item => item.CompanyId == companyId
                        && item.DayOfWeek == day.DayOfWeek
                        && item.EffectiveFrom <= request.EffectiveFrom
                        && (item.EffectiveTo == null || item.EffectiveTo >= request.EffectiveFrom))
                    .OrderByDescending(item => item.EffectiveFrom)
                    .FirstOrDefaultAsync(cancellationToken);

                var nextSchedule = await db.CompanyWorkSchedules
                    .Where(item => item.CompanyId == companyId
                        && item.DayOfWeek == day.DayOfWeek
                        && item.EffectiveFrom > request.EffectiveFrom)
                    .OrderBy(item => item.EffectiveFrom)
                    .FirstOrDefaultAsync(cancellationToken);
                var effectiveTo = nextSchedule?.EffectiveFrom.AddDays(-1);

                if (existing is not null && existing.EffectiveFrom == request.EffectiveFrom)
                {
                    existing.IsWorkDay = day.IsWorkDay;
                    existing.WorkShiftId = day.IsWorkDay ? day.WorkShiftId : null;
                    existing.EffectiveTo = effectiveTo;
                    continue;
                }

                if (existing is not null)
                    existing.EffectiveTo = request.EffectiveFrom.AddDays(-1);

                db.CompanyWorkSchedules.Add(new CompanyWorkSchedule
                {
                    Id = Guid.NewGuid(),
                    CompanyId = companyId,
                    Company = company,
                    DayOfWeek = day.DayOfWeek,
                    WorkShiftId = day.IsWorkDay ? day.WorkShiftId : null,
                    IsWorkDay = day.IsWorkDay,
                    EffectiveFrom = request.EffectiveFrom,
                    EffectiveTo = effectiveTo
                });
            }

            db.AuditLogs.Add(new AuditLog
            {
                Id = Guid.NewGuid(),
                ActorUserId = actorId,
                EntityName = "CompanyWorkSchedule",
                EntityId = companyId.ToString(),
                Action = "Updated",
                Reason = $"Effective from {request.EffectiveFrom:yyyy-MM-dd}",
                AfterJson = System.Text.Json.JsonSerializer.Serialize(request.Days)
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
                return Results.Conflict(new { message = "تغير جدول العمل بالتزامن؛ حدّث الجدول وحاول مرة أخرى." });
            }

            return Results.NoContent();
        })
        .RequireAuthorization(policy => policy.RequireRole(AppRoles.Manager))
        .WithName("SaveCompanyWorkSchedule");

        var employees = endpoints.MapGroup("/api/employees")
            .WithTags("Employee Work Schedules")
            .RequireAuthorization(policy => policy.RequireRole(AppRoles.Manager, AppRoles.Accountant, AppRoles.Supervisor));

        employees.MapGet("/{employeeId:guid}/work-schedule", async (
            Guid employeeId,
            DateOnly? effectiveDate,
            ClaimsPrincipal principal,
            AlFaresDbContext db,
            CancellationToken cancellationToken) =>
        {
            if (!TryGetCompanyId(principal, out var companyId))
                return Results.Unauthorized();

            var employeeExists = await db.Employees.AnyAsync(
                item => item.Id == employeeId && item.CompanyId == companyId,
                cancellationToken);
            if (!employeeExists)
                return Results.NotFound();

            var companyTimeZoneId = await db.Companies.AsNoTracking()
                .Where(item => item.Id == companyId)
                .Select(item => item.TimeZoneId)
                .FirstOrDefaultAsync(cancellationToken);
            if (companyTimeZoneId is null)
                return Results.Forbid();

            var companyTimeZone = TimeZoneInfo.FindSystemTimeZoneById(companyTimeZoneId);
            var date = effectiveDate ?? DateOnly.FromDateTime(
                TimeZoneInfo.ConvertTime(DateTimeOffset.UtcNow, companyTimeZone).DateTime);
            var overrides = await db.EmployeeWorkSchedules.AsNoTracking()
                .Include(item => item.WorkShift)
                .Where(item => item.EmployeeId == employeeId
                    && item.EffectiveFrom <= date
                    && (item.EffectiveTo == null || item.EffectiveTo >= date))
                .OrderBy(item => item.DayOfWeek)
                .Select(item => new EmployeeScheduleDayResponse(
                    item.DayOfWeek,
                    item.IsRestDay,
                    item.WorkShiftId,
                    item.WorkShift == null ? null : item.WorkShift.Code,
                    item.WorkShift == null ? null : item.WorkShift.Name,
                    item.WorkShift == null ? item.StartTime : item.WorkShift.StartTime,
                    item.WorkShift == null ? item.EndTime : item.WorkShift.EndTime,
                    item.WorkShift == null ? item.ExpectedPaidHours : item.WorkShift.ExpectedPaidHours,
                    item.EffectiveFrom,
                    item.EffectiveTo))
                .ToListAsync(cancellationToken);

            return Results.Ok(new EmployeeScheduleResponse(employeeId, date, overrides));
        })
        .WithName("GetEmployeeWorkSchedule");

        employees.MapPut("/{employeeId:guid}/work-schedule", async (
            Guid employeeId,
            SaveEmployeeScheduleRequest request,
            ClaimsPrincipal principal,
            AlFaresDbContext db,
            CancellationToken cancellationToken) =>
        {
            if (!TryGetCompanyId(principal, out var companyId)
                || !TryGetActorId(principal, out var actorId))
                return Results.Unauthorized();

            var errors = ValidateEmployeeWeek(request.Days);
            if (errors.Count > 0)
                return Results.ValidationProblem(errors);

            var employee = await db.Employees.FirstOrDefaultAsync(
                item => item.Id == employeeId && item.CompanyId == companyId,
                cancellationToken);
            if (employee is null)
                return Results.NotFound();

            var shiftIds = request.Days.Where(day => !day.IsRestDay && day.WorkShiftId.HasValue)
                .Select(day => day.WorkShiftId!.Value).Distinct().ToArray();

            var shifts = await db.WorkShifts
                .Where(item => item.CompanyId == companyId && item.IsActive
                    && shiftIds.Contains(item.Id)
                    && item.EffectiveFrom <= request.EffectiveFrom
                    && (item.EffectiveTo == null || item.EffectiveTo >= request.EffectiveFrom))
                .ToDictionaryAsync(item => item.Id, cancellationToken);

            if (shifts.Count != shiftIds.Length)
                return Validation("days", "يوجد وردية غير موجودة أو غير مفعّلة أو غير سارية.");

            foreach (var day in request.Days.Where(item => !item.IsRestDay && !item.WorkShiftId.HasValue))
            {
                if (day.StartTime is null || day.EndTime is null
                    || day.ExpectedPaidHours is null or <= 0 or > 24)
                    return Validation("days", "اليوم المخصص يحتاج وقت بداية ونهاية وعدد ساعات مدفوعة صحيح.");
                if (day.IsOvernight != true && day.EndTime <= day.StartTime)
                    return Validation("days", "وقت نهاية الوردية المخصصة يجب أن يكون بعد البداية أو يتم تحديد أنها ليلية.");
            }

            await using var transaction = await db.Database.BeginTransactionAsync(
                IsolationLevel.Serializable, cancellationToken);
            foreach (var day in request.Days)
            {
                var existing = await db.EmployeeWorkSchedules
                    .Where(item => item.EmployeeId == employeeId
                        && item.DayOfWeek == day.DayOfWeek
                        && item.EffectiveFrom <= request.EffectiveFrom
                        && (item.EffectiveTo == null || item.EffectiveTo >= request.EffectiveFrom))
                    .OrderByDescending(item => item.EffectiveFrom)
                    .FirstOrDefaultAsync(cancellationToken);

                var shift = day.WorkShiftId is { } shiftId ? shifts[shiftId] : null;
                var startTime = day.IsRestDay ? new TimeOnly(9, 0) : shift?.StartTime ?? day.StartTime!.Value;
                var endTime = day.IsRestDay ? new TimeOnly(17, 0) : shift?.EndTime ?? day.EndTime!.Value;
                var paidHours = day.IsRestDay ? 8m : shift?.ExpectedPaidHours ?? day.ExpectedPaidHours!.Value;

                var nextSchedule = await db.EmployeeWorkSchedules
                    .Where(item => item.EmployeeId == employeeId
                        && item.DayOfWeek == day.DayOfWeek
                        && item.EffectiveFrom > request.EffectiveFrom)
                    .OrderBy(item => item.EffectiveFrom)
                    .FirstOrDefaultAsync(cancellationToken);
                var effectiveTo = nextSchedule?.EffectiveFrom.AddDays(-1);

                if (existing is not null && existing.EffectiveFrom == request.EffectiveFrom)
                {
                    existing.IsRestDay = day.IsRestDay;
                    existing.WorkShiftId = day.IsRestDay ? null : day.WorkShiftId;
                    existing.StartTime = startTime;
                    existing.EndTime = endTime;
                    existing.ExpectedPaidHours = paidHours;
                    existing.EffectiveTo = effectiveTo;
                    continue;
                }

                if (existing is not null)
                    existing.EffectiveTo = request.EffectiveFrom.AddDays(-1);

                db.EmployeeWorkSchedules.Add(new EmployeeWorkSchedule
                {
                    Id = Guid.NewGuid(),
                    EmployeeId = employeeId,
                    Employee = employee,
                    DayOfWeek = day.DayOfWeek,
                    WorkShiftId = day.IsRestDay ? null : day.WorkShiftId,
                    IsRestDay = day.IsRestDay,
                    StartTime = startTime,
                    EndTime = endTime,
                    ExpectedPaidHours = paidHours,
                    EffectiveFrom = request.EffectiveFrom,
                    EffectiveTo = effectiveTo
                });
            }

            db.AuditLogs.Add(new AuditLog
            {
                Id = Guid.NewGuid(),
                ActorUserId = actorId,
                EntityName = "EmployeeWorkSchedule",
                EntityId = employeeId.ToString(),
                Action = "Updated",
                Reason = $"Effective from {request.EffectiveFrom:yyyy-MM-dd}",
                AfterJson = System.Text.Json.JsonSerializer.Serialize(request.Days)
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
                return Results.Conflict(new { message = "تغير جدول الموظف بالتزامن؛ حدّث الجدول وحاول مرة أخرى." });
            }

            return Results.NoContent();
        })
        .RequireAuthorization(policy => policy.RequireRole(AppRoles.Manager))
        .WithName("SaveEmployeeWorkSchedule");

        return endpoints;
    }

    private static Dictionary<string, string[]> ValidateEmployeeWeek(
        IReadOnlyList<EmployeeScheduleDayRequest>? days)
    {
        var errors = new Dictionary<string, string[]>();
        if (days is null || days.Count != 7 || days.Select(day => day.DayOfWeek).Distinct().Count() != 7
            || days.Any(day => day.DayOfWeek is < 0 or > 6))
        {
            errors["days"] = ["يجب إرسال سبعة أيام مختلفة من الأسبوع (0 إلى 6)."];
            return errors;
        }

        foreach (var day in days)
        {
            if (day.IsRestDay && day.WorkShiftId is not null)
                errors[$"days[{day.DayOfWeek}].workShiftId"] = ["يوم الراحة لا يحتاج إلى وردية."];
        }

        return errors;
    }

    private static Dictionary<string, string[]> ValidateWeek(
        IReadOnlyList<ScheduleDayRequest>? days)
    {
        var errors = new Dictionary<string, string[]>();
        if (days is null || days.Count != 7 || days.Select(day => day.DayOfWeek).Distinct().Count() != 7
            || days.Any(day => day.DayOfWeek is < 0 or > 6))
        {
            errors["days"] = ["يجب إرسال سبعة أيام مختلفة من الأسبوع (0 إلى 6)."];
            return errors;
        }

        foreach (var day in days)
        {
            if (day.IsWorkDay && day.WorkShiftId is null)
            {
                errors[$"days[{day.DayOfWeek}].workShiftId"] = ["يجب تحديد وردية لكل يوم عمل في جدول الشركة."];
            }
            if (!day.IsWorkDay && day.WorkShiftId is not null)
            {
                errors[$"days[{day.DayOfWeek}].workShiftId"] = ["يوم الراحة لا يحتاج إلى وردية."];
            }
        }

        return errors;
    }

    private static Dictionary<string, string[]> ValidationErrors(string field, string message) =>
        new() { [field] = [message] };

    private static IResult Validation(string field, string message) =>
        Results.ValidationProblem(ValidationErrors(field, message));

    private static bool TryGetCompanyId(ClaimsPrincipal principal, out Guid companyId) =>
        Guid.TryParse(principal.FindFirstValue("company_id"), out companyId);

    private static bool TryGetActorId(ClaimsPrincipal principal, out Guid actorId) =>
        Guid.TryParse(principal.FindFirstValue("sub"), out actorId);

    private static WorkShiftResponse ToShiftResponse(WorkShift item) =>
        new(item.Id, item.Code, item.Name, item.StartTime, item.EndTime,
            item.ExpectedPaidHours, item.IsOvernight, item.IsActive, item.EffectiveFrom, item.EffectiveTo);

    public sealed record CreateWorkShiftRequest(
        string? Code, string? Name, TimeOnly StartTime, TimeOnly EndTime,
        decimal ExpectedPaidHours, bool IsOvernight, DateOnly EffectiveFrom, DateOnly? EffectiveTo);
    public sealed record SetWorkShiftStatusRequest(bool IsActive);
    public sealed record UpdateWorkShiftRequest(
        string? Code, string? Name, TimeOnly StartTime, TimeOnly EndTime,
        decimal ExpectedPaidHours, bool IsOvernight);
    public sealed record ScheduleDayRequest(
        int DayOfWeek, bool IsWorkDay, Guid? WorkShiftId,
        TimeOnly? StartTime = null, TimeOnly? EndTime = null,
        decimal? ExpectedPaidHours = null, bool? IsOvernight = null);
    public sealed record SaveCompanyScheduleRequest(DateOnly EffectiveFrom, IReadOnlyList<ScheduleDayRequest> Days);
    public sealed record SaveEmployeeScheduleRequest(DateOnly EffectiveFrom, IReadOnlyList<EmployeeScheduleDayRequest> Days);
    public sealed record EmployeeScheduleDayRequest(
        int DayOfWeek, bool IsRestDay, Guid? WorkShiftId,
        TimeOnly? StartTime = null, TimeOnly? EndTime = null,
        decimal? ExpectedPaidHours = null, bool? IsOvernight = null);
    public sealed record WorkShiftResponse(
        Guid Id, string Code, string Name, TimeOnly StartTime, TimeOnly EndTime,
        decimal ExpectedPaidHours, bool IsOvernight, bool IsActive, DateOnly EffectiveFrom, DateOnly? EffectiveTo);
    public sealed record CompanyScheduleDayResponse(
        int DayOfWeek, bool IsWorkDay, Guid? WorkShiftId, string? ShiftCode, string? ShiftName,
        TimeOnly? StartTime, TimeOnly? EndTime, decimal? ExpectedPaidHours,
        DateOnly EffectiveFrom, DateOnly? EffectiveTo);
    public sealed record CompanyScheduleResponse(DateOnly EffectiveDate, IReadOnlyList<CompanyScheduleDayResponse> Days);
    public sealed record EmployeeScheduleDayResponse(
        int DayOfWeek, bool IsRestDay, Guid? WorkShiftId, string? ShiftCode, string? ShiftName,
        TimeOnly StartTime, TimeOnly EndTime, decimal ExpectedPaidHours,
        DateOnly EffectiveFrom, DateOnly? EffectiveTo);
    public sealed record EmployeeScheduleResponse(Guid EmployeeId, DateOnly EffectiveDate, IReadOnlyList<EmployeeScheduleDayResponse> Overrides);
}
