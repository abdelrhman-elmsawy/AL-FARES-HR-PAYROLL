# Backend

ASP.NET Core Web API targeting .NET 10 with Entity Framework Core, ASP.NET Identity, JWT authentication, and PostgreSQL.

## Implemented
- `GET /health`, `GET /health/database`, and `GET /health/schema`. The schema endpoint verifies the required versioned PostgreSQL indexes and payroll idempotency column for migrations 002–004.
- ASP.NET Identity users and roles: Manager, Accountant, Supervisor, Employee.
- JWT login, current-user lookup, password changes, temporary account lockout, and IP-based login rate limiting.
- One-time bootstrap of the first manager when `Bootstrap:ManagerUsername` and `Bootstrap:ManagerPassword` are provided and no users exist.
- Company-scoped employee management and employee self-service account controls.
- Attendance check-in/out, shared-device PIN, breaks, daily attendance and attendance reporting.
- Work shifts, company weekly schedules, employee schedule overrides, and effective-dated shift changes.
- Leave types and requests with manager review; overtime requests with review and payroll integration.
- Financial transactions with approval, summaries, reversal, and audit logging.
- Payroll period creation, calculation, approval, employee payslips, and full or partial payment allocation.
- Frontend reports for attendance, financial transactions and payroll periods, with CSV export.
- Opt-in baseline-schema initialization for a completely empty PostgreSQL database. It refuses partially populated schemas and is not a replacement for versioned migrations.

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

## API route groups

- `/api/auth/*`: login, current user, and password change.
- `/api/employees/*`: company-scoped employee management, account administration, employee self-service, and work schedules.
- `/api/attendance/*`: check-in/out, breaks, daily attendance, and attendance reports.
- `/api/settings/*`: work shifts and company schedules.
- `/api/leaves/*`: leave types, requests, and manager review.
- `/api/overtime/*`: overtime requests and manager review.
- `/api/finance/*`: financial transactions, summaries, review, and reversal.
- `/api/payroll/*`: periods, calculation, approval, payment allocation, and employee payslips.
- `GET /health` and `GET /health/database`.

## Database schema

The repository uses `backend/database/001_initial_schema.sql` as the fresh-database baseline and `backend/database/002_*.sql` through `004_*.sql` as additive versioned upgrade scripts. The API project copies all SQL scripts into the published output under `database/`.

For the MonsterASP first deployment, set `Database__ApplyBaselineSchema=true` in the website's environment variables. At startup, the API checks the 27 known baseline tables and applies the SQL only when the public schema is completely empty. If all 27 baseline tables already exist, it skips initialization. If any other/partial schema is present, startup fails safely rather than attempting to modify it.

This is a one-time baseline initializer, not an automatic versioned migration runner. Apply the versioned SQL upgrade scripts manually and in numeric order before deploying code that depends on their schema changes. The current upgrade scripts add financial reversal uniqueness, active attendance/overtime uniqueness, and payroll payment idempotency. They include preflight checks or nullable additive changes and do not delete production rows. Do not delete a PostgreSQL database or apply a fresh schema over one containing data.
