using AlFares.Api.Domain;
using AlFares.Api.Services;

namespace AlFares.Tests;

public sealed class PayrollTotalsCalculatorTests
{
    [Fact]
    public void Calculate_SumsEarningsAndDeductionsSeparately()
    {
        var lines = new[]
        {
            new PayrollLineDraft(PayrollLineType.BaseWage, TransactionDirection.AddsToEmployeeBalance, 6000m),
            new PayrollLineDraft(PayrollLineType.Overtime, TransactionDirection.AddsToEmployeeBalance, 250m),
            new PayrollLineDraft(PayrollLineType.AdvanceSettlement, TransactionDirection.ReducesEmployeeBalance, 500m),
            new PayrollLineDraft(PayrollLineType.Withdrawal, TransactionDirection.ReducesEmployeeBalance, 300m),
            new PayrollLineDraft(PayrollLineType.LateDeduction, TransactionDirection.ReducesEmployeeBalance, 200m)
        };

        var result = PayrollTotalsCalculator.Calculate(lines);

        Assert.Equal(6250m, result.GrossEarnings);
        Assert.Equal(1000m, result.TotalDeductions);
        Assert.Equal(5250m, result.NetPayable);
    }

    [Fact]
    public void Calculate_RejectsNegativeLineAmounts()
    {
        var lines = new[]
        {
            new PayrollLineDraft(PayrollLineType.BaseWage, TransactionDirection.AddsToEmployeeBalance, -1m)
        };

        Assert.Throws<ArgumentOutOfRangeException>(() => PayrollTotalsCalculator.Calculate(lines));
    }

    [Fact]
    public void Calculate_RoundsCurrencyToTwoDecimalsAwayFromZero()
    {
        var lines = new[]
        {
            new PayrollLineDraft(PayrollLineType.Bonus, TransactionDirection.AddsToEmployeeBalance, 10.125m)
        };

        var result = PayrollTotalsCalculator.Calculate(lines);

        Assert.Equal(10.13m, result.NetPayable);
    }

    [Fact]
    public void Calculate_EmptyLines_ReturnsZeros()
    {
        var result = PayrollTotalsCalculator.Calculate([]);

        Assert.Equal(0m, result.GrossEarnings);
        Assert.Equal(0m, result.TotalDeductions);
        Assert.Equal(0m, result.NetPayable);
    }

    [Fact]
    public void Calculate_NullLines_ThrowsArgumentNullException()
    {
        Assert.Throws<ArgumentNullException>(() => PayrollTotalsCalculator.Calculate(null!));
    }

    [Fact]
    public void Calculate_DeductionsExceedingEarnings_ReturnsNegativeNetPayable()
    {
        var lines = new[]
        {
            new PayrollLineDraft(PayrollLineType.BaseWage, TransactionDirection.AddsToEmployeeBalance, 500m),
            new PayrollLineDraft(PayrollLineType.Withdrawal, TransactionDirection.ReducesEmployeeBalance, 750m)
        };

        var result = PayrollTotalsCalculator.Calculate(lines);

        Assert.Equal(500m, result.GrossEarnings);
        Assert.Equal(750m, result.TotalDeductions);
        Assert.Equal(-250m, result.NetPayable);
    }
}
