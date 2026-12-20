using System.Data;
using System.Security.Claims;
using System.Text.Json;
using AlFares.Api.Data;
using AlFares.Api.Domain;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace AlFares.Api.Endpoints;

public static class LeaveEndpoints
{
    public static IEndpointRouteBuilder MapLeaveEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var group = endpoints.MapGroup("/api/leaves")
            .WithTags("Leave Management")
            .RequireAuthorization();

        group.MapGet("/types", async (
            ClaimsPrincipal principal,
            AlFaresDbContext db,
            CancellationToken cancellationToken) =>
        {
            if (!TryGetCompanyId(principal, out var companyId))
                return Results.Unauthorized();

            var types = await db.LeaveTypes.AsNoTracking()
                .Where(item => item.CompanyId == companyId)
                .OrderBy(item => item.Name)
                .Select(item => new LeaveTypeResponse(item.Id, item.Name, item.IsPaid, item.IsActive))
                .ToListAsync(cancellationToken);

            return Results.Ok(types);
        })
        .RequireAuthorization(policy => policy.RequireRole(AppRoles.Manager, AppRoles.Accountant, AppRoles.Supervisor, AppRoles.Employee))
        .WithName("ListLeaveTypes");

        group.MapPost("/types", async (
            CreateLeaveTypeRequest request,
            ClaimsPrincipal principal,
            AlFaresDbContext db,
            CancellationToken cancellationToken) =>
        {
            if (!TryGetCompanyId(principal, out var companyId)
                || !TryGetActorId(principal, out var actorId))
                return Results.Unauthorized();

            var name = request.Name?.Trim();
            if (string.IsNullOrWhiteSpace(name) || name.Length > 100)
                return Results.ValidationProblem(new Dictionary<string, string[]>
                {
                    ["name"] = ["اسم نوع الإجازة مطلوب ولا يزيد عن 100 حرف."]
                });

            var duplicate = await db.LeaveTypes.AnyAsync(
                item => item.CompanyId == companyId && item.Name == name,
                cancellationToken);
            if (duplicate)
                return Results.Conflict(new { message = "نوع الإجازة بهذا الاسم موجود بالفعل." });

            var company = await db.Companies.FirstOrDefaultAsync(
                item => item.Id == companyId, cancellationToken);
            if (company is null)
                return Results.Forbid();

            var leaveType = new LeaveType
            {
                Id = Guid.NewGuid(),
                CompanyId = companyId,
                Company = company,
                Name = name,
                IsPaid = request.IsPaid,
                IsActive = true
            };

            db.LeaveTypes.Add(leaveType);
            db.AuditLogs.Add(new AuditLog
            {
                Id = Guid.NewGuid(),
                ActorUserId = actorId,
                EntityName = "LeaveType",
                EntityId = leaveType.Id.ToString(),
                Action = "Created",
                AfterJson = JsonSerializer.Serialize(new { leaveType.Name, leaveType.IsPaid })
            });

            try
            {
                await db.SaveChangesAsync(cancellationToken);
            }
            catch (Exception exception) when (
                PostgresErrorHelper.HasError(exception, PostgresErrorCodes.UniqueViolation))
            {
                return Results.Conflict(new { message = "نوع الإجازة بهذا الاسم موجود بالفعل." });
            }

            return Results.Created(
                $"/api/leaves/types/{leaveType.Id}",
                new LeaveTypeResponse(leaveType.Id, leaveType.Name, leaveType.IsPaid, leaveType.IsActive));
        })
        .RequireAuthorization(policy => policy.RequireRole(AppRoles.Manager))
        .WithName("CreateLeaveType");

        group.MapGet("/requests", async (
            DateOnly? from,
            DateOnly? to,
            ClaimsPrincipal principal,
            AlFaresDbContext db,
            CancellationToken cancellationToken) =>
        {
            if (!TryGetCompanyId(principal, out var companyId))
                return Results.Unauthorized();

            var query = db.LeaveRequests.AsNoTracking()
                .Where(item => item.Employee.CompanyId == companyId);

            if (principal.IsInRole(AppRoles.Employee))
            {
                if (!TryGetEmployeeId(principal, out var employeeId))
                    return Results.Forbid();
                query = query.Where(item => item.EmployeeId == employeeId);
            }

            if (from.HasValue)
                query = query.Where(item => item.EndsOn >= from.Value);
            if (to.HasValue)
                query = query.Where(item => item.StartsOn <= to.Value);

            var requests = await query
                .OrderByDescending(item => item.CreatedAtUtc)
                .Select(item => new LeaveRequestResponse(
                    item.Id,
                    item.EmployeeId,
                    item.Employee.EmployeeCode,
                    item.Employee.FullName,
                    item.LeaveTypeId,
                    item.LeaveType.Name,
                    item.LeaveType.IsPaid,
                    item.StartsOn,
                    item.EndsOn,
                    item.Status,
                    item.Reason,
                    item.RequestedByUserId,
                    item.ReviewedByUserId,
                    item.ReviewedAtUtc,
                    item.ReviewNotes,
                    item.CreatedAtUtc))
                .ToListAsync(cancellationToken);

            return Results.Ok(requests);
        })
        .RequireAuthorization(policy => policy.RequireRole(AppRoles.Manager, AppRoles.Accountant, AppRoles.Supervisor, AppRoles.Employee))
        .WithName("ListLeaveRequests");

