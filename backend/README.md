# Backend

ASP.NET Core Web API targeting .NET 10 with Entity Framework Core and PostgreSQL.

## Current implementation
- API host with `GET /health`.
- PostgreSQL EF Core context and initial domain model for companies, employees, effective-dated salary policies, work schedules, attendance sessions/events, breaks, finance transactions, payroll snapshots/lines, payments, allocations, and audit logs.
- `GET /health/database` reports whether a configured PostgreSQL database is reachable.
- Business write endpoints and authentication are intentionally not exposed until the authorization layer is implemented.

## Configuration
Provide secrets and connection strings through environment variables or a local user-secrets store. Never commit production credentials.

PowerShell example:

```powershell
$env:ConnectionStrings__DefaultConnection = "Host=localhost;Port=5432;Database=alfare_hr;Username=alfare_app;Password=<local-secret>"
```

## Run

```powershell
dotnet restore .\AlFares.Api\AlFares.Api.csproj
dotnet run --project .\AlFares.Api\AlFares.Api.csproj
```

Health endpoints:
- `GET /health`
- `GET /health/database` (returns 503 until a connection string is configured and PostgreSQL is reachable)

## Database migrations

After installing the .NET EF tool for the matching EF Core major version:

```powershell
dotnet tool install --global dotnet-ef --version 10.0.0
dotnet ef migrations add InitialCreate --project .\AlFares.Api\AlFares.Api.csproj
dotnet ef database update --project .\AlFares.Api\AlFares.Api.csproj
```

Do not run migrations automatically on production startup. Review and apply migrations as a controlled deployment step.
