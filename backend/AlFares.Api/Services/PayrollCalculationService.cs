using System.Text.Json;
using AlFares.Api.Domain;

namespace AlFares.Api.Services;

public sealed record PayrollScheduleDay(bool IsWorkday, decimal? ExpectedPaidHours);

public sealed record PayrollCalculationResult(
    IReadOnlyList<PayrollLineDraft> Lines,
    PayrollTotals Totals,
    string PolicySnapshotJson);

public sealed class PayrollCalculationException(IReadOnlyList<string> errors) : Exception(
    string.Join(" ", errors))
{
    public IReadOnlyList<string> Errors { get; } = errors;
}

public static class PayrollCalculationService
{
    public static PayrollCalculationResult Calculate(
        Employee employee,
        DateOnly startsOn,
        DateOnly endsOn,
        TimeZoneInfo companyTimeZone,
        IReadOnlyList<EmployeeSalaryRule> salaryRules,
        IReadOnlyDictionary<DateOnly, PayrollScheduleDay> scheduleByDate,
        IReadOnlyList<AttendanceSession> sessions,
        IReadOnlyList<LeaveRequest> approvedLeaves,
        IReadOnlyList<OvertimeRecord> approvedOvertime,
        IReadOnlyList<FinancialTransaction> approvedTransactions)
    {
        ArgumentNullException.ThrowIfNull(employee);
        ArgumentNullException.ThrowIfNull(companyTimeZone);
        ArgumentNullException.ThrowIfNull(salaryRules);
        ArgumentNullException.ThrowIfNull(scheduleByDate);
        ArgumentNullException.ThrowIfNull(sessions);
        ArgumentNullException.ThrowIfNull(approvedLeaves);
        ArgumentNullException.ThrowIfNull(approvedOvertime);
        ArgumentNullException.ThrowIfNull(approvedTransactions);

        if (endsOn < startsOn)
            throw new ArgumentException("Payroll period end date cannot precede its start date.");

        var errors = new List<string>();
        var lines = new List<PayrollLineDraft>();
        var validatedRules = new HashSet<Guid>();
        decimal baseWage = 0m;

        for (var date = startsOn; ; date = date.AddDays(1))
        {
            if (date >= employee.HireDate)
            {
                var rule = salaryRules
                    .Where(item => item.EffectiveFrom <= date
                        && (item.EffectiveTo is null || item.EffectiveTo >= date))
                    .OrderByDescending(item => item.EffectiveFrom)
                    .FirstOrDefault();

                if (rule is null)
                {
                    errors.Add($"{employee.EmployeeCode} ({date:yyyy-MM-dd}): no effective salary policy covers this date.");
                }
                else
                {
                    if (validatedRules.Add(rule.Id))
                    {
                        var policyErrors = SalaryPolicyValidator.Validate(rule);
                        errors.AddRange(policyErrors.Select(error =>
                            $"{employee.EmployeeCode}: {error}"));
                    }

                    var daySessions = sessions.Where(item => item.WorkDate == date).ToArray();
                    foreach (var session in daySessions)
                        ValidateSession(employee, session, errors);

                    var completedSessions = daySessions
                        .Where(item => item.CheckInUtc.HasValue && item.CheckOutUtc.HasValue
                            && item.CheckOutUtc.Value >= item.CheckInUtc.Value)
                        .ToArray();

                    var hasAttendance = completedSessions.Length > 0;
                    var approvedLeave = approvedLeaves.FirstOrDefault(item =>
                        item.StartsOn <= date && item.EndsOn >= date);
                    var isPaidLeave = approvedLeave?.LeaveType.IsPaid == true;

                    scheduleByDate.TryGetValue(date, out var schedule);

                    switch (rule.WageType)
                    {
                        case WageType.Monthly:
                            baseWage += rule.MonthlySalary!.Value
                                / DateTime.DaysInMonth(date.Year, date.Month);
                            break;

                        case WageType.Weekly:
                            baseWage += rule.WeeklySalary!.Value / 7m;
                            break;

                        case WageType.Daily:
                            if (hasAttendance)
                            {
                                baseWage += rule.DailyRate!.Value;
                            }
                            else if (isPaidLeave)
                            {
                                if (schedule is null)
                                    errors.Add($"{employee.EmployeeCode} ({date:yyyy-MM-dd}): work schedule is required to value paid leave.");
                                else if (schedule.IsWorkday)
                                    baseWage += rule.DailyRate!.Value;
                            }
                            break;

                        case WageType.Hourly:
                            if (hasAttendance)
                            {
                                foreach (var session in completedSessions)
                                {
                                    var expectedHours = session.ExpectedPaidHours ?? schedule?.ExpectedPaidHours;
                                    if (expectedHours is null or <= 0)
                                    {
                                        errors.Add($"{employee.EmployeeCode} ({date:yyyy-MM-dd}): expected paid hours are missing for attendance session {session.Id}.");
                                        continue;
                                    }

                                    var grossHours = (decimal)(session.CheckOutUtc!.Value - session.CheckInUtc!.Value).TotalMinutes / 60m;
                                    var unpaidBreakHours = GetUnpaidBreakHours(employee, session, errors);
                                    var payableHours = Math.Min(expectedHours.Value, Math.Max(0m, grossHours - unpaidBreakHours));
                                    baseWage += payableHours * rule.HourlyRate!.Value;
                                }
                            }
                            else if (isPaidLeave)
                            {
                                if (schedule is null)
                                {
                                    errors.Add($"{employee.EmployeeCode} ({date:yyyy-MM-dd}): work schedule is required to value paid leave.");
                                }
                                else if (schedule.IsWorkday)
                                {
                                    if (schedule.ExpectedPaidHours is not > 0)
                                        errors.Add($"{employee.EmployeeCode} ({date:yyyy-MM-dd}): scheduled paid hours are missing for paid leave.");
                                    else
                                        baseWage += schedule.ExpectedPaidHours.Value * rule.HourlyRate!.Value;
                                }
                            }
                            break;

                        default:
                            errors.Add($"{employee.EmployeeCode} ({date:yyyy-MM-dd}): unsupported wage type.");
                            break;
                    }

                    if (rule.WageType is WageType.Monthly or WageType.Weekly or WageType.Daily)
                    {
                        foreach (var session in completedSessions)
                        {
                            var unpaidBreakHours = GetUnpaidBreakHours(employee, session, errors);
                            if (unpaidBreakHours <= 0)
                                continue;

                            var hourlyEquivalent = GetHourlyEquivalent(rule);
                            if (hourlyEquivalent is null)
                            {
                                errors.Add($"{employee.EmployeeCode} ({date:yyyy-MM-dd}): daily hours are required to calculate unpaid break deductions.");
                                continue;
                            }

                            AddLine(lines, PayrollLineType.PermissionDeduction,
                                TransactionDirection.ReducesEmployeeBalance,
                                unpaidBreakHours * hourlyEquivalent.Value,
                                "خصم فترات الراحة أو الاستئذان غير المدفوعة",
                                session.Id.ToString());
                        }
                    }

                    if (rule.LateDeductionMode != LateDeductionMode.RecordOnly)
                    {
                        foreach (var session in completedSessions)
                        {
                            if (session.ScheduledStartLocal is null || session.CheckInUtc is null)
                                continue;

                            var scheduledStart = date.ToDateTime(
                                session.ScheduledStartLocal.Value, DateTimeKind.Unspecified);
                            var actualCheckIn = TimeZoneInfo.ConvertTime(
                                session.CheckInUtc.Value, companyTimeZone).DateTime;
                            var lateMinutes = (decimal)(actualCheckIn - scheduledStart).TotalMinutes
                                - rule.GraceMinutes;
                            if (lateMinutes <= 0)
                                continue;

                            var rate = rule.LateDeductionRate!.Value;
                            var deduction = rule.LateDeductionMode switch
                            {
                                LateDeductionMode.PerMinute => rate * lateMinutes,
                                LateDeductionMode.PerHour => rate * lateMinutes / 60m,
                                LateDeductionMode.FixedAmount => rate,
                                _ => 0m
                            };

                            AddLine(lines, PayrollLineType.LateDeduction,
                                TransactionDirection.ReducesEmployeeBalance,
                                deduction,
                                $"خصم تأخير بتاريخ {date:yyyy-MM-dd}",
                                session.Id.ToString());
                        }
                    }

                    if (rule.AbsenceDeductionMode != AbsenceDeductionMode.RecordOnly)
                    {
                        if (schedule is null)
                        {
                            errors.Add($"{employee.EmployeeCode} ({date:yyyy-MM-dd}): work schedule is required to calculate absence deductions.");
                        }
                        else if (schedule.IsWorkday && !hasAttendance && !isPaidLeave)
                        {
                            var amount = rule.AbsenceDeductionMode switch
                            {
                                AbsenceDeductionMode.FixedAmount => rule.AbsenceDeductionRate!.Value,
                                AbsenceDeductionMode.PerScheduledDay => GetScheduledDayAbsenceAmount(rule),
                                _ => 0m
                            };

                            AddLine(lines, PayrollLineType.AbsenceDeduction,
                                TransactionDirection.ReducesEmployeeBalance,
                                amount,
                                $"خصم غياب بتاريخ {date:yyyy-MM-dd}",
                                date.ToString("yyyy-MM-dd"));
                        }
                    }
                }
            }

            if (date == endsOn)
                break;
        }

        AddLine(lines, PayrollLineType.BaseWage,
            TransactionDirection.AddsToEmployeeBalance,
            baseWage, "الأجر الأساسي للفترة", null);

        foreach (var overtime in approvedOvertime)
        {
            if (overtime.ApprovedAmount is null or < 0)
            {
                errors.Add($"{employee.EmployeeCode}: approved overtime record {overtime.Id} has no valid approved amount.");
                continue;
            }

            AddLine(lines, PayrollLineType.Overtime,
                TransactionDirection.AddsToEmployeeBalance,
                overtime.ApprovedAmount.Value,
                $"إضافي معتمد بتاريخ {overtime.AttendanceSession.WorkDate:yyyy-MM-dd}",
                overtime.Id.ToString());
        }

        foreach (var transaction in approvedTransactions)
        {
            if (transaction.Amount <= 0)
            {
                errors.Add($"{employee.EmployeeCode}: financial transaction {transaction.Id} has an invalid amount.");
                continue;
            }

            var lineType = transaction.Type switch
            {
                FinancialTransactionType.Bonus => PayrollLineType.Bonus,
                FinancialTransactionType.Advance or FinancialTransactionType.AdvanceRepayment => PayrollLineType.AdvanceSettlement,
                FinancialTransactionType.Withdrawal => PayrollLineType.Withdrawal,
                FinancialTransactionType.Deduction => PayrollLineType.OtherDeduction,
                FinancialTransactionType.Adjustment or FinancialTransactionType.Reversal => PayrollLineType.Adjustment,
                _ => PayrollLineType.OtherDeduction
            };

            AddLine(lines, lineType, transaction.Direction, transaction.Amount,
                transaction.Description, transaction.Id.ToString());
        }

        if (errors.Count > 0)
            throw new PayrollCalculationException(errors.Distinct().ToArray());

        var totals = PayrollTotalsCalculator.Calculate(lines);
        var policySnapshot = JsonSerializer.Serialize(salaryRules
            .OrderBy(item => item.EffectiveFrom)
            .Select(item => new
            {
                item.Id,
                item.EffectiveFrom,
                item.EffectiveTo,
                item.WageType,
                item.PayCycle,
                item.MonthlySalary,
                item.WeeklySalary,
                item.DailyRate,
                item.HourlyRate,
                item.MonthlyDayDivisor,
                item.WeeklyDayDivisor,
                item.DailyHours,
                item.LateDeductionMode,
                item.LateDeductionRate,
                item.GraceMinutes,
                item.AbsenceDeductionMode,
                item.AbsenceDeductionRate,
                item.OvertimeMode,
                item.OvertimeRate,
                item.OvertimeMultiplier,
                item.LunchIsPaid,
                item.PersonalPermissionIsPaid,
                item.RequiresOvertimeApproval
            }));

        return new PayrollCalculationResult(lines, totals, policySnapshot);
    }

