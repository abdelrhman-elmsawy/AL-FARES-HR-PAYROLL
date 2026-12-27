namespace AlFares.Api.Endpoints;

public static partial class WorkScheduleEndpoints
{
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
