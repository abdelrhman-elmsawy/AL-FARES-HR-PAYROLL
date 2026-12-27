using AlFares.Api.Domain;
using AlFares.Api.Services;

namespace AlFares.Tests;

public sealed class PayrollPaymentServiceTests
{
    [Fact]
    public void Apply_PartialPayment_UpdatesPaidAmountAndOutstandingBalance()
    {
        var item = CreateItem(netPayable: 1250m);

        PayrollPaymentService.Apply(item, 400m);

        Assert.Equal(400m, item.PaidAmount);
        Assert.Equal(850m, item.BalanceDue);
    }

    [Fact]
    public void Apply_SecondPartialPayment_UsesRemainingBalance()
    {
        var item = CreateItem(netPayable: 1250m, paidAmount: 400m);

        PayrollPaymentService.Apply(item, 350m);

        Assert.Equal(750m, item.PaidAmount);
        Assert.Equal(500m, item.BalanceDue);
    }

    [Fact]
    public void Apply_FullRemainingPayment_SettlesItemExactly()
    {
        var item = CreateItem(netPayable: 1250m, paidAmount: 400m);

        PayrollPaymentService.Apply(item, 850m);

        Assert.Equal(1250m, item.PaidAmount);
        Assert.Equal(0m, item.BalanceDue);
        Assert.Throws<InvalidOperationException>(() =>
            PayrollPaymentService.Apply(item, 0.01m));
    }

    [Fact]
    public void Apply_RejectsOverpayment_WithoutChangingItem()
    {
        var item = CreateItem(netPayable: 1250m, paidAmount: 400m);

        Assert.Throws<ArgumentOutOfRangeException>(() =>
            PayrollPaymentService.Apply(item, 850.01m));

        Assert.Equal(400m, item.PaidAmount);
        Assert.Equal(850m, item.BalanceDue);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void Apply_RejectsNonPositivePayment(decimal amount)
    {
        var item = CreateItem(netPayable: 1250m);

        Assert.Throws<ArgumentOutOfRangeException>(() =>
            PayrollPaymentService.Apply(item, amount));

        Assert.Equal(0m, item.PaidAmount);
        Assert.Equal(1250m, item.BalanceDue);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-100)]
    public void Apply_RejectsItemsWithoutEmployeePayableBalance(decimal netPayable)
    {
        var item = CreateItem(netPayable);

        Assert.Throws<InvalidOperationException>(() =>
            PayrollPaymentService.Apply(item, 1m));

        Assert.Equal(0m, item.PaidAmount);
    }

    [Fact]
    public void Apply_RoundsToTwoDecimalsAwayFromZero()
    {
        var item = CreateItem(netPayable: 100m);

        PayrollPaymentService.Apply(item, 10.125m);

        Assert.Equal(10.13m, item.PaidAmount);
        Assert.Equal(89.87m, item.BalanceDue);
    }

    [Fact]
    public void Apply_NullItem_ThrowsArgumentNullException()
    {
        Assert.Throws<ArgumentNullException>(() => PayrollPaymentService.Apply(null!, 10m));
    }

    [Fact]
    public void Apply_RoundedAmountExceedingOutstandingBalance_IsRejected()
    {
        var item = CreateItem(netPayable: 100m);

        Assert.Throws<ArgumentOutOfRangeException>(() =>
            PayrollPaymentService.Apply(item, 100.005m));

        Assert.Equal(0m, item.PaidAmount);
        Assert.Equal(100m, item.BalanceDue);
    }

    private static PayrollItem CreateItem(decimal netPayable, decimal paidAmount = 0m)
    {
        var company = new Company
        {
            Id = Guid.NewGuid(),
            Name = "Payroll payment test",
            TimeZoneId = "UTC"
        };
        var employee = new Employee
        {
            Id = Guid.NewGuid(),
            CompanyId = company.Id,
            Company = company,
            EmployeeCode = "PAY-001",
            FullName = "Payment Test Employee",
            HireDate = new DateOnly(2026, 1, 1)
        };
        var period = new PayrollPeriod
        {
            Id = Guid.NewGuid(),
            CompanyId = company.Id,
            StartsOn = new DateOnly(2026, 1, 1),
            EndsOn = new DateOnly(2026, 1, 31),
            CreatedByUserId = Guid.NewGuid()
        };

        return new PayrollItem
        {
            Id = Guid.NewGuid(),
            PayrollPeriodId = period.Id,
            PayrollPeriod = period,
            EmployeeId = employee.Id,
            Employee = employee,
            NetPayable = netPayable,
            PaidAmount = paidAmount,
            BalanceDue = netPayable - paidAmount
        };
    }
}
