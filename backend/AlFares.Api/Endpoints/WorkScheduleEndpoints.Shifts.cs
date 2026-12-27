using System.Security.Claims;
using AlFares.Api.Data;
using AlFares.Api.Domain;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace AlFares.Api.Endpoints;

public static partial class WorkScheduleEndpoints
{
    private static void MapShiftEndpoints(RouteGroupBuilder settings)
    {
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
    }
}
