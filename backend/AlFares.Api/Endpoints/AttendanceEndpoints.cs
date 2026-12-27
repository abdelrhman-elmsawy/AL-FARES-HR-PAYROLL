using System.Security.Claims;
using AlFares.Api.Domain;

namespace AlFares.Api.Endpoints;

public static partial class AttendanceEndpoints
{
    public static IEndpointRouteBuilder MapAttendanceEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var managerGroup = endpoints.MapGroup("/api/employees")
            .WithTags("Attendance PIN")
            .RequireAuthorization(policy => policy.RequireRole(AppRoles.Manager));

        MapAttendancePinEndpoints(managerGroup);

        var attendance = endpoints.MapGroup("/api/attendance")
            .WithTags("Attendance")
            .RequireAuthorization();

        MapAttendanceSessionEndpoints(attendance);
        MapSharedDeviceAttendanceEndpoints(attendance);
        MapAttendanceBreakEndpoints(attendance);

        return endpoints;
    }

    private static bool CanAccessEmployeeSession(ClaimsPrincipal principal, Guid employeeId)
    {
        if (principal.IsInRole(AppRoles.Manager) || principal.IsInRole(AppRoles.Supervisor))
            return true;

        return TryGetEmployeeId(principal, out var userEmployeeId) && userEmployeeId == employeeId;
    }

    private static bool TryGetCompanyId(ClaimsPrincipal principal, out Guid companyId) =>
        Guid.TryParse(principal.FindFirstValue("company_id"), out companyId);

    private static bool TryGetActorId(ClaimsPrincipal principal, out Guid actorId) =>
        Guid.TryParse(principal.FindFirstValue("sub"), out actorId);

    private static bool TryGetEmployeeId(ClaimsPrincipal principal, out Guid employeeId) =>
        Guid.TryParse(principal.FindFirstValue("employee_id"), out employeeId);
}
