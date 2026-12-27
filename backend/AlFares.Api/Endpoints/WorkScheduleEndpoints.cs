using System.Security.Claims;
using AlFares.Api.Domain;

namespace AlFares.Api.Endpoints;

public static partial class WorkScheduleEndpoints
{
    public static IEndpointRouteBuilder MapWorkScheduleEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var settings = endpoints.MapGroup("/api/settings")
            .WithTags("Work Schedules")
            .RequireAuthorization();

        MapShiftEndpoints(settings);
        MapCompanyScheduleEndpoints(settings);

        var employees = endpoints.MapGroup("/api/employees")
            .WithTags("Employee Work Schedules")
            .RequireAuthorization(policy => policy.RequireRole(AppRoles.Manager, AppRoles.Accountant, AppRoles.Supervisor));

        MapEmployeeScheduleEndpoints(employees);

        return endpoints;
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
}
