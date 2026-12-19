# Backend

ASP.NET Core Web API targeting .NET 10.

## Current status
The initial API host and `GET /health` endpoint are scaffolded. Database persistence, authentication, authorization, and business modules are not implemented yet.

## Configuration
Provide secrets and connection strings through environment variables or a local user-secrets store. Never commit production credentials.

Example environment variable:

```powershell
$env:ConnectionStrings__DefaultConnection = "Host=localhost;Port=5432;Database=alfare_hr;Username=alfare_app;Password=<local-secret>"
```

## Run

```powershell
dotnet restore .\AlFares.Api\AlFares.Api.csproj
dotnet run --project .\AlFares.Api\AlFares.Api.csproj
```

Health endpoint: `GET /health`.
