using AlFares.Api.Domain;

namespace AlFares.Api.Services;

public sealed record PlannedInstallment(int Number, DateOnly DueDate, decimal Amount);

public static class AdvanceInstallmentCalculator
{
    public static IReadOnlyList<PlannedInstallment> BuildSchedule(
        decimal totalAmount,
        int installmentCount,
        InstallmentFrequency frequency,
        DateOnly firstDueDate)
    {
        var normalizedTotal = decimal.Round(totalAmount, 2, MidpointRounding.AwayFromZero);
        if (normalizedTotal <= 0)
            throw new ArgumentOutOfRangeException(nameof(totalAmount), "Total amount must be greater than zero.");
        if (installmentCount < 1 || installmentCount > 52)
            throw new ArgumentOutOfRangeException(nameof(installmentCount), "Installment count must be between 1 and 52.");

        var baseInstallment = Math.Floor(normalizedTotal / installmentCount * 100m) / 100m;
        if (baseInstallment <= 0)
            throw new ArgumentOutOfRangeException(nameof(totalAmount), "Total amount is too small to split into the requested number of installments.");

        var remainder = decimal.Round(normalizedTotal - (baseInstallment * installmentCount), 2, MidpointRounding.AwayFromZero);
        var result = new List<PlannedInstallment>(installmentCount);

        for (var index = 0; index < installmentCount; index++)
        {
            var number = index + 1;
            var dueDate = frequency switch
            {
                InstallmentFrequency.Weekly => firstDueDate.AddDays(index * 7),
                InstallmentFrequency.BiWeekly => firstDueDate.AddDays(index * 14),
                InstallmentFrequency.Monthly => firstDueDate.AddMonths(index),
                _ => throw new ArgumentOutOfRangeException(nameof(frequency), "Unsupported installment frequency.")
            };

            var amount = index == installmentCount - 1
                ? decimal.Round(baseInstallment + remainder, 2, MidpointRounding.AwayFromZero)
                : baseInstallment;

            result.Add(new PlannedInstallment(number, dueDate, amount));
        }

        return result;
    }
}
