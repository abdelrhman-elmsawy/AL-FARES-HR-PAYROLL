using AlFares.Api.Domain;

namespace AlFares.Api.Endpoints;

public static partial class AttendanceEndpoints
{
    public sealed record DailyAttendanceItem(
        Guid? Id,
        Guid EmployeeId,
        string EmployeeCode,
        string EmployeeName,
        DateOnly WorkDate,
        DateTimeOffset? CheckInUtc,
        DateTimeOffset? CheckOutUtc,
        AttendanceStatus? Status,
        AttendanceSource? CheckInSource,
        AttendanceSource? CheckOutSource,
        TimeOnly? ScheduledStartLocal,
        TimeOnly? ScheduledEndLocal,
        int OpenBreakCount,
        int CompletedBreakCount,
        string? Notes = null);

    public sealed record DailyAttendanceResponse(DateOnly WorkDate, IReadOnlyList<DailyAttendanceItem> Sessions);

    public sealed record AttendanceReportItem(
        Guid Id,
        Guid EmployeeId,
        string EmployeeCode,
        string EmployeeName,
        DateOnly WorkDate,
        DateTimeOffset? CheckInUtc,
        DateTimeOffset? CheckOutUtc,
        AttendanceStatus Status,
        TimeOnly? ScheduledStartLocal,
        TimeOnly? ScheduledEndLocal);

    public sealed record SetAttendancePinRequest(string? Pin);

    public sealed record SharedAttendanceRequest(string? EmployeeCode, string? Pin);

    public sealed record StartBreakRequest(BreakType Type, string? Reason);

    public sealed record ManualAttendanceRequest(
        DateOnly WorkDate,
        TimeOnly CheckInLocalTime,
        TimeOnly? CheckOutLocalTime,
        bool CheckOutNextDay,
        string? Reason);

    public sealed record CorrectAttendanceSessionRequest(
        TimeOnly? CheckInLocalTime,
        TimeOnly? CheckOutLocalTime,
        bool CheckOutNextDay,
        bool ClearCheckOut,
        string? Reason);

    public sealed record CorrectBreakRequest(
        BreakType? Type,
        TimeOnly? StartedLocalTime,
        TimeOnly? EndedLocalTime,
        bool EndedNextDay,
        bool CancelBreak,
        string? Reason);

    public sealed record AttendanceEventHistoryItem(
        Guid Id,
        AttendanceEventType EventType,
        DateTimeOffset OccurredAtUtc,
        AttendanceSource Source,
        Guid? RecordedByUserId,
        string? CorrectionReason);

    public sealed record AttendanceResult(
        Guid Id,
        Guid EmployeeId,
        string EmployeeName,
        DateOnly WorkDate,
        DateTimeOffset? CheckInUtc,
        DateTimeOffset? CheckOutUtc,
        AttendanceStatus Status,
        AttendanceSource? CheckInSource,
        AttendanceSource? CheckOutSource,
        TimeOnly? ScheduledStartLocal,
        TimeOnly? ScheduledEndLocal);

    public sealed record AttendanceBreakListItem(
        Guid Id, Guid AttendanceSessionId, Guid EmployeeId, string EmployeeCode,
        string EmployeeName, DateOnly WorkDate, BreakType Type, BreakStatus Status,
        DateTimeOffset StartedAtUtc, DateTimeOffset? EndedAtUtc, bool IsPaid, string? Reason);

    public sealed record BreakResponse(
        Guid Id,
        Guid AttendanceSessionId,
        BreakType Type,
        BreakStatus Status,
        DateTimeOffset StartedAtUtc,
        DateTimeOffset? EndedAtUtc,
        bool IsPaid,
        string? Reason);

    private sealed record ScheduleSnapshot(
        DateOnly WorkDate,
        bool IsRestDay,
        Guid? WorkShiftId,
        string? ShiftCode,
        TimeOnly? StartTime,
        TimeOnly? EndTime,
        decimal? ExpectedPaidHours,
        bool IsOvernight);
}
