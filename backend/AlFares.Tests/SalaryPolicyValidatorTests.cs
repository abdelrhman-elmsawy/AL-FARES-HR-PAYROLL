using AlFares.Api.Domain;
using AlFares.Api.Services;

namespace AlFares.Tests;

public sealed class SalaryPolicyValidatorTests
{
    [Fact]
    public void Validate_AcceptsMonthlyPolicyWithPositiveMonthlySalary()
    {
        var policy = CreatePolicy();
        policy.WageType = WageType.Monthly;
        policy.MonthlySalary = 6000m;

        var errors = SalaryPolicyValidator.Validate(policy);

        Assert.Empty(errors);
    }

    [Fact]
    public void Validate_RejectsHourlyPolicyWithoutHourlyRate()
    {
        var policy = CreatePolicy();
        policy.WageType = WageType.Hourly;

        var errors = SalaryPolicyValidator.Validate(policy);

        Assert.Contains(errors, error => error.Contains("Hourly rate", StringComparison.Ordinal));
    }

    [Fact]
    public void Validate_RejectsNegativeGracePeriodAndInvalidDateRange()
    {
        var policy = CreatePolicy();
        policy.EffectiveFrom = new DateOnly(2026, 12, 20);
        policy.EffectiveTo = new DateOnly(2026, 12, 1);
        policy.GraceMinutes = -5;

        var errors = SalaryPolicyValidator.Validate(policy);

        Assert.Contains(errors, error => error.Contains("end date", StringComparison.OrdinalIgnoreCase));
        Assert.Contains(errors, error => error.Contains("Grace minutes", StringComparison.Ordinal));
    }

    [Fact]
    public void Validate_WeeklyPolicy_RequiresWeeklySalaryAndDivisorWhenAbsenceOrOvertimeNeedsIt()
    {
        var policy = CreatePolicy();
        policy.WageType = WageType.Weekly;
        policy.MonthlySalary = null;
        policy.WeeklySalary = 1500m;
        policy.WeeklyDayDivisor = 6m;
        policy.PayCycle = PayCycle.Weekly;
        policy.AbsenceDeductionMode = AbsenceDeductionMode.PerScheduledDay;

        Assert.Empty(SalaryPolicyValidator.Validate(policy));

        policy.WeeklyDayDivisor = null;
        var errors = SalaryPolicyValidator.Validate(policy);
        Assert.Contains(errors, error => error.Contains("Weekly day divisor", StringComparison.Ordinal));
    }

    [Fact]
    public void Validate_RejectsPayCycleAllOnEmployeeSalaryRule()
    {
        var policy = CreatePolicy();
        policy.PayCycle = PayCycle.All;

        var errors = SalaryPolicyValidator.Validate(policy);

        Assert.Contains(errors, error => error.Contains("pay cycle", StringComparison.OrdinalIgnoreCase));
    }

    private static EmployeeSalaryRule CreatePolicy()
    {
        var companyId = Guid.NewGuid();
        var employee = new Employee
        {
            Id = Guid.NewGuid(),
            CompanyId = companyId,
            Company = new Company { Id = companyId, Name = "Al Fares" },
            EmployeeCode = "TEST-001",
            FullName = "Test Employee",
            HireDate = new DateOnly(2026, 1, 1)
        };

        return new EmployeeSalaryRule
        {
            Id = Guid.NewGuid(),
            EmployeeId = employee.Id,
            Employee = employee,
            EffectiveFrom = new DateOnly(2026, 1, 1),
            WageType = WageType.Monthly,
            MonthlySalary = 6000m
        };
    }
}
