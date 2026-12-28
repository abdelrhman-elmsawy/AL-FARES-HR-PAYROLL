using AlFares.Api.Domain;

namespace AlFares.Api.Endpoints;

public sealed record CreatePayrollPeriodRequest(
    DateOnly StartsOn, DateOnly EndsOn, PayCycle PayCycle = PayCycle.All);

public sealed record CancelPayrollPeriodRequest(string? Reason);

public sealed record PayrollPeriodCreated(
    Guid Id, DateOnly StartsOn, DateOnly EndsOn, PayrollStatus Status, PayCycle PayCycle);

public sealed record PayrollPeriodListItem(
    Guid Id, DateOnly StartsOn, DateOnly EndsOn, PayrollStatus Status,
    int EmployeeCount, decimal GrossEarnings, decimal TotalDeductions,
    decimal NetPayable, decimal PaidAmount, DateTimeOffset CreatedAtUtc,
    DateTimeOffset? ApprovedAtUtc, PayCycle PayCycle);

public sealed record PayrollPeriodDetails(
    Guid Id, DateOnly StartsOn, DateOnly EndsOn, PayrollStatus Status,
    Guid CreatedByUserId, DateTimeOffset CreatedAtUtc,
    Guid? ApprovedByManagerUserId, DateTimeOffset? ApprovedAtUtc,
    IReadOnlyList<PayrollItemDetails> Items, PayCycle PayCycle);

public sealed record PayrollItemDetails(
    Guid Id, Guid EmployeeId, string EmployeeCode, string EmployeeName,
    decimal GrossEarnings, decimal TotalDeductions, decimal NetPayable,
    decimal PaidAmount, decimal BalanceDue, string PolicySnapshotJson,
    IReadOnlyList<PayrollLineDetails> Lines,
    IReadOnlyList<PayrollPaymentDetails> Payments);

public sealed record PayrollLineDetails(
    Guid Id, PayrollLineType Type, TransactionDirection Direction,
    decimal Amount, string Description, string? SourceReference);

public sealed record PayrollPaymentDetails(
    Guid Id, decimal Amount, DateTimeOffset PaidAtUtc,
    string PaymentMethod, string? ReferenceNumber);

public sealed record RecordPayrollPaymentRequest(
    decimal Amount, string? PaymentMethod, string? ReferenceNumber,
    string? IdempotencyKey = null);

public sealed record BulkPayrollPaymentRequest(
    string? PaymentMethod, string? ReferenceNumber,
    string? IdempotencyKey = null, IReadOnlyList<Guid>? PayrollItemIds = null);

public sealed record BulkPayrollPaymentResult(
    Guid PayrollPeriodId, PayrollStatus PeriodStatus,
    int PaidCount, decimal TotalPaidAmount,
    IReadOnlyList<PayrollPaymentRecorded> Payments);

public sealed record PayrollPaymentRecorded(
    Guid Id, Guid PayrollItemId, decimal Amount, DateTimeOffset PaidAtUtc,
    string PaymentMethod, string? ReferenceNumber,
    decimal TotalPaidAmount, decimal BalanceDue, PayrollStatus PeriodStatus);

public sealed record EmployeePayslipDetails(
    Guid Id, DateOnly StartsOn, DateOnly EndsOn, PayrollStatus Status,
    string EmployeeCode, string EmployeeName,
    decimal GrossEarnings, decimal TotalDeductions, decimal NetPayable,
    decimal PaidAmount, decimal BalanceDue,
    IReadOnlyList<EmployeePayslipLineDetails> Lines,
    IReadOnlyList<PayrollPaymentDetails> Payments);

public sealed record EmployeePayslipLineDetails(
    Guid Id, PayrollLineType Type, TransactionDirection Direction,
    decimal Amount, string Description);

public sealed record PayrollCalculationSummary(
    Guid PayrollPeriodId, PayrollStatus Status, int EmployeeCount,
    decimal GrossEarnings, decimal TotalDeductions, decimal NetPayable);
