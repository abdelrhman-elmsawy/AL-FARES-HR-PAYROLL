using System.Security.Claims;
using System.Text.Json;
using AlFares.Api.Data;
using AlFares.Api.Domain;
using AlFares.Api.Services;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace AlFares.Api.Endpoints;

public static class EmployeeEndpoints
{
    public static IEndpointRouteBuilder MapEmployeeEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var group = endpoints.MapGroup("/api/employees")
            .WithTags("Employees")
            .RequireAuthorization(policy =>
                policy.RequireRole(AppRoles.Manager, AppRoles.Accountant, AppRoles.Supervisor));

        group.MapGet("/", async (
            ClaimsPrincipal principal,
            AlFaresDbContext db,
            CancellationToken cancellationToken) =>
        {
            if (!TryGetCompanyId(principal, out var companyId))
                return Results.Unauthorized();

            var employees = await db.Employees
                .AsNoTracking()
                .Where(employee => employee.CompanyId == companyId)
                .OrderBy(employee => employee.FullName)
                .Select(employee => new EmployeeListItem(
                    employee.Id,
                    employee.EmployeeCode,
                    employee.FullName,
                    employee.PhoneNumber,
                    employee.HireDate,
                    employee.Status))
                .ToListAsync(cancellationToken);

            return Results.Ok(employees);
        })
        .WithName("ListEmployees");

        group.MapGet("/{employeeId:guid}", async (
            Guid employeeId,
            ClaimsPrincipal principal,
            AlFaresDbContext db,
            CancellationToken cancellationToken) =>
        {
            if (!TryGetCompanyId(principal, out var companyId))
                return Results.Unauthorized();

            var employee = await db.Employees
                .AsNoTracking()
                .Where(item => item.Id == employeeId && item.CompanyId == companyId)
                .Select(item => new EmployeeDetails(
                    item.Id,
                    item.EmployeeCode,
                    item.FullName,
                    item.PhoneNumber,
                    item.HireDate,
                    item.Status,
                    item.SalaryRules
                        .OrderByDescending(rule => rule.EffectiveFrom)
                        .Select(rule => new SalaryRuleDetails(
                            rule.Id,
                            rule.EffectiveFrom,
                            rule.EffectiveTo,
                            rule.WageType,
                            rule.MonthlySalary,
                            rule.DailyRate,
                            rule.HourlyRate,
                            rule.MonthlyDayDivisor,
                            rule.DailyHours,
                            rule.LateDeductionMode,
                            rule.LateDeductionRate,
                            rule.GraceMinutes,
                            rule.AbsenceDeductionMode,
                            rule.AbsenceDeductionRate,
                            rule.OvertimeMode,
                            rule.OvertimeRate,
                            rule.OvertimeMultiplier,
                            rule.LunchIsPaid,
                            rule.PersonalPermissionIsPaid,
                            rule.RequiresOvertimeApproval))
                        .ToList()))
                .FirstOrDefaultAsync(cancellationToken);

            return employee is null ? Results.NotFound() : Results.Ok(employee);
        })
        .RequireAuthorization(policy => policy.RequireRole(AppRoles.Manager, AppRoles.Accountant))
        .WithName("GetEmployee");