    private static void ValidateSession(
        Employee employee,
        AttendanceSession session,
        ICollection<string> errors)
    {
        if (session.CheckInUtc is null || session.CheckOutUtc is null)
        {
            errors.Add($"{employee.EmployeeCode} ({session.WorkDate:yyyy-MM-dd}): attendance session {session.Id} is incomplete.");
            return;
        }

        if (session.CheckOutUtc < session.CheckInUtc)
            errors.Add($"{employee.EmployeeCode} ({session.WorkDate:yyyy-MM-dd}): attendance session {session.Id} has invalid check-out time.");
    }

    private static decimal GetUnpaidBreakHours(
        Employee employee,
        AttendanceSession session,
        ICollection<string> errors)
    {
        decimal minutes = 0m;

        foreach (var breakRecord in session.Breaks)
        {
            if (breakRecord.Status == BreakStatus.Cancelled)
                continue;

            if (breakRecord.Status == BreakStatus.Open || breakRecord.EndedAtUtc is null)
            {
                errors.Add($"{employee.EmployeeCode} ({session.WorkDate:yyyy-MM-dd}): attendance session {session.Id} has an open break.");
                continue;
            }

            if (breakRecord.IsPaid)
                continue;

            var start = breakRecord.StartedAtUtc < session.CheckInUtc
                ? session.CheckInUtc.Value
                : breakRecord.StartedAtUtc;
            var end = breakRecord.EndedAtUtc.Value > session.CheckOutUtc!.Value
                ? session.CheckOutUtc!.Value
                : breakRecord.EndedAtUtc.Value;

            if (end > start)
                minutes += (decimal)(end - start).TotalMinutes;
        }

        return minutes / 60m;
    }

