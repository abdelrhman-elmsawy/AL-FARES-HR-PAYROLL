namespace AlFares.Api.Domain;

public enum EmploymentStatus { Active = 1, Suspended = 2, Terminated = 3 }
public enum WageType { Monthly = 1, Daily = 2, Hourly = 3, Weekly = 4 }
public enum PayCycle { All = 0, Monthly = 1, Weekly = 2, BiWeekly = 3 }
public enum AdvancePlanStatus { Pending = 1, Active = 2, Completed = 3, Cancelled = 4, Rejected = 5 }
public enum InstallmentFrequency { Weekly = 1, BiWeekly = 2, Monthly = 3 }
public enum LateDeductionMode { RecordOnly = 1, PerMinute = 2, PerHour = 3, FixedAmount = 4 }
public enum AbsenceDeductionMode { RecordOnly = 1, PerScheduledDay = 2, FixedAmount = 3 }
public enum OvertimeMode { Unpaid = 1, StandardHourly = 2, Multiplier = 3, FixedAmount = 4 }
public enum AttendanceStatus { Present = 1, Late = 2, Absent = 3, Leave = 4, Holiday = 5, RestDay = 6, Incomplete = 7 }
public enum AttendanceSource { EmployeeAccount = 1, SharedDevicePin = 2, Supervisor = 3, Administrator = 4 }
public enum AttendanceEventType { CheckIn = 1, CheckOut = 2 }
public enum BreakType { Lunch = 1, PersonalPermission = 2, OfficialMission = 3, Other = 4 }
public enum BreakStatus { Open = 1, Completed = 2, Cancelled = 3, Corrected = 4 }
public enum FinancialTransactionType { Advance = 1, Withdrawal = 2, Deduction = 3, Bonus = 4, AdvanceRepayment = 5, Adjustment = 6, Reversal = 7 }
public enum TransactionDirection { AddsToEmployeeBalance = 1, ReducesEmployeeBalance = 2 }
public enum TransactionStatus { Pending = 1, Approved = 2, Rejected = 3, Reversed = 4 }
public enum PayrollStatus { Draft = 1, Calculated = 2, Reviewed = 3, Approved = 4, PartiallyPaid = 5, Paid = 6, Cancelled = 7 }
public enum PayrollLineType { BaseWage = 1, Overtime = 2, Bonus = 3, LateDeduction = 4, AbsenceDeduction = 5, PermissionDeduction = 6, AdvanceSettlement = 7, Withdrawal = 8, OtherDeduction = 9, Adjustment = 10 }
public enum LeaveRequestStatus { Pending = 1, Approved = 2, Rejected = 3, Cancelled = 4 }
public enum OvertimeStatus { Pending = 1, Approved = 2, Rejected = 3, Cancelled = 4 }

public sealed class Company
{
    public Guid Id { get; set; }
    public required string Name { get; set; }
    public string CurrencyCode { get; set; } = "EGP";
    public string TimeZoneId { get; set; } = "Africa/Cairo";
    public DateTimeOffset CreatedAtUtc { get; set; } = DateTimeOffset.UtcNow;
    public ICollection<Employee> Employees { get; set; } = new List<Employee>();
}

