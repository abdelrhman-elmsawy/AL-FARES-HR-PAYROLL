using AlFares.Api.Domain;
using AlFares.Api.Services;

namespace AlFares.Tests;

public sealed class AdvanceInstallmentCalculatorTests
{
    [Fact]
    public void BuildSchedule_WeeklyEvenSplit_GeneratesExactDatesAndAmounts()
    {
        var schedule = AdvanceInstallmentCalculator.BuildSchedule(
            2000m, 4, InstallmentFrequency.Weekly, new DateOnly(2026, 12, 5));

        Assert.Equal(4, schedule.Count);
        Assert.All(schedule, item => Assert.Equal(500m, item.Amount));
        Assert.Equal(new DateOnly(2026, 12, 5), schedule[0].DueDate);
        Assert.Equal(new DateOnly(2026, 12, 12), schedule[1].DueDate);
        Assert.Equal(new DateOnly(2026, 12, 19), schedule[2].DueDate);
        Assert.Equal(new DateOnly(2026, 12, 26), schedule[3].DueDate);
    }

    [Fact]
    public void BuildSchedule_UnevenMonthlySplit_SumsExactlyToTotalOnLastInstallment()
    {
        var schedule = AdvanceInstallmentCalculator.BuildSchedule(
            1000m, 3, InstallmentFrequency.Monthly, new DateOnly(2026, 1, 15));

        Assert.Equal(3, schedule.Count);
        Assert.Equal(333.33m, schedule[0].Amount);
        Assert.Equal(333.33m, schedule[1].Amount);
        Assert.Equal(333.34m, schedule[2].Amount);
        Assert.Equal(1000m, schedule.Sum(item => item.Amount));
        Assert.Equal(new DateOnly(2026, 2, 15), schedule[1].DueDate);
        Assert.Equal(new DateOnly(2026, 3, 15), schedule[2].DueDate);
    }

    [Fact]
    public void BuildSchedule_BiWeekly_SpacesByFourteenDays()
    {
        var schedule = AdvanceInstallmentCalculator.BuildSchedule(
            900m, 2, InstallmentFrequency.BiWeekly, new DateOnly(2026, 5, 1));

        Assert.Equal(new DateOnly(2026, 5, 1), schedule[0].DueDate);
        Assert.Equal(new DateOnly(2026, 5, 15), schedule[1].DueDate);
        Assert.Equal(900m, schedule.Sum(item => item.Amount));
    }

    [Fact]
    public void BuildSchedule_RejectsInvalidInstallmentCount()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            AdvanceInstallmentCalculator.BuildSchedule(1000m, 0, InstallmentFrequency.Weekly, new DateOnly(2026, 1, 1)));
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            AdvanceInstallmentCalculator.BuildSchedule(1000m, 53, InstallmentFrequency.Weekly, new DateOnly(2026, 1, 1)));
    }
}
