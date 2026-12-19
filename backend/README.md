# Backend

ASP.NET Core Web API targeting .NET 10 with Entity Framework Core, ASP.NET Identity, JWT authentication, and PostgreSQL.

## Implemented
- `GET /health` and `GET /health/database`.
- ASP.NET Identity users and roles: Manager, Accountant, Supervisor, Employee.
- JWT login at `POST /api/auth/login` and current user at `GET /api/auth/me`.
- Password policy, temporary account lockout, and IP-based login rate limit.
- One-time bootstrap of the first manager when `Bootstrap:ManagerUsername` and `Bootstrap:ManagerPassword` are provided and no users exist.
- Company-scoped employee list and details.
- Manager-only employee creation, including effective-dated wage policy validation and audit logging.
- EF Core domain model for employee compensation, work schedules, attendance sessions/events, breaks, finance transactions, payroll snapshots/lines, payments, allocations, and audit logs.

## Configure

Use environment variables or local user-secrets. Never commit production credentials.

Required configuration:
- `ConnectionStrings__DefaultConnection`
- `Jwt__SigningKey` (random secret of at least 32 bytes)
- `Jwt__Issuer`
- `Jwt__Audience`

For first-run manager bootstrap, set:
- `Bootstrap__ManagerUsername`
- `Bootstrap__ManagerPassword` (12+ characters with upper/lowercase, digit, and symbol)
- `Bootstrap__CompanyName`

The manager bootstrap only creates the first account when the identity user store is empty. There is no public registration endpoint.

## Run with Docker Compose

From the repository root, copy `.env.example` to `.env`, replace all placeholder secrets, then run:

```powershell
docker compose up --build
```

## Run API directly

The PostgreSQL schema must exist before starting the API. For a fresh local database, apply `backend/database/001_initial_schema.sql` using `psql`, then set the environment variables listed above.

```powershell
dotnet restore .\AlFares.Api\AlFares.Api.csproj
dotnet run --project .\AlFares.Api\AlFares.Api.csproj
```

## API routes

- `POST /api/auth/login`
- `GET /api/auth/me`
- `GET /api/employees` (Manager, Accountant, Supervisor)
- `GET /api/employees/{id}` (Manager, Accountant)
- `POST /api/employees` (Manager only)
- `GET /health`
- `GET /health/database`

## Database schema

The repository currently uses `backend/database/001_initial_schema.sql` as the fresh-volume baseline for Docker Compose. The EF Core model is tested separately. A reviewed EF Core migration chain and controlled upgrade scripts for existing deployments remain to be added. Do not delete a PostgreSQL volume or apply a fresh schema over a database containing real data.
