using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace AlFares.Api.Data;

public sealed class AlFaresDbContextFactory : IDesignTimeDbContextFactory<AlFaresDbContext>
{
    public AlFaresDbContext CreateDbContext(string[] args)
    {
        var connectionString = Environment.GetEnvironmentVariable("ConnectionStrings__DefaultConnection");

        if (string.IsNullOrWhiteSpace(connectionString))
        {
            throw new InvalidOperationException(
                "Set ConnectionStrings__DefaultConnection before creating or applying EF Core migrations.");
        }

        var options = new DbContextOptionsBuilder<AlFaresDbContext>()
            .UseNpgsql(connectionString)
            .Options;

        return new AlFaresDbContext(options);
    }
}