        group.MapPost("/requests", async (
            CreateLeaveRequest request,
            ClaimsPrincipal principal,
            AlFaresDbContext db,
            CancellationToken cancellationToken) =>
        {
            if (!TryGetCompanyId(principal, out var companyId)
                || !TryGetActorId(principal, out var actorId))
                return Results.Unauthorized();

            var reason = request.Reason?.Trim();
            if (request.EndsOn < request.StartsOn)
                return Results.ValidationProblem(new Dictionary<string, string[]>
                {
                    ["endsOn"] = ["تاريخ نهاية الإجازة لا يمكن أن يسبق تاريخ بدايتها."]
                });
            if (string.IsNullOrWhiteSpace(reason) || reason.Length > 1000)
                return Results.ValidationProblem(new Dictionary<string, string[]>
                {
                    ["reason"] = ["سبب الإجازة مطلوب ولا يزيد عن 1000 حرف."]
                });

            var targetEmployeeId = request.EmployeeId;
            if (principal.IsInRole(AppRoles.Employee)
                && !TryGetEmployeeId(principal, out targetEmployeeId))
                return Results.Forbid();

            var employee = await db.Employees.FirstOrDefaultAsync(
                item => item.Id == targetEmployeeId
                    && item.CompanyId == companyId
                    && item.Status == EmploymentStatus.Active,
                cancellationToken);
            if (employee is null)
                return Results.NotFound(new { message = "العامل غير موجود أو غير نشط." });

            var leaveType = await db.LeaveTypes.FirstOrDefaultAsync(
                item => item.Id == request.LeaveTypeId
                    && item.CompanyId == companyId
                    && item.IsActive,
                cancellationToken);
            if (leaveType is null)
                return Results.ValidationProblem(new Dictionary<string, string[]>
                {
                    ["leaveTypeId"] = ["نوع الإجازة غير موجود أو غير مفعّل."]
                });

            await using var createTransaction = await db.Database.BeginTransactionAsync(
                IsolationLevel.Serializable, cancellationToken);

            var overlaps = await db.LeaveRequests.AnyAsync(item =>
                item.EmployeeId == employee.Id
                && (item.Status == LeaveRequestStatus.Pending || item.Status == LeaveRequestStatus.Approved)
                && item.StartsOn <= request.EndsOn
                && item.EndsOn >= request.StartsOn,
                cancellationToken);
            if (overlaps)
                return Results.Conflict(new { message = "يوجد طلب إجازة معلّق أو معتمد يتداخل مع هذه المدة." });

            var leaveRequest = new LeaveRequest
            {
                Id = Guid.NewGuid(),
                EmployeeId = employee.Id,
                Employee = employee,
                LeaveTypeId = leaveType.Id,
                LeaveType = leaveType,
                StartsOn = request.StartsOn,
                EndsOn = request.EndsOn,
                Status = LeaveRequestStatus.Pending,
                Reason = reason,
                RequestedByUserId = actorId
            };

            db.LeaveRequests.Add(leaveRequest);
            db.AuditLogs.Add(new AuditLog
            {
                Id = Guid.NewGuid(),
                ActorUserId = actorId,
                EntityName = "LeaveRequest",
                EntityId = leaveRequest.Id.ToString(),
                Action = "Created",
                Reason = reason,
                AfterJson = JsonSerializer.Serialize(new
                {
                    employee.EmployeeCode,
                    leaveType.Name,
                    leaveRequest.StartsOn,
                    leaveRequest.EndsOn,
                    leaveRequest.Status
                })
            });

            try
            {
                await db.SaveChangesAsync(cancellationToken);
                await createTransaction.CommitAsync(cancellationToken);
            }
            catch (Exception exception) when (PostgresErrorHelper.HasError(exception, "40001"))
            {
                await PostgresErrorHelper.SafeRollbackAsync(createTransaction);
                return Results.Conflict(new { message = "يوجد طلب إجازة متداخل تم تسجيله بالتزامن؛ حدّث الطلبات وحاول مرة أخرى." });
            }

            return Results.Created(
                $"/api/leaves/requests/{leaveRequest.Id}",
                new LeaveRequestCreated(leaveRequest.Id, leaveRequest.Status));
        })
        .RequireAuthorization(policy => policy.RequireRole(AppRoles.Manager, AppRoles.Supervisor, AppRoles.Employee))
        .WithName("CreateLeaveRequest");

