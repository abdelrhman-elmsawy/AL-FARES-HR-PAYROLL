using AlFares.Api.Domain;

namespace AlFares.Api.Services;

public sealed record PayrollLineDraft(
    PayrollLineType Type,
    TransactionDirection Direction,
    decimal Amount,
    string Description = "",
    string? SourceReference = null);

public sealed record PayrollTotals(
    decimal GrossEarnings,
    decimal TotalDeductions,
    decimal NetPayable);

public static class PayrollTotalsCalculator
{
    public static PayrollTotals Calculate(IEnumerable<PayrollLineDraft> lines)
    {
        ArgumentNullException.ThrowIfNull(lines);

        var entries = lines.ToArray();
        if (entries.Any(x => x.Amount < 0))
            throw new ArgumentOutOfRangeException(nameof(lines), "Payroll line amounts must be zero or positive.");

        var earnings = entries
            .Where(x => x.Direction == TransactionDirection.AddsToEmployeeBalance)
            .Sum(x => x.Amount);

        var deductions = entries
            .Where(x => x.Direction == TransactionDirection.ReducesEmployeeBalance)
            .Sum(x => x.Amount);

        return new PayrollTotals(
            Round(earnings),
            Round(deductions),
            Round(earnings - deductions));
    }

    private static decimal Round(decimal amount) =>
        decimal.Round(amount, 2, MidpointRounding.AwayFromZero);
}
