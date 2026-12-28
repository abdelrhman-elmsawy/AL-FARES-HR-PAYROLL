using AlFares.Api.Data;
using AlFares.Api.Domain;
using Microsoft.EntityFrameworkCore;

namespace AlFares.Tests;

public sealed class DatabaseModelTests
{
    [Fact]
    public void Model_ContainsCoreTablesAndEnforcesFinanceIdempotencyIndex()
    {
        var options = new DbContextOptionsBuilder<AlFaresDbContext>()
            .UseNpgsql("Host=localhost;Database=alfare_hr_test;Username=test;Password=test")
            .Options;

        using var context = new AlFaresDbContext(options);
        var model = context.Model;

        Assert.Equal("companies", model.FindEntityType(typeof(Company))?.GetTableName());
        Assert.Equal("employees", model.FindEntityType(typeof(Employee))?.GetTableName());
        Assert.Equal("attendance_sessions", model.FindEntityType(typeof(AttendanceSession))?.GetTableName());
        Assert.Equal("payroll_items", model.FindEntityType(typeof(PayrollItem))?.GetTableName());
        Assert.Equal("work_shifts", model.FindEntityType(typeof(WorkShift))?.GetTableName());
        Assert.Equal("company_work_schedules", model.FindEntityType(typeof(CompanyWorkSchedule))?.GetTableName());
        Assert.Equal("employee_attendance_pins", model.FindEntityType(typeof(EmployeeAttendancePin))?.GetTableName());
        Assert.Equal("leave_requests", model.FindEntityType(typeof(LeaveRequest))?.GetTableName());
        Assert.Equal("overtime_records", model.FindEntityType(typeof(OvertimeRecord))?.GetTableName());
        Assert.Equal("work_shifts", model.FindEntityType(typeof(WorkShift))?.GetTableName());
        Assert.Equal("company_work_schedules", model.FindEntityType(typeof(CompanyWorkSchedule))?.GetTableName());
        Assert.Equal("employee_work_schedules", model.FindEntityType(typeof(EmployeeWorkSchedule))?.GetTableName());

        var employeeScheduleEntity = model.FindEntityType(typeof(EmployeeWorkSchedule));
        Assert.NotNull(employeeScheduleEntity);
        Assert.Contains(employeeScheduleEntity!.GetIndexes(), index =>
            index.IsUnique
            && index.Properties.Select(property => property.Name)
                .SequenceEqual(new[]
                {
                    nameof(EmployeeWorkSchedule.EmployeeId),
                    nameof(EmployeeWorkSchedule.DayOfWeek),
                    nameof(EmployeeWorkSchedule.EffectiveFrom)
                }));
        Assert.NotNull(model.FindEntityType(typeof(AttendanceSession))?
            .FindProperty(nameof(AttendanceSession.ScheduledStartLocal)));
        Assert.NotNull(model.FindEntityType(typeof(AttendanceSession))?
            .FindProperty(nameof(AttendanceSession.ExpectedPaidHours)));

        var pinEntity = model.FindEntityType(typeof(EmployeeAttendancePin));
        Assert.NotNull(pinEntity);
        Assert.Contains(pinEntity!.GetIndexes(), index =>
            index.IsUnique && index.Properties.Any(property => property.Name == nameof(EmployeeAttendancePin.EmployeeId)));

        var attendanceEntity = model.FindEntityType(typeof(AttendanceSession));
        Assert.NotNull(attendanceEntity);
        var openSessionIndex = Assert.Single(
            attendanceEntity!.GetIndexes(),
            index => index.Properties.Any(property => property.Name == nameof(AttendanceSession.EmployeeId))
                && index.IsUnique);
        Assert.Equal("\"CheckOutUtc\" IS NULL", openSessionIndex.GetFilter());

        var breakEntity = model.FindEntityType(typeof(BreakRecord));
        Assert.NotNull(breakEntity);
        var openBreakIndex = Assert.Single(
            breakEntity!.GetIndexes(),
            index => index.Properties.Any(property => property.Name == nameof(BreakRecord.AttendanceSessionId))
                && index.IsUnique);
        Assert.Equal("\"Status\" = 1", openBreakIndex.GetFilter());
        Assert.Equal("IX_break_records_OneOpenPerSession", openBreakIndex.GetDatabaseName());

        var overtimeEntity = model.FindEntityType(typeof(OvertimeRecord));
        Assert.NotNull(overtimeEntity);
        var activeOvertimeIndex = Assert.Single(
            overtimeEntity!.GetIndexes(),
            index => index.Properties.Any(property => property.Name == nameof(OvertimeRecord.AttendanceSessionId))
                && index.IsUnique);
        Assert.Equal("\"Status\" IN (1, 2)", activeOvertimeIndex.GetFilter());
        Assert.Equal("IX_overtime_records_OneActivePerSession", activeOvertimeIndex.GetDatabaseName());

        var transactionEntity = model.FindEntityType(typeof(FinancialTransaction));
        Assert.NotNull(transactionEntity);
        var idempotencyIndex = Assert.Single(
            transactionEntity!.GetIndexes(),
            index => index.Properties.Any(property => property.Name == nameof(FinancialTransaction.IdempotencyKey)));

        Assert.True(idempotencyIndex.IsUnique);
        Assert.Equal("\"IdempotencyKey\" IS NOT NULL", idempotencyIndex.GetFilter());

        var reversalIndex = Assert.Single(
            transactionEntity.GetIndexes(),
            index => index.Properties.Any(property => property.Name == nameof(FinancialTransaction.ReversesTransactionId)));
        Assert.True(reversalIndex.IsUnique);
        Assert.Equal("\"ReversesTransactionId\" IS NOT NULL", reversalIndex.GetFilter());

        var paymentEntity = model.FindEntityType(typeof(EmployeePayment));
        Assert.NotNull(paymentEntity);
        var paymentIdempotencyIndex = Assert.Single(
            paymentEntity!.GetIndexes(),
            index => index.Properties.Any(property => property.Name == nameof(EmployeePayment.IdempotencyKey)));
        Assert.True(paymentIdempotencyIndex.IsUnique);
        Assert.Equal("\"IdempotencyKey\" IS NOT NULL", paymentIdempotencyIndex.GetFilter());

        Assert.Equal("advance_plans", model.FindEntityType(typeof(AdvancePlan))?.GetTableName());
        var salaryRuleEntity = model.FindEntityType(typeof(EmployeeSalaryRule));
        Assert.NotNull(salaryRuleEntity?.FindProperty(nameof(EmployeeSalaryRule.WeeklySalary)));
        Assert.NotNull(salaryRuleEntity?.FindProperty(nameof(EmployeeSalaryRule.PayCycle)));

        var payrollPeriodEntity = model.FindEntityType(typeof(PayrollPeriod));
        Assert.NotNull(payrollPeriodEntity);
        var activePeriodIndex = Assert.Single(
            payrollPeriodEntity!.GetIndexes(),
            index => index.IsUnique && index.GetDatabaseName() == "IX_payroll_periods_ActiveCompanyCycleDates");
        Assert.Equal("\"Status\" <> 7", activePeriodIndex.GetFilter());
    }
}
