using System.Security.Claims;
using AlFares.Api.Data;
using AlFares.Api.Domain;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace AlFares.Api.Endpoints;

public static partial class AttendanceEndpoints
{
    private static void MapAttendancePinEndpoints(RouteGroupBuilder managerGroup)
    {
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
    }

    private static void MapSharedDeviceAttendanceEndpoints(RouteGroupBuilder attendance)
    {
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
}
