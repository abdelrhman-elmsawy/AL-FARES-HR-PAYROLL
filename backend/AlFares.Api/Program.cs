using AlFares.Api.Data;
using Microsoft.EntityFrameworkCore;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddEndpointsApiExplorer();
builder.Services.AddProblemDetails();

var connectionString = builder.Configuration.GetConnectionString("DefaultConnection");
var databaseConfigured = !string.IsNullOrWhiteSpace(connectionString);

if (databaseConfigured)
{
    builder.Services.AddDbContext<AlFaresDbContext>(options =>
        options.UseNpgsql(connectionString));
}

var app = builder.Build();

app.UseExceptionHandler();
app.UseHttpsRedirection();

app.MapGet("/health", () => Results.Ok(new
{
    status = "ok",
    service = "Al Fares HR & Payroll API",
    timestampUtc = DateTimeOffset.UtcNow
})).WithName("HealthCheck").WithTags("System");

if (databaseConfigured)
{
    app.MapGet("/health/database", async (AlFaresDbContext db, CancellationToken cancellationToken) =>
    {
        var canConnect = await db.Database.CanConnectAsync(cancellationToken);
        return canConnect
            ? Results.Ok(new { status = "connected", provider = "PostgreSQL" })
            : Results.Problem(
                title: "Database unavailable",
                detail: "The API cannot connect to the configured PostgreSQL database.",
                statusCode: StatusCodes.Status503ServiceUnavailable);
    }).WithName("DatabaseHealthCheck").WithTags("System");
}
else
{
    app.MapGet("/health/database", () => Results.Json(
        new { status = "not_configured", provider = "PostgreSQL" },
        statusCode: StatusCodes.Status503ServiceUnavailable))
        .WithName("DatabaseHealthCheck").WithTags("System");
}

app.Run();

public partial class Program { }