public sealed class Employee
{
    public Guid Id { get; set; }
    public Guid CompanyId { get; set; }
    public required Company Company { get; set; }
    public required string EmployeeCode { get; set; }
    public required string FullName { get; set; }
    public string? PhoneNumber { get; set; }
    public DateOnly HireDate { get; set; }
    public EmploymentStatus Status { get; set; } = EmploymentStatus.Active;
    public DateTimeOffset CreatedAtUtc { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset UpdatedAtUtc { get; set; } = DateTimeOffset.UtcNow;
    public ICollection<EmployeeSalaryRule> SalaryRules { get; set; } = new List<EmployeeSalaryRule>();
    public ICollection<AttendanceSession> AttendanceSessions { get; set; } = new List<AttendanceSession>();
    public ICollection<FinancialTransaction> FinancialTransactions { get; set; } = new List<FinancialTransaction>();
}

public sealed class EmployeeSalaryRule
{
    public Guid Id { get; set; }
    public Guid EmployeeId { get; set; }
    public required Employee Employee { get; set; }
    public DateOnly EffectiveFrom { get; set; }
    public DateOnly? EffectiveTo { get; set; }
    public WageType WageType { get; set; }
    public decimal? MonthlySalary { get; set; }
    public decimal? WeeklySalary { get; set; }
    public decimal? DailyRate { get; set; }
    public decimal? HourlyRate { get; set; }
    public decimal? MonthlyDayDivisor { get; set; }
    public decimal? WeeklyDayDivisor { get; set; }
    public decimal? DailyHours { get; set; }
    public PayCycle PayCycle { get; set; } = PayCycle.Monthly;
    public LateDeductionMode LateDeductionMode { get; set; } = LateDeductionMode.RecordOnly;
    public decimal? LateDeductionRate { get; set; }
    public int GraceMinutes { get; set; }
    public AbsenceDeductionMode AbsenceDeductionMode { get; set; } = AbsenceDeductionMode.RecordOnly;
    public decimal? AbsenceDeductionRate { get; set; }
    public OvertimeMode OvertimeMode { get; set; } = OvertimeMode.Unpaid;
    public decimal? OvertimeRate { get; set; }
    public decimal? OvertimeMultiplier { get; set; }
    public bool LunchIsPaid { get; set; }
    public bool PersonalPermissionIsPaid { get; set; }
    public bool RequiresOvertimeApproval { get; set; } = true;
    public DateTimeOffset CreatedAtUtc { get; set; } = DateTimeOffset.UtcNow;
}

public sealed class WorkShift
{
    public Guid Id { get; set; }
    public Guid CompanyId { get; set; }
    public required Company Company { get; set; }
    public required string Code { get; set; }
    public required string Name { get; set; }
    public TimeOnly StartTime { get; set; }
    public TimeOnly EndTime { get; set; }
    public decimal ExpectedPaidHours { get; set; }
    public bool IsOvernight { get; set; }
    public bool IsActive { get; set; } = true;
    public DateOnly EffectiveFrom { get; set; }
    public DateOnly? EffectiveTo { get; set; }
}

public sealed class CompanyWorkSchedule
{
    public Guid Id { get; set; }
    public Guid CompanyId { get; set; }
    public required Company Company { get; set; }
    public int DayOfWeek { get; set; }
    public Guid? WorkShiftId { get; set; }
    public WorkShift? WorkShift { get; set; }
    public bool IsWorkDay { get; set; }
    public DateOnly EffectiveFrom { get; set; }
    public DateOnly? EffectiveTo { get; set; }
}

public sealed class EmployeeWorkSchedule
{
    public Guid Id { get; set; }
    public Guid EmployeeId { get; set; }
    public required Employee Employee { get; set; }
    public int DayOfWeek { get; set; }
    public Guid? WorkShiftId { get; set; }
    public WorkShift? WorkShift { get; set; }
    public bool IsRestDay { get; set; }
    public TimeOnly StartTime { get; set; }
    public TimeOnly EndTime { get; set; }
    public decimal ExpectedPaidHours { get; set; }
    public DateOnly EffectiveFrom { get; set; }
    public DateOnly? EffectiveTo { get; set; }
}

public sealed class EmployeeAttendancePin
{
    public Guid Id { get; set; }
    public Guid EmployeeId { get; set; }
    public required Employee Employee { get; set; }
    public required string PinHash { get; set; }
    public bool IsActive { get; set; } = true;
    public int FailedAttempts { get; set; }
    public DateTimeOffset? LockedUntilUtc { get; set; }
    public DateTimeOffset CreatedAtUtc { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset UpdatedAtUtc { get; set; } = DateTimeOffset.UtcNow;
}

public sealed class LeaveType
{
    public Guid Id { get; set; }
    public Guid CompanyId { get; set; }
    public required Company Company { get; set; }
    public required string Name { get; set; }
    public bool IsPaid { get; set; }
    public bool IsActive { get; set; } = true;
}

public sealed class LeaveRequest
{
    public Guid Id { get; set; }
    public Guid EmployeeId { get; set; }
    public required Employee Employee { get; set; }
    public Guid LeaveTypeId { get; set; }
    public required LeaveType LeaveType { get; set; }
    public DateOnly StartsOn { get; set; }
    public DateOnly EndsOn { get; set; }
    public LeaveRequestStatus Status { get; set; } = LeaveRequestStatus.Pending;
    public required string Reason { get; set; }
    public Guid RequestedByUserId { get; set; }
    public Guid? ReviewedByUserId { get; set; }
    public DateTimeOffset? ReviewedAtUtc { get; set; }
    public string? ReviewNotes { get; set; }
    public DateTimeOffset CreatedAtUtc { get; set; } = DateTimeOffset.UtcNow;
}

public sealed class OvertimeRecord
{
    public Guid Id { get; set; }
    public Guid AttendanceSessionId { get; set; }
    public required AttendanceSession AttendanceSession { get; set; }
    public decimal RequestedHours { get; set; }
    public decimal? ApprovedHours { get; set; }
    public OvertimeMode CalculationMode { get; set; }
    public decimal? AppliedRate { get; set; }
    public decimal? AppliedMultiplier { get; set; }
    public decimal? ApprovedAmount { get; set; }
    public OvertimeStatus Status { get; set; } = OvertimeStatus.Pending;
    public string Reason { get; set; } = string.Empty;
    public Guid RequestedByUserId { get; set; }
    public Guid? ReviewedByUserId { get; set; }
    public DateTimeOffset RequestedAtUtc { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset? ReviewedAtUtc { get; set; }
}

public sealed class AttendanceSession
{
    public Guid Id { get; set; }
    public Guid EmployeeId { get; set; }
    public required Employee Employee { get; set; }
    public DateOnly WorkDate { get; set; }
    public string? ShiftCode { get; set; }
    public Guid? WorkShiftId { get; set; }
    public WorkShift? WorkShift { get; set; }
    public TimeOnly? ScheduledStartLocal { get; set; }
    public TimeOnly? ScheduledEndLocal { get; set; }
    public decimal? ExpectedPaidHours { get; set; }
    public bool IsOvernightShift { get; set; }
    public AttendanceStatus Status { get; set; } = AttendanceStatus.Incomplete;
    public DateTimeOffset? CheckInUtc { get; set; }
    public DateTimeOffset? CheckOutUtc { get; set; }
    public AttendanceSource? CheckInSource { get; set; }
    public AttendanceSource? CheckOutSource { get; set; }
    public Guid? CheckInRecordedByUserId { get; set; }
    public Guid? CheckOutRecordedByUserId { get; set; }
    public string? Notes { get; set; }
    public DateTimeOffset CreatedAtUtc { get; set; } = DateTimeOffset.UtcNow;
    public ICollection<AttendanceEvent> Events { get; set; } = new List<AttendanceEvent>();
    public ICollection<BreakRecord> Breaks { get; set; } = new List<BreakRecord>();
}

public sealed class AttendanceEvent
{
    public Guid Id { get; set; }
    public Guid AttendanceSessionId { get; set; }
    public required AttendanceSession AttendanceSession { get; set; }
    public AttendanceEventType EventType { get; set; }
    public DateTimeOffset OccurredAtUtc { get; set; }
    public AttendanceSource Source { get; set; }
    public Guid? RecordedByUserId { get; set; }
    public string? CorrectionReason { get; set; }
}

public sealed class BreakRecord
{
    public Guid Id { get; set; }
    public Guid AttendanceSessionId { get; set; }
    public required AttendanceSession AttendanceSession { get; set; }
    public BreakType Type { get; set; }
    public BreakStatus Status { get; set; } = BreakStatus.Open;
    public DateTimeOffset StartedAtUtc { get; set; }
    public DateTimeOffset? EndedAtUtc { get; set; }
    public bool IsPaid { get; set; }
    public string? Reason { get; set; }
    public Guid? RecordedByUserId { get; set; }
}

public sealed class FinancialTransaction
{
    public Guid Id { get; set; }
    public Guid EmployeeId { get; set; }
    public required Employee Employee { get; set; }
    public FinancialTransactionType Type { get; set; }
    public TransactionDirection Direction { get; set; }
    public decimal Amount { get; set; }
    public TransactionStatus Status { get; set; } = TransactionStatus.Pending;
    public DateTimeOffset TransactionDateUtc { get; set; }
    public string Description { get; set; } = string.Empty;
    public string? IdempotencyKey { get; set; }
    public Guid RecordedByUserId { get; set; }
    public Guid? ApprovedByUserId { get; set; }
    public DateTimeOffset CreatedAtUtc { get; set; } = DateTimeOffset.UtcNow;
    public Guid? ReversesTransactionId { get; set; }
    public Guid? AdvancePlanId { get; set; }
    public AdvancePlan? AdvancePlan { get; set; }
    public int? InstallmentNumber { get; set; }
}

public sealed class AdvancePlan
{
    public Guid Id { get; set; }
    public Guid CompanyId { get; set; }
    public Guid EmployeeId { get; set; }
    public required Employee Employee { get; set; }
    public decimal TotalAmount { get; set; }
    public int InstallmentCount { get; set; }
    public InstallmentFrequency Frequency { get; set; }
    public DateOnly FirstDueDate { get; set; }
    public AdvancePlanStatus Status { get; set; } = AdvancePlanStatus.Pending;
    public string Description { get; set; } = string.Empty;
    public string? IdempotencyKey { get; set; }
    public Guid RecordedByUserId { get; set; }
    public Guid? ApprovedByUserId { get; set; }
    public DateTimeOffset? ApprovedAtUtc { get; set; }
    public DateTimeOffset CreatedAtUtc { get; set; } = DateTimeOffset.UtcNow;
    public ICollection<FinancialTransaction> Installments { get; set; } = new List<FinancialTransaction>();
}

public sealed class PayrollPeriod
{
    public Guid Id { get; set; }
    public Guid CompanyId { get; set; }
    public DateOnly StartsOn { get; set; }
    public DateOnly EndsOn { get; set; }
    public PayCycle PayCycle { get; set; } = PayCycle.All;
    public PayrollStatus Status { get; set; } = PayrollStatus.Draft;
    public Guid CreatedByUserId { get; set; }
    public Guid? ApprovedByManagerUserId { get; set; }
    public DateTimeOffset? ApprovedAtUtc { get; set; }
    public DateTimeOffset CreatedAtUtc { get; set; } = DateTimeOffset.UtcNow;
    public ICollection<PayrollItem> Items { get; set; } = new List<PayrollItem>();
}

public sealed class PayrollItem
{
    public Guid Id { get; set; }
    public Guid PayrollPeriodId { get; set; }
    public required PayrollPeriod PayrollPeriod { get; set; }
    public Guid EmployeeId { get; set; }
    public required Employee Employee { get; set; }
    public decimal GrossEarnings { get; set; }
    public decimal TotalDeductions { get; set; }
    public decimal NetPayable { get; set; }
    public decimal PaidAmount { get; set; }
    public decimal BalanceDue { get; set; }
    public string PolicySnapshotJson { get; set; } = "{}";
    public ICollection<PayrollLineItem> Lines { get; set; } = new List<PayrollLineItem>();
    public ICollection<PaymentAllocation> PaymentAllocations { get; set; } = new List<PaymentAllocation>();
}

public sealed class PayrollLineItem
{
    public Guid Id { get; set; }
    public Guid PayrollItemId { get; set; }
    public required PayrollItem PayrollItem { get; set; }
    public PayrollLineType Type { get; set; }
    public TransactionDirection Direction { get; set; }
    public decimal Amount { get; set; }
    public string Description { get; set; } = string.Empty;
    public string? SourceReference { get; set; }
}

public sealed class EmployeePayment
{
    public Guid Id { get; set; }
    public Guid EmployeeId { get; set; }
    public Guid RecordedByUserId { get; set; }
    public decimal Amount { get; set; }
    public DateTimeOffset PaidAtUtc { get; set; }
    public string PaymentMethod { get; set; } = "Cash";
    public string? ReferenceNumber { get; set; }
    public string? IdempotencyKey { get; set; }
    public ICollection<PaymentAllocation> Allocations { get; set; } = new List<PaymentAllocation>();
}

public sealed class PaymentAllocation
{
    public Guid Id { get; set; }
    public Guid EmployeePaymentId { get; set; }
    public required EmployeePayment EmployeePayment { get; set; }
    public Guid PayrollItemId { get; set; }
    public required PayrollItem PayrollItem { get; set; }
    public decimal Amount { get; set; }
}

public sealed class AuditLog
{
    public Guid Id { get; set; }
    public Guid? ActorUserId { get; set; }
    public required string EntityName { get; set; }
    public string? EntityId { get; set; }
    public required string Action { get; set; }
    public string? Reason { get; set; }
    public string? BeforeJson { get; set; }
    public string? AfterJson { get; set; }
    public DateTimeOffset OccurredAtUtc { get; set; } = DateTimeOffset.UtcNow;
}
