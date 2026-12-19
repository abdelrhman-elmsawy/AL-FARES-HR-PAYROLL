using AlFares.Api.Domain;
using AlFares.Api.Services;

namespace AlFares.Tests;

public sealed class PayrollCalculationServiceTests
{
    [Fact]
    public void Calculate_MonthlySalary_ProratesAcrossCalendarDays()
    {
        var employee = CreateEmployee(new DateOnly(2026, 12, 1));
        var rule = CreateRule(employee, WageType.Monthly, monthlySalary: 3100m);

        var result = Calculate(
            employee,
            new DateOnly(2026, 12, 1),
            new DateOnly(2026, 12, 31),
            [rule]);

        Assert.Equal(3100m, result.Totals.GrossEarnings);
        Assert.Equal(0m, result.Totals.TotalDeductions);
        Assert.Equal(3100m, result.Totals.NetPayable);
        Assert.Contains(result.Lines, line => line.Type == PayrollLineType.BaseWage);
    }


    [Fact]
    public void Calculate_DailyWage_PaysAttendedAndPaidLeaveScheduledDays()
    {
        var employee = CreateEmployee(new DateOnly(2026, 12, 1));
        var rule = CreateRule(employee, WageType.Daily, dailyRate: 100m);
        var session = CreateSession(employee, new DateOnly(2026, 12, 1),
            new DateTimeOffset(2026, 12, 1, 8, 0, 0, TimeSpan.Zero),
            new DateTimeOffset(2026, 12, 1, 16, 0, 0, TimeSpan.Zero),
            expectedPaidHours: 8m);
        var paidLeave = new LeaveRequest
        {
            Id = Guid.NewGuid(),
            EmployeeId = employee.Id,
            Employee = employee,
            LeaveTypeId = Guid.NewGuid(),
            LeaveType = new LeaveType
            {
                Id = Guid.NewGuid(),
                CompanyId = employee.CompanyId,
                Company = employee.Company,
                Name = "Paid leave",
                IsPaid = true
            },
            StartsOn = new DateOnly(2026, 12, 2),
            EndsOn = new DateOnly(2026, 12, 2),
            Reason = "Test paid leave",
            RequestedByUserId = Guid.NewGuid(),
            Status = LeaveRequestStatus.Approved
        };
        var schedules = Enumerable.Range(1, 3).ToDictionary(
            day => new DateOnly(2026, 12, day),
            _ => new PayrollScheduleDay(true, 8m));

        var result = Calculate(
            employee,
            new DateOnly(2026, 12, 1),
            new DateOnly(2026, 12, 3),
            [rule],
            schedules,
            [session],
            [paidLeave]);

        Assert.Equal(200m, result.Totals.GrossEarnings);
        Assert.Equal(0m, result.Totals.TotalDeductions);
        Assert.Equal(200m, result.Totals.NetPayable);
    }

    [Fact]
    public void Calculate_HourlyWage_DeductsUnpaidBreakAndCapsRegularHoursBeforeOvertime()
    {
        var employee = CreateEmployee(new DateOnly(2026, 12, 1));
        var rule = CreateRule(employee, WageType.Hourly, hourlyRate: 50m);
        var session = CreateSession(employee, new DateOnly(2026, 12, 1),
            new DateTimeOffset(2026, 12, 1, 8, 0, 0, TimeSpan.Zero),
            new DateTimeOffset(2026, 12, 1, 18, 0, 0, TimeSpan.Zero),
            expectedPaidHours: 8m);
        session.Breaks.Add(new BreakRecord
        {
            Id = Guid.NewGuid(),
            AttendanceSessionId = session.Id,
            AttendanceSession = session,
            Type = BreakType.Lunch,
            Status = BreakStatus.Completed,
            StartedAtUtc = new DateTimeOffset(2026, 12, 1, 12, 0, 0, TimeSpan.Zero),
            EndedAtUtc = new DateTimeOffset(2026, 12, 1, 13, 0, 0, TimeSpan.Zero),
            IsPaid = false
        });
        var overtime = new OvertimeRecord
        {
            Id = Guid.NewGuid(),
            AttendanceSessionId = session.Id,
            AttendanceSession = session,
            RequestedHours = 2m,
            ApprovedHours = 2m,
            CalculationMode = OvertimeMode.StandardHourly,
            AppliedRate = 75m,
            ApprovedAmount = 150m,
            Status = OvertimeStatus.Approved,
            RequestedByUserId = Guid.NewGuid()
        };

        var result = Calculate(
            employee,
            new DateOnly(2026, 12, 1),
            new DateOnly(2026, 12, 1),
            [rule],
            sessions: [session],
            overtime: [overtime]);

        Assert.Equal(550m, result.Totals.GrossEarnings);
        Assert.Equal(0m, result.Totals.TotalDeductions);
        Assert.Equal(550m, result.Totals.NetPayable);
        Assert.Contains(result.Lines, line => line.Type == PayrollLineType.Overtime && line.Amount == 150m);
    }

