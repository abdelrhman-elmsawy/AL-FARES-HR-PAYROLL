using AlFares.Api.Domain;

namespace AlFares.Api.Services;

public static class PayrollPaymentService
{
    public static void Apply(PayrollItem item, decimal amount)
    {
        ArgumentNullException.ThrowIfNull(item);

        var normalizedAmount = Round(amount);
        if (normalizedAmount <= 0)
            throw new ArgumentOutOfRangeException(nameof(amount), "Payment amount must be greater than zero.");

        var outstanding = Round(item.NetPayable - item.PaidAmount);
        if (outstanding <= 0)
            throw new InvalidOperationException("The payroll item has no outstanding payable balance.");

        if (normalizedAmount > outstanding)
            throw new ArgumentOutOfRangeException(nameof(amount), "Payment amount cannot exceed the outstanding balance.");

        item.PaidAmount = Round(item.PaidAmount + normalizedAmount);
        item.BalanceDue = Round(item.NetPayable - item.PaidAmount);
    }

    private static decimal Round(decimal amount) =>
        decimal.Round(amount, 2, MidpointRounding.AwayFromZero);
}
