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

        var transactionEntity = model.FindEntityType(typeof(FinancialTransaction));
        Assert.NotNull(transactionEntity);
        var idempotencyIndex = Assert.Single(transactionEntity!.GetIndexes()
            .Where(index => index.Properties.Any(property => property.Name == nameof(FinancialTransaction.IdempotencyKey))));

        Assert.True(idempotencyIndex.IsUnique);
        Assert.Equal("\"IdempotencyKey\" IS NOT NULL", idempotencyIndex.GetFilter());
    }
}
