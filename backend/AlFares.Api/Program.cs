var builder = WebApplication.CreateBuilder(args);

builder.Services.AddEndpointsApiExplorer();
builder.Services.AddProblemDetails();

var app = builder.Build();

app.UseExceptionHandler();
app.UseHttpsRedirection();

app.MapGet("/health", () => Results.Ok(new
{
    status = "ok",
    service = "Al Fares HR & Payroll API",
    timestampUtc = DateTimeOffset.UtcNow
})).WithName("HealthCheck").WithTags("System");

app.Run();

public partial class Program { }