        group.MapPost("/", async (
            CreateEmployeeRequest request,
            ClaimsPrincipal principal,
            AlFaresDbContext db,
            CancellationToken cancellationToken) =>
        {
            if (!TryGetCompanyId(principal, out var companyId)
                || !Guid.TryParse(principal.FindFirstValue(ClaimTypes.NameIdentifier)
                    ?? principal.FindFirstValue("sub"), out var actorUserId))
                return Results.Unauthorized();

            var employeeCode = request.EmployeeCode?.Trim();
            var fullName = request.FullName?.Trim();

            if (string.IsNullOrWhiteSpace(employeeCode) || employeeCode.Length > 30)
                return Results.ValidationProblem(new Dictionary<string, string[]>
                {
                    ["employeeCode"] = ["كود العامل مطلوب ويجب ألا يتجاوز 30 حرفًا."]
                });

            if (string.IsNullOrWhiteSpace(fullName) || fullName.Length > 150)
                return Results.ValidationProblem(new Dictionary<string, string[]>
                {
                    ["fullName"] = ["اسم العامل مطلوب ويجب ألا يتجاوز 150 حرفًا."]
                });

            if (request.PhoneNumber?.Length > 30)
                return Results.ValidationProblem(new Dictionary<string, string[]>
                {
                    ["phoneNumber"] = ["رقم الهاتف يجب ألا يتجاوز 30 حرفًا."]
                });

            var company = await db.Companies
                .FirstOrDefaultAsync(item => item.Id == companyId, cancellationToken);
            if (company is null)
                return Results.Problem(
                    title: "Company context not found",
                    statusCode: StatusCodes.Status403Forbidden);

            var duplicateCode = await db.Employees.AnyAsync(
                item => item.CompanyId == companyId && item.EmployeeCode == employeeCode,
                cancellationToken);
            if (duplicateCode)
                return Results.Conflict(new { message = "كود العامل مستخدم بالفعل." });

            var employee = new Employee
            {
                Id = Guid.NewGuid(),
                CompanyId = companyId,
                Company = company,
                EmployeeCode = employeeCode,
                FullName = fullName,
                PhoneNumber = string.IsNullOrWhiteSpace(request.PhoneNumber)
                    ? null
                    : request.PhoneNumber.Trim(),
                HireDate = request.HireDate,
                Status = EmploymentStatus.Active
            };

            if (request.EffectiveFrom < request.HireDate)
                return Results.ValidationProblem(new Dictionary<string, string[]>
                {
                    ["effectiveFrom"] = ["تاريخ سريان سياسة الأجر لا يمكن أن يسبق تاريخ تعيين العامل."]
                });

            var salaryRule = new EmployeeSalaryRule
            {
                Id = Guid.NewGuid(),
                EmployeeId = employee.Id,
                Employee = employee,
                EffectiveFrom = request.EffectiveFrom,
                EffectiveTo = null,
                WageType = request.WageType,
                MonthlySalary = request.MonthlySalary,
                DailyRate = request.DailyRate,
                HourlyRate = request.HourlyRate,
                MonthlyDayDivisor = request.MonthlyDayDivisor,
                DailyHours = request.DailyHours,
                LateDeductionMode = request.LateDeductionMode,
                LateDeductionRate = request.LateDeductionRate,
                GraceMinutes = request.GraceMinutes,
                AbsenceDeductionMode = request.AbsenceDeductionMode,
                AbsenceDeductionRate = request.AbsenceDeductionRate,
                OvertimeMode = request.OvertimeMode,
                OvertimeRate = request.OvertimeRate,
                OvertimeMultiplier = request.OvertimeMultiplier,
                LunchIsPaid = request.LunchIsPaid,
                PersonalPermissionIsPaid = request.PersonalPermissionIsPaid,
                RequiresOvertimeApproval = request.RequiresOvertimeApproval
            };

            var policyErrors = SalaryPolicyValidator.Validate(salaryRule);
            if (policyErrors.Count > 0)
                return Results.ValidationProblem(new Dictionary<string, string[]>
                {
                    ["salaryPolicy"] = policyErrors.ToArray()
                });

            await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
            db.Employees.Add(employee);
            db.EmployeeSalaryRules.Add(salaryRule);
            db.AuditLogs.Add(new AuditLog
            {
                Id = Guid.NewGuid(),
                ActorUserId = actorUserId,
                EntityName = "Employee",
                EntityId = employee.Id.ToString(),
                Action = "Created",
                Reason = "Created through the employee management API.",
                AfterJson = JsonSerializer.Serialize(new
                {
                    employee.EmployeeCode,
                    employee.FullName,
                    salaryRule.WageType,
                    salaryRule.EffectiveFrom
                })
            });

            try
            {
                await db.SaveChangesAsync(cancellationToken);
                await transaction.CommitAsync(cancellationToken);
            }
            catch (DbUpdateException exception) when (
                exception.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
            {
                await transaction.RollbackAsync(cancellationToken);
                return Results.Conflict(new { message = "كود العامل مستخدم بالفعل." });
            }
            catch
            {
                await transaction.RollbackAsync(cancellationToken);
                throw;
            }

            return Results.Created(
                $"/api/employees/{employee.Id}",
                new EmployeeCreated(employee.Id, employee.EmployeeCode, employee.FullName));
        })
        .RequireAuthorization(policy => policy.RequireRole(AppRoles.Manager))
        .WithName("CreateEmployee");

        return endpoints;
    }

    private static bool TryGetCompanyId(ClaimsPrincipal principal, out Guid companyId) =>
        Guid.TryParse(principal.FindFirstValue("company_id"), out companyId);
}

public sealed record CreateEmployeeRequest(
    string EmployeeCode,
    string FullName,
    string? PhoneNumber,
    DateOnly HireDate,
    DateOnly EffectiveFrom,
    WageType WageType,
    decimal? MonthlySalary,
    decimal? DailyRate,
    decimal? HourlyRate,
    decimal? MonthlyDayDivisor,
    decimal? DailyHours,
    LateDeductionMode LateDeductionMode,
    decimal? LateDeductionRate,
    int GraceMinutes,
    AbsenceDeductionMode AbsenceDeductionMode,
    decimal? AbsenceDeductionRate,
    OvertimeMode OvertimeMode,
    decimal? OvertimeRate,
    decimal? OvertimeMultiplier,
    bool LunchIsPaid,
    bool PersonalPermissionIsPaid,
    bool RequiresOvertimeApproval);

public sealed record EmployeeListItem(
    Guid Id,
    string EmployeeCode,
    string FullName,
    string? PhoneNumber,
    DateOnly HireDate,
    EmploymentStatus Status);

public sealed record EmployeeDetails(
    Guid Id,
    string EmployeeCode,
    string FullName,
    string? PhoneNumber,
    DateOnly HireDate,
    EmploymentStatus Status,
    IReadOnlyList<SalaryRuleDetails> SalaryRules);

public sealed record SalaryRuleDetails(
    Guid Id,
    DateOnly EffectiveFrom,
    DateOnly? EffectiveTo,
    WageType WageType,
    decimal? MonthlySalary,
    decimal? DailyRate,
    decimal? HourlyRate,
    decimal? MonthlyDayDivisor,
    decimal? DailyHours,
    LateDeductionMode LateDeductionMode,
    decimal? LateDeductionRate,
    int GraceMinutes,
    AbsenceDeductionMode AbsenceDeductionMode,
    decimal? AbsenceDeductionRate,
    OvertimeMode OvertimeMode,
    decimal? OvertimeRate,
    decimal? OvertimeMultiplier,
    bool LunchIsPaid,
    bool PersonalPermissionIsPaid,
    bool RequiresOvertimeApproval);

public sealed record EmployeeCreated(Guid Id, string EmployeeCode, string FullName);