        group.MapPost("/requests/{requestId:guid}/review", async (
            Guid requestId,
            ReviewLeaveRequest request,
            ClaimsPrincipal principal,
            AlFaresDbContext db,
            CancellationToken cancellationToken) =>
        {
            if (!TryGetCompanyId(principal, out var companyId)
                || !TryGetActorId(principal, out var actorId))
                return Results.Unauthorized();

            var decision = request.Decision?.Trim().ToLowerInvariant();
            if (decision is not ("approved" or "rejected"))
                return Results.ValidationProblem(new Dictionary<string, string[]>
                {
                    ["decision"] = ["القرار يجب أن يكون approved أو rejected."]
                });

            await using var transaction = await db.Database.BeginTransactionAsync(
                IsolationLevel.Serializable, cancellationToken);

            var leaveRequest = await db.LeaveRequests
                .Include(item => item.Employee)
                .Include(item => item.LeaveType)
                .FirstOrDefaultAsync(
                    item => item.Id == requestId && item.Employee.CompanyId == companyId,
                    cancellationToken);
            if (leaveRequest is null)
                return Results.NotFound();

            if (leaveRequest.Status != LeaveRequestStatus.Pending)
                return Results.Conflict(new { message = "تمت مراجعة هذا الطلب من قبل." });

            if (decision == "approved")
            {
                var overlaps = await db.LeaveRequests.AnyAsync(item =>
                    item.Id != leaveRequest.Id
                    && item.EmployeeId == leaveRequest.EmployeeId
                    && item.Status == LeaveRequestStatus.Approved
                    && item.StartsOn <= leaveRequest.EndsOn
                    && item.EndsOn >= leaveRequest.StartsOn,
                    cancellationToken);
                if (overlaps)
                    return Results.Conflict(new { message = "لا يمكن اعتماد الطلب بسبب تداخله مع إجازة معتمدة أخرى." });
            }

            var notes = request.Notes?.Trim();
            if (notes?.Length > 1000)
                return Results.ValidationProblem(new Dictionary<string, string[]>
                {
                    ["notes"] = ["ملاحظات المراجعة لا تزيد عن 1000 حرف."]
                });

            var previousStatus = leaveRequest.Status;
            leaveRequest.Status = decision == "approved"
                ? LeaveRequestStatus.Approved
                : LeaveRequestStatus.Rejected;
            leaveRequest.ReviewedByUserId = actorId;
            leaveRequest.ReviewedAtUtc = DateTimeOffset.UtcNow;
            leaveRequest.ReviewNotes = string.IsNullOrWhiteSpace(notes) ? null : notes;

            db.AuditLogs.Add(new AuditLog
            {
                Id = Guid.NewGuid(),
                ActorUserId = actorId,
                EntityName = "LeaveRequest",
                EntityId = leaveRequest.Id.ToString(),
                Action = "Reviewed",
                Reason = leaveRequest.ReviewNotes,
                BeforeJson = JsonSerializer.Serialize(new { status = previousStatus }),
                AfterJson = JsonSerializer.Serialize(new
                {
                    status = leaveRequest.Status,
                    leaveRequest.ReviewNotes
                })
            });

            try
            {
                await db.SaveChangesAsync(cancellationToken);
                await transaction.CommitAsync(cancellationToken);
            }
            catch (Exception exception) when (PostgresErrorHelper.HasError(exception, "40001"))
            {
                await PostgresErrorHelper.SafeRollbackAsync(transaction);
                return Results.Conflict(new { message = "تمت مراجعة طلب إجازة متزامن؛ حدّث الطلبات وحاول مرة أخرى." });
            }

            return Results.Ok(new
            {
                leaveRequest.Id,
                status = leaveRequest.Status,
                leaveRequest.ReviewedAtUtc,
                leaveRequest.ReviewNotes
            });
        })
        .RequireAuthorization(policy => policy.RequireRole(AppRoles.Manager))
        .WithName("ReviewLeaveRequest");

        return endpoints;
    }

    private static bool TryGetCompanyId(ClaimsPrincipal principal, out Guid companyId) =>
        Guid.TryParse(principal.FindFirstValue("company_id"), out companyId);

    private static bool TryGetActorId(ClaimsPrincipal principal, out Guid actorId) =>
        Guid.TryParse(principal.FindFirstValue("sub"), out actorId);

    private static bool TryGetEmployeeId(ClaimsPrincipal principal, out Guid employeeId) =>
        Guid.TryParse(principal.FindFirstValue("employee_id"), out employeeId);
}

public sealed record CreateLeaveTypeRequest(string? Name, bool IsPaid);
public sealed record CreateLeaveRequest(Guid EmployeeId, Guid LeaveTypeId, DateOnly StartsOn, DateOnly EndsOn, string? Reason);
public sealed record ReviewLeaveRequest(string? Decision, string? Notes);
public sealed record LeaveTypeResponse(Guid Id, string Name, bool IsPaid, bool IsActive);
public sealed record LeaveRequestCreated(Guid Id, LeaveRequestStatus Status);
public sealed record LeaveRequestResponse(
    Guid Id,
    Guid EmployeeId,
    string EmployeeCode,
    string EmployeeName,
    Guid LeaveTypeId,
    string LeaveTypeName,
    bool IsPaid,
    DateOnly StartsOn,
    DateOnly EndsOn,
    LeaveRequestStatus Status,
    string Reason,
    Guid RequestedByUserId,
    Guid? ReviewedByUserId,
    DateTimeOffset? ReviewedAtUtc,
    string? ReviewNotes,
    DateTimeOffset CreatedAtUtc);
