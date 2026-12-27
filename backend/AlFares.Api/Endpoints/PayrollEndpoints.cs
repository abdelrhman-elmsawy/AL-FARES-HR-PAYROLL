using System.Security.Claims;
using AlFares.Api.Data;
using AlFares.Api.Domain;
using Microsoft.EntityFrameworkCore;

namespace AlFares.Api.Endpoints;

public static partial class PayrollEndpoints
{
    public static IEndpointRouteBuilder MapPayrollEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var employeeGroup = endpoints.MapGroup("/api/payroll/me")
            .WithTags("Employee Payroll")
            .RequireAuthorization(policy => policy.RequireRole(AppRoles.Employee));

        MapEmployeePayslipEndpoints(employeeGroup);

        var group = endpoints.MapGroup("/api/payroll/periods")
            .WithTags("Payroll")
            .RequireAuthorization();

        MapPayrollPeriodEndpoints(group);
        MapPayrollPaymentEndpoints(group);

        return endpoints;
    }

    private static bool TryCompany(ClaimsPrincipal principal, out Guid companyId) =>
        Guid.TryParse(principal.FindFirstValue("company_id"), out companyId);

    private static bool TryActor(ClaimsPrincipal principal, out Guid actorId) =>
        Guid.TryParse(principal.FindFirstValue("sub"), out actorId);
}
