using AlFares.Api.Domain;

namespace AlFares.Api.Services;

public static class SalaryPolicyValidator
{
    public static IReadOnlyList<string> Validate(EmployeeSalaryRule rule)
    {
        ArgumentNullException.ThrowIfNull(rule);

        var errors = new List<string>();

        if (rule.EffectiveTo is { } effectiveTo && effectiveTo < rule.EffectiveFrom)
            errors.Add("The policy end date cannot be earlier than its start date.");

        if (rule.GraceMinutes < 0)
            errors.Add("Grace minutes cannot be negative.");

        if (rule.DailyHours is <= 0)
            errors.Add("Daily paid hours must be greater than zero when provided.");

        if (rule.PayCycle is not (PayCycle.Monthly or PayCycle.Weekly or PayCycle.BiWeekly))
            errors.Add("Employee pay cycle must be Monthly, Weekly, or BiWeekly.");

        switch (rule.WageType)
        {
            case WageType.Monthly:
                RequirePositive(rule.MonthlySalary, "Monthly salary", errors);
                if (rule.AbsenceDeductionMode == AbsenceDeductionMode.PerScheduledDay)
                    RequirePositive(rule.MonthlyDayDivisor, "Monthly day divisor", errors);
                break;

            case WageType.Weekly:
                RequirePositive(rule.WeeklySalary, "Weekly salary", errors);
                if (rule.AbsenceDeductionMode == AbsenceDeductionMode.PerScheduledDay)
                    RequirePositive(rule.WeeklyDayDivisor, "Weekly day divisor", errors);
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

        if (rule.AbsenceDeductionMode == AbsenceDeductionMode.FixedAmount)
            RequirePositive(rule.AbsenceDeductionRate, "Absence deduction rate", errors);

        if (rule.AbsenceDeductionMode == AbsenceDeductionMode.PerScheduledDay
            && rule.WageType == WageType.Hourly)
            RequirePositive(rule.DailyHours, "Daily paid hours for hourly absence deduction", errors);

        if (rule.OvertimeMode == OvertimeMode.Multiplier && rule.WageType != WageType.Hourly)
        {
            RequirePositive(rule.DailyHours, "Daily paid hours for overtime calculation", errors);
            if (rule.WageType == WageType.Monthly)
                RequirePositive(rule.MonthlyDayDivisor, "Monthly day divisor for overtime calculation", errors);
            if (rule.WageType == WageType.Weekly)
                RequirePositive(rule.WeeklyDayDivisor, "Weekly day divisor for overtime calculation", errors);
        }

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