    private static decimal? GetHourlyEquivalent(EmployeeSalaryRule rule) => rule.WageType switch
    {
        WageType.Monthly when rule.MonthlySalary is > 0
            && rule.MonthlyDayDivisor is > 0 && rule.DailyHours is > 0 =>
            rule.MonthlySalary.Value / rule.MonthlyDayDivisor.Value / rule.DailyHours.Value,
        WageType.Weekly when rule.WeeklySalary is > 0
            && rule.WeeklyDayDivisor is > 0 && rule.DailyHours is > 0 =>
            rule.WeeklySalary.Value / rule.WeeklyDayDivisor.Value / rule.DailyHours.Value,
        WageType.Daily when rule.DailyRate is > 0 && rule.DailyHours is > 0 =>
            rule.DailyRate.Value / rule.DailyHours.Value,
        _ => null
    };

    private static decimal GetScheduledDayAbsenceAmount(EmployeeSalaryRule rule) => rule.WageType switch
    {
        WageType.Monthly when rule.MonthlySalary is > 0 && rule.MonthlyDayDivisor is > 0 =>
            rule.MonthlySalary.Value / rule.MonthlyDayDivisor.Value,
        WageType.Weekly when rule.WeeklySalary is > 0 && rule.WeeklyDayDivisor is > 0 =>
            rule.WeeklySalary.Value / rule.WeeklyDayDivisor.Value,
        WageType.Daily when rule.DailyRate is > 0 => rule.DailyRate.Value,
        WageType.Hourly when rule.HourlyRate is > 0 && rule.DailyHours is > 0 =>
            rule.HourlyRate.Value * rule.DailyHours.Value,
        _ => 0m
    };

    private static void AddLine(
        ICollection<PayrollLineDraft> lines,
        PayrollLineType type,
        TransactionDirection direction,
        decimal amount,
        string description,
        string? sourceReference)
    {
        var normalized = decimal.Round(amount, 2, MidpointRounding.AwayFromZero);
        if (normalized <= 0)
            return;

        lines.Add(new PayrollLineDraft(type, direction, normalized,
            description.Length <= 500 ? description : description[..500],
            sourceReference is { Length: > 120 } ? sourceReference[..120] : sourceReference));
    }
}
