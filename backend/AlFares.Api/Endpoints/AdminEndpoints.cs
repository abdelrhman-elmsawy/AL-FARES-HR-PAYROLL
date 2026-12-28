using System.Security.Claims;
using System.Text.Json;
using AlFares.Api.Data;
using AlFares.Api.Domain;
using AlFares.Api.Services;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace AlFares.Api.Endpoints;

public static class AdminEndpoints
{
    private static readonly string[] AllowedStaffRoles = [AppRoles.Manager, AppRoles.Accountant, AppRoles.Supervisor];

    public static IEndpointRouteBuilder MapAdminEndpoints(this IEndpointRouteBuilder endpoints)
    {
        MapAuditLogEndpoints(endpoints);
        MapStaffAccountEndpoints(endpoints);
        return endpoints;
    }

    private static void MapAuditLogEndpoints(IEndpointRouteBuilder endpoints)
    {
        var group = endpoints.MapGroup("/api/audit-logs")
            .WithTags("Audit Logs")
            .RequireAuthorization(policy => policy.RequireRole(AppRoles.Manager));

        group.MapGet("/", async (
            string? entityName,
            string? action,
            DateOnly? from,
            DateOnly? to,
            string? search,
            int? page,
            int? pageSize,
            ClaimsPrincipal principal,
            AlFaresDbContext db,
            CancellationToken cancellationToken) =>
        {
            if (!TryCompany(principal, out var companyId))
                return Results.Unauthorized();

            var company = await db.Companies.AsNoTracking()
                .FirstOrDefaultAsync(item => item.Id == companyId, cancellationToken);
            if (company is null)
                return Results.Forbid();

            var timeZone = PeriodLockService.ResolveCompanyTimeZone(company.TimeZoneId);
            var safePage = Math.Max(1, page ?? 1);
            var safePageSize = Math.Clamp(pageSize ?? 50, 1, 200);

            var companyUsers = db.Users.AsNoTracking()
                .Where(user => user.CompanyId == companyId);

            var query = from log in db.AuditLogs.AsNoTracking()
                        join user in companyUsers on log.ActorUserId equals user.Id
                        select new { log, ActorUsername = user.UserName ?? "" };

            if (!string.IsNullOrWhiteSpace(entityName))
            {
                var trimmedEntity = entityName.Trim();
                query = query.Where(item => item.log.EntityName == trimmedEntity);
            }

            if (!string.IsNullOrWhiteSpace(action))
            {
                var trimmedAction = action.Trim();
                query = query.Where(item => item.log.Action == trimmedAction);
            }

            if (from.HasValue)
            {
                var fromUtc = PeriodLockService.ConvertLocalDateTimeToUtc(from.Value, TimeOnly.MinValue, timeZone);
                query = query.Where(item => item.log.OccurredAtUtc >= fromUtc);
            }

            if (to.HasValue)
            {
                var toUtc = PeriodLockService.ConvertLocalDateTimeToUtc(to.Value.AddDays(1), TimeOnly.MinValue, timeZone);
                query = query.Where(item => item.log.OccurredAtUtc < toUtc);
            }

            if (!string.IsNullOrWhiteSpace(search))
            {
                var term = search.Trim().ToLowerInvariant();
                query = query.Where(item =>
                    (item.log.Reason != null && item.log.Reason.ToLower().Contains(term))
                    || (item.log.EntityId != null && item.log.EntityId.ToLower().Contains(term))
                    || item.ActorUsername.ToLower().Contains(term)
                    || item.log.Action.ToLower().Contains(term));
            }

            var totalCount = await query.CountAsync(cancellationToken);
            var items = await query
                .OrderByDescending(item => item.log.OccurredAtUtc)
                .Skip((safePage - 1) * safePageSize)
                .Take(safePageSize)
                .Select(item => new AuditLogItem(
                    item.log.Id,
                    item.log.ActorUserId,
                    item.ActorUsername,
                    item.log.EntityName,
                    item.log.EntityId,
                    item.log.Action,
                    item.log.Reason,
                    item.log.BeforeJson,
                    item.log.AfterJson,
                    item.log.OccurredAtUtc))
                .ToListAsync(cancellationToken);

            return Results.Ok(new AuditLogPageResponse(items, totalCount, safePage, safePageSize));
        })
        .WithName("ListAuditLogs");
    }