    [Fact]
    public void Calculate_LateDeduction_AppliesGraceMinutesBeforeCharging()
    {
        var employee = CreateEmployee(new DateOnly(2026, 12, 1));
        var rule = CreateRule(employee, WageType.Monthly, monthlySalary: 3100m);
        rule.LateDeductionMode = LateDeductionMode.PerMinute;
        rule.LateDeductionRate = 2m;
        rule.GraceMinutes = 5;
        var session = CreateSession(employee, new DateOnly(2026, 12, 1),
            new DateTimeOffset(2026, 12, 1, 8, 15, 0, TimeSpan.Zero),
            new DateTimeOffset(2026, 12, 1, 16, 0, 0, TimeSpan.Zero),
            expectedPaidHours: 8m,
            scheduledStart: new TimeOnly(8, 0));

        var result = Calculate(
            employee,
            new DateOnly(2026, 12, 1),
            new DateOnly(2026, 12, 1),
            [rule],
            sessions: [session]);

        Assert.Equal(600m, result.Totals.GrossEarnings);
        Assert.Equal(20m, result.Totals.TotalDeductions);
        Assert.Equal(80m, result.Totals.NetPayable);
    }

    [Fact]
    public void Calculate_MonthlyAbsenceDeduction_SkipsPaidLeaveDays()
    {
        var employee = CreateEmployee(new DateOnly(2026, 12, 1));
        var rule = CreateRule(employee, WageType.Monthly, monthlySalary: 2600m);
        rule.MonthlyDayDivisor = 26m;
        rule.AbsenceDeductionMode = AbsenceDeductionMode.PerScheduledDay;

        var attendedSession = CreateSession(employee, new DateOnly(2026, 12, 1),
            new DateTimeOffset(2026, 12, 1, 8, 0, 0, TimeSpan.Zero),
            new DateTimeOffset(2026, 12, 1, 16, 0, 0, TimeSpan.Zero),
            expectedPaidHours: 8m);
        var paidLeave = new LeaveRequest
        {
            Id = Guid.NewGuid(),
            EmployeeId = employee.Id,
            Employee = employee,
            LeaveTypeId = Guid.NewGuid(),
            LeaveType = new LeaveType
            {
                Id = Guid.NewGuid(),
                CompanyId = employee.CompanyId,
                Company = employee.Company,
                Name = "Paid leave",
                IsPaid = true
            },
            StartsOn = new DateOnly(2026, 12, 2),
            EndsOn = new DateOnly(2026, 12, 2),
            Reason = "Test paid leave",
            RequestedByUserId = Guid.NewGuid(),
            Status = LeaveRequestStatus.Approved
        };
        var schedules = Enumerable.Range(1, 4).ToDictionary(
            day => new DateOnly(2026, 12, day),
            _ => new PayrollScheduleDay(true, 8m));

        var result = Calculate(
            employee,
            new DateOnly(2026, 12, 1),
            new DateOnly(2026, 12, 4),
            [rule],
            schedules,
            [attendedSession],
            [paidLeave]);

        Assert.Equal(335.48m, result.Totals.GrossEarnings);
        Assert.Equal(200m, result.Totals.TotalDeductions);
        Assert.Equal(135.48m, result.Totals.NetPayable);
        Assert.Equal(2, result.Lines.Count(line => line.Type == PayrollLineType.AbsenceDeduction));
    }

    [Fact]
    public void Calculate_ReversedFinancialTransactionAndItsReversal_NetToZero()
    {
        var employee = CreateEmployee(new DateOnly(2026, 12, 1));
        var rule = CreateRule(employee, WageType.Monthly, monthlySalary: 3100m);
        var original = new FinancialTransaction
        {
            Id = Guid.NewGuid(),
            EmployeeId = employee.Id,
            Employee = employee,
            Type = FinancialTransactionType.Advance,
            Direction = TransactionDirection.ReducesEmployeeBalance,
            Amount = 500m,
            Status = TransactionStatus.Reversed,
            TransactionDateUtc = new DateTimeOffset(2026, 12, 1, 0, 0, 0, TimeSpan.Zero),
            Description = "Original advance",
            RecordedByUserId = Guid.NewGuid()
        };
        var reversal = new FinancialTransaction
        {
            Id = Guid.NewGuid(),
            EmployeeId = employee.Id,
            Employee = employee,
            Type = FinancialTransactionType.Reversal,
            Direction = TransactionDirection.AddsToEmployeeBalance,
            Amount = 500m,
            Status = TransactionStatus.Approved,
            TransactionDateUtc = new DateTimeOffset(2026, 12, 1, 1, 0, 0, TimeSpan.Zero),
            Description = "Advance reversal",
            RecordedByUserId = Guid.NewGuid(),
            ReversesTransactionId = original.Id
        };

        var result = Calculate(
            employee,
            new DateOnly(2026, 12, 1),
            new DateOnly(2026, 12, 1),
            [rule],
            transactions: [original, reversal]);

        Assert.Equal(100m, result.Totals.GrossEarnings);
        Assert.Equal(500m, result.Totals.TotalDeductions);
        Assert.Equal(600m, result.Lines.Where(line =>
            line.Direction == TransactionDirection.AddsToEmployeeBalance)
            .Sum(line => line.Amount));
        Assert.Equal(500m, result.Lines.Where(line =>
            line.Direction == TransactionDirection.ReducesEmployeeBalance)
            .Sum(line => line.Amount));
    }

