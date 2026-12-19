using AlFares.Api.Domain;

namespace AlFares.Api.Services;

public static class SalaryPolicyValidator
{
    public static IReadOnlyList<string> Validate(EmployeeSalaryRule rule)
    {
        ArgumentNullException.ThrowIfNull(rule);

        var errors = new List<string>();

        if (rule.EffectiveTo is not null && rule.EffectiveTo < rule.EffectiveFrom)
            errors.Add("The policy end date cannot be earlier than its start date.");

        if (rule.GraceMinutes < 0)
            errors.Add("Grace minutes cannot be negative.");

        if (rule.DailyHours is <= 0)
            errors.Add("Daily paid hours must be greater than zero when provided.");

        switch (rule.WageType)
        {
            case WageType.Monthly:
                RequirePositive(rule.MonthlySalary, "Monthly salary", errors);
                if (rule.LateDeductionMode is LateDeductionMode.PerMinute or LateDeductionMode.PerHour
                    && rule.MonthlyDayDivisor is <= 0)
                    errors.Add("A positive monthly day divisor is required for monthly late deductions.");
                break;

            case WageType.Daily:
                RequirePositive(rule.DailyRate, "Daily rate", errors);
                break;

            case WageType.Hourly:
                RequirePositive(rule.HourlyRate, "Hourly rate", errors);
                break;

            default:
                errors.Add("Unsupported wage type.");
                break;
        }

        if (rule.LateDeductionMode is LateDeductionMode.PerMinute or LateDeductionMode.PerHour or LateDeductionMode.FixedAmount)
            RequirePositive(rule.LateDeductionRate, "Late deduction rate", errors);

        switch (rule.OvertimeMode)
        {
            case OvertimeMode.StandardHourly:
            case OvertimeMode.FixedAmount:
                RequirePositive(rule.OvertimeRate, "Overtime rate", errors);
                break;
            case OvertimeMode.Multiplier:
                RequirePositive(rule.OvertimeMultiplier, "Overtime multiplier", errors);
                break;
            case OvertimeMode.Unpaid:
                break;
            default:
                errors.Add("Unsupported overtime mode.");
                break;
        }

        return errors;
    }

    private static void RequirePositive(decimal? value, string field, ICollection<string> errors)
    {
        if (value is null or <= 0)
            errors.Add($"{field} must be greater than zero.");
    }
}
