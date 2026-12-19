using Microsoft.AspNetCore.Identity;

namespace AlFares.Api.Domain;

public sealed class AppUser : IdentityUser<Guid>
{
    public Guid CompanyId { get; set; }
    public Guid? EmployeeId { get; set; }
    public bool IsActive { get; set; } = true;
    public DateTimeOffset CreatedAtUtc { get; set; } = DateTimeOffset.UtcNow;
}

public static class AppRoles
{
    public const string Manager = "Manager";
    public const string Accountant = "Accountant";
    public const string Supervisor = "Supervisor";
    public const string Employee = "Employee";

    public static readonly string[] All = [Manager, Accountant, Supervisor, Employee];
}
