# AL FARES HR & Payroll

**شركة الفارس لتجارة واستيراد الأدوات المنزلية**

نظام ويب عربي لإدارة العاملين والحضور والانصراف والمرتبات والسُلف والمسحوبات.

## Current delivery status

- [x] React + TypeScript + Vite Arabic RTL frontend foundation.
- [x] Al Fares navy / gold / cream design system and sidebar branding artwork.
- [x] ASP.NET Core .NET 10 API host and health endpoints.
- [x] PostgreSQL EF Core domain model and baseline SQL schema.
- [x] Salary-policy validation and payroll totals calculation services.
- [x] Initial backend unit tests and GitHub Actions build/test workflow.
- [x] Docker Compose foundation for PostgreSQL, API, and frontend.
- [ ] Authentication, role-based authorization, and manager approval enforcement.
- [ ] Employee management API and frontend forms connected to the database.
- [ ] Attendance, breaks, leaves, and shared-device PIN workflows.
- [ ] Financial transactions, payroll processing, payments, and reporting.
- [ ] Full integration/security testing and production deployment hardening.

The current dashboard is a UI foundation. Operational employee and payroll data entry is not enabled yet.

## Technology

- Frontend: React, TypeScript, Vite.
- Backend: ASP.NET Core Web API on .NET 10.
- Data: PostgreSQL and Entity Framework Core.
- Currency: EGP.
- Display timezone: Africa/Cairo.
- Language: Arabic RTL.

## Local run with Docker

1. Copy `.env.example` to `.env`.
2. Set a long, unique local value for `POSTGRES_PASSWORD` in `.env`. Keep `.env` private; it is ignored by Git.
3. Run:

```bash
docker compose up --build
```

Local addresses:
- Frontend: http://localhost:3000
- API health: http://localhost:8080/health
- Database health: http://localhost:8080/health/database

The initial PostgreSQL schema is mounted as an initialization script. PostgreSQL runs it only when the data volume is first created. Existing database volumes are not overwritten.

## Developer checks

Frontend:

```bash
npm install
npm run typecheck
npm run build
```

Backend:

```bash
dotnet restore backend/AlFares.Tests/AlFares.Tests.csproj
dotnet build backend/AlFares.Tests/AlFares.Tests.csproj --configuration Release
dotnet test backend/AlFares.Tests/AlFares.Tests.csproj --configuration Release
```

## Approved operating rules

- Each employee has an effective-dated monthly, daily, or hourly compensation policy.
- Company work schedules can be customized per employee.
- Attendance can be recorded by the employee or authorized staff.
- Shared-device attendance supports employee PIN and supervisor recording.
- Late deductions follow the employee's policy.
- Overtime is paid only under the employee's configured policy and required approval.
- Lunch and permissions have explicit paid/unpaid classifications.
- Only the manager can approve payroll.
- Approved financial transactions are corrected through traceable adjustments or reversals, not silent deletion.

## Security

Do not store real employee personal data, credentials, tokens, or production database files in this repository. It is currently configured as a public repository; switch it to **Private** before adding real company or employee information.