    [Fact]
    public void Calculate_IncompleteAttendanceSession_RejectsPayrollCalculation()
    {
        var employee = CreateEmployee(new DateOnly(2026, 12, 1));
        var rule = CreateRule(employee, WageType.Monthly, monthlySalary: 3100m);
        var session = new AttendanceSession
        {
            Id = Guid.NewGuid(),
            EmployeeId = employee.Id,
            Employee = employee,
            WorkDate = new DateOnly(2026, 12, 1),
            CheckInUtc = new DateTimeOffset(2026, 12, 1, 8, 0, 0, TimeSpan.Zero),
            Status = AttendanceStatus.Present
        };

        var exception = Assert.Throws<PayrollCalculationException>(() => Calculate(
            employee,
            new DateOnly(2026, 12, 1),
            new DateOnly(2026, 12, 1),
            [rule],
            sessions: [session]));

        Assert.Contains(exception.Errors, error => error.Contains("incomplete", StringComparison.OrdinalIgnoreCase));
    }

    private static Employee CreateEmployee(DateOnly hireDate)
    {
        var company = new Company
        {
            Id = Guid.NewGuid(),
            Name = "Payroll test company",
            TimeZoneId = "UTC"
        };

        return new Employee
        {
            Id = Guid.NewGuid(),
            CompanyId = company.Id,
            Company = company,
            EmployeeCode = "PAY-001",
            FullName = "Payroll Test Employee",
            HireDate = hireDate,
            Status = EmploymentStatus.Active
        };
    }

    private static EmployeeSalaryRule CreateRule(
        Employee employee,
        WageType wageType,
        decimal? monthlySalary = null,
        decimal? dailyRate = null,
        decimal? hourlyRate = null) =>
        new()
        {
            Id = Guid.NewGuid(),
            EmployeeId = employee.Id,
            Employee = employee,
            EffectiveFrom = new DateOnly(2026, 1, 1),
            WageType = wageType,
            MonthlySalary = monthlySalary,
            DailyRate = dailyRate,
            HourlyRate = hourlyRate,
            LateDeductionMode = LateDeductionMode.RecordOnly,
            AbsenceDeductionMode = AbsenceDeductionMode.RecordOnly,
            OvertimeMode = OvertimeMode.Unpaid
        };

    private static AttendanceSession CreateSession(
        Employee employee,
        DateOnly date,
        DateTimeOffset checkIn,
        DateTimeOffset checkOut,
        decimal? expectedPaidHours,
        TimeOnly? scheduledStart = null)
    {
        var session = new AttendanceSession
        {
            Id = Guid.NewGuid(),
            EmployeeId = employee.Id,
            Employee = employee,
            WorkDate = date,
            CheckInUtc = checkIn,
            CheckOutUtc = checkOut,
            ExpectedPaidHours = expectedPaidHours,
            ScheduledStartLocal = scheduledStart,
            Status = AttendanceStatus.Present
        };
        return session;
    }

    private static PayrollCalculationResult Calculate(
        Employee employee,
        DateOnly startsOn,
        DateOnly endsOn,
        IReadOnlyList<EmployeeSalaryRule> rules,
        IReadOnlyDictionary<DateOnly, PayrollScheduleDay>? schedules = null,
        IReadOnlyList<AttendanceSession>? sessions = null,
        IReadOnlyList<LeaveRequest>? leaves = null,
        IReadOnlyList<OvertimeRecord>? overtime = null,
        IReadOnlyList<FinancialTransaction>? transactions = null) =>
        PayrollCalculationService.Calculate(
            employee,
            startsOn,
            endsOn,
            TimeZoneInfo.Utc,
            rules,
            schedules ?? new Dictionary<DateOnly, PayrollScheduleDay>(),
            sessions ?? Array.Empty<AttendanceSession>(),
            leaves ?? Array.Empty<LeaveRequest>(),
            overtime ?? Array.Empty<OvertimeRecord>(),
            transactions ?? Array.Empty<FinancialTransaction>());
}