    private static void MapStaffAccountEndpoints(IEndpointRouteBuilder endpoints)
    {
        var group = endpoints.MapGroup("/api/staff/users")
            .WithTags("Staff Accounts")
            .RequireAuthorization(policy => policy.RequireRole(AppRoles.Manager));

        group.MapGet("/", async (
            ClaimsPrincipal principal,
            AlFaresDbContext db,
            UserManager<AppUser> userManager,
            CancellationToken cancellationToken) =>
        {
            if (!TryCompany(principal, out var companyId))
                return Results.Unauthorized();

            var staffUsers = await db.Users.AsNoTracking()
                .Where(user => user.CompanyId == companyId && user.EmployeeId == null)
                .OrderBy(user => user.UserName)
                .ToListAsync(cancellationToken);

            var result = new List<StaffUserItem>(staffUsers.Count);
            foreach (var user in staffUsers)
            {
                var roles = await userManager.GetRolesAsync(user);
                result.Add(new StaffUserItem(
                    user.Id,
                    user.UserName ?? string.Empty,
                    roles.FirstOrDefault() ?? string.Empty,
                    user.IsActive,
                    user.CreatedAtUtc));
            }

            return Results.Ok(result);
        })
        .WithName("ListStaffUsers");

        group.MapPost("/", async (
            CreateStaffUserRequest request,
            ClaimsPrincipal principal,
            AlFaresDbContext db,
            UserManager<AppUser> userManager,
            CancellationToken cancellationToken) =>
        {
            if (!TryCompany(principal, out var companyId) || !TryActor(principal, out var actorId))
                return Results.Unauthorized();

            var username = request.Username?.Trim();
            if (string.IsNullOrWhiteSpace(username) || username.Length < 3 || username.Length > 256)
                return Results.ValidationProblem(new Dictionary<string, string[]>
                {
                    ["username"] = ["اسم المستخدم يجب أن يكون بين 3 و256 حرفًا."]
                });

            if (string.IsNullOrWhiteSpace(request.Password))
                return Results.ValidationProblem(new Dictionary<string, string[]>
                {
                    ["password"] = ["كلمة المرور مطلوبة."]
                });

            var role = AllowedStaffRoles.FirstOrDefault(
                allowed => string.Equals(allowed, request.Role?.Trim(), StringComparison.OrdinalIgnoreCase));
            if (role is null)
                return Results.ValidationProblem(new Dictionary<string, string[]>
                {
                    ["role"] = ["الصلاحية يجب أن تكون Manager أو Accountant أو Supervisor."]
                });

            if (await userManager.FindByNameAsync(username) is not null)
                return Results.Conflict(new { message = "اسم المستخدم مستخدم بالفعل؛ اختر اسمًا آخر." });

            var user = new AppUser
            {
                Id = Guid.NewGuid(),
                UserName = username,
                CompanyId = companyId,
                EmployeeId = null,
                IsActive = true
            };

            IdentityResult createResult;
            try
            {
                createResult = await userManager.CreateAsync(user, request.Password);
            }
            catch (Exception exception) when (
                PostgresErrorHelper.HasError(exception, PostgresErrorCodes.UniqueViolation))
            {
                return Results.Conflict(new { message = "اسم المستخدم مستخدم بالفعل." });
            }

            if (!createResult.Succeeded)
            {
                if (createResult.Errors.Any(error => error.Code == "DuplicateUserName"))
                    return Results.Conflict(new { message = "اسم المستخدم مستخدم بالفعل؛ اختر اسمًا آخر." });

                return Results.ValidationProblem(new Dictionary<string, string[]>
                {
                    ["account"] = createResult.Errors.Select(error => error.Description).ToArray()
                });
            }

            var roleResult = await userManager.AddToRoleAsync(user, role);
            if (!roleResult.Succeeded)
            {
                await userManager.DeleteAsync(user);
                return Results.Problem(
                    title: "تعذر تعيين صلاحية الحساب الإداري.",
                    detail: string.Join(" ", roleResult.Errors.Select(error => error.Description)),
                    statusCode: StatusCodes.Status500InternalServerError);
            }

            db.AuditLogs.Add(new AuditLog
            {
                Id = Guid.NewGuid(),
                ActorUserId = actorId,
                EntityName = "AppUser",
                EntityId = user.Id.ToString(),
                Action = "StaffAccountCreated",
                Reason = $"Created {role} account.",
                AfterJson = JsonSerializer.Serialize(new { user.UserName, role })
            });
            await db.SaveChangesAsync(cancellationToken);

            return Results.Created(
                $"/api/staff/users/{user.Id}",
                new StaffUserItem(user.Id, user.UserName!, role, user.IsActive, user.CreatedAtUtc));
        })
        .WithName("CreateStaffUser");

        group.MapPost("/{userId:guid}/status", async (
            Guid userId,
            SetEmployeeAccountStatusRequest request,
            ClaimsPrincipal principal,
            AlFaresDbContext db,
            CancellationToken cancellationToken) =>
        {
            if (!TryCompany(principal, out var companyId) || !TryActor(principal, out var actorId))
                return Results.Unauthorized();

            if (request.IsActive is null)
                return Results.ValidationProblem(new Dictionary<string, string[]>
                {
                    ["isActive"] = ["يجب تحديد حالة الحساب."]
                });

            if (userId == actorId && !request.IsActive.Value)
                return Results.Conflict(new { message = "لا يمكنك إيقاف حسابك الشخصي أثناء تسجيل الدخول به." });

            var account = await db.Users.FirstOrDefaultAsync(
                user => user.Id == userId && user.CompanyId == companyId && user.EmployeeId == null,
                cancellationToken);
            if (account is null)
                return Results.NotFound();

            if (account.IsActive == request.IsActive.Value)
                return Results.NoContent();

            var previous = account.IsActive;
            account.IsActive = request.IsActive.Value;
            account.SecurityStamp = Guid.NewGuid().ToString();

            db.AuditLogs.Add(new AuditLog
            {
                Id = Guid.NewGuid(),
                ActorUserId = actorId,
                EntityName = "AppUser",
                EntityId = account.Id.ToString(),
                Action = account.IsActive ? "StaffAccountReactivated" : "StaffAccountDeactivated",
                BeforeJson = JsonSerializer.Serialize(new { isActive = previous }),
                AfterJson = JsonSerializer.Serialize(new { isActive = account.IsActive, account.UserName })
            });
            await db.SaveChangesAsync(cancellationToken);
            return Results.NoContent();
        })
        .WithName("SetStaffUserStatus");

        group.MapPost("/{userId:guid}/password", async (
            Guid userId,
            ResetEmployeeAccountPasswordRequest request,
            ClaimsPrincipal principal,
            AlFaresDbContext db,
            UserManager<AppUser> userManager,
            CancellationToken cancellationToken) =>
        {
            if (!TryCompany(principal, out var companyId) || !TryActor(principal, out var actorId))
                return Results.Unauthorized();

            if (string.IsNullOrWhiteSpace(request.NewPassword))
                return Results.ValidationProblem(new Dictionary<string, string[]>
                {
                    ["newPassword"] = ["كلمة المرور الجديدة مطلوبة."]
                });

            var account = await userManager.Users.FirstOrDefaultAsync(
                user => user.Id == userId && user.CompanyId == companyId && user.EmployeeId == null,
                cancellationToken);
            if (account is null)
                return Results.NotFound();

            await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
            var resetToken = await userManager.GeneratePasswordResetTokenAsync(account);
            var resetResult = await userManager.ResetPasswordAsync(account, resetToken, request.NewPassword);
            if (!resetResult.Succeeded)
            {
                await PostgresErrorHelper.SafeRollbackAsync(transaction);
                return Results.ValidationProblem(new Dictionary<string, string[]>
                {
                    ["newPassword"] = resetResult.Errors.Select(error => error.Description).ToArray()
                });
            }

            var stampResult = await userManager.UpdateSecurityStampAsync(account);
            if (!stampResult.Succeeded)
            {
                await PostgresErrorHelper.SafeRollbackAsync(transaction);
                return Results.Problem(title: "تعذر إنهاء الجلسات السابقة.", statusCode: 500);
            }

            db.AuditLogs.Add(new AuditLog
            {
                Id = Guid.NewGuid(),
                ActorUserId = actorId,
                EntityName = "AppUser",
                EntityId = account.Id.ToString(),
                Action = "StaffAccountPasswordReset",
                AfterJson = JsonSerializer.Serialize(new { account.UserName, previousSessionsRevoked = true })
            });

            await db.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            return Results.NoContent();
        })
        .WithName("ResetStaffUserPassword");
    }

    private static bool TryCompany(ClaimsPrincipal principal, out Guid companyId) =>
        Guid.TryParse(principal.FindFirstValue("company_id"), out companyId);

    private static bool TryActor(ClaimsPrincipal principal, out Guid actorId) =>
        Guid.TryParse(principal.FindFirstValue("sub"), out actorId);
}

public sealed record AuditLogItem(
    Guid Id,
    Guid? ActorUserId,
    string ActorUsername,
    string EntityName,
    string? EntityId,
    string Action,
    string? Reason,
    string? BeforeJson,
    string? AfterJson,
    DateTimeOffset OccurredAtUtc);

public sealed record AuditLogPageResponse(
    IReadOnlyList<AuditLogItem> Items,
    int TotalCount,
    int Page,
    int PageSize);

public sealed record StaffUserItem(
    Guid Id,
    string Username,
    string Role,
    bool IsActive,
    DateTimeOffset CreatedAtUtc);

public sealed record CreateStaffUserRequest(
    string? Username,
    string? Password,
    string? Role);
