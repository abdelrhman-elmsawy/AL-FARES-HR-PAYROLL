# Free evaluation deployment — Al Fares HR & Payroll

## Architecture

- Frontend: GitHub Pages, using the repository project URL.
- Backend: MonsterASP.NET Free, ASP.NET Core .NET 10 hosted on IIS.
- Database: the single free PostgreSQL 18 database included with MonsterASP.

## Free plan limits and safety

The current Free plan advertises one website (5 GB storage, 256 MB RAM) and one database up to 1 GB, with no credit card required. Free websites use a `runasp.net` or `tryasp.net` subdomain. HTTPS must be requested from support on the Free plan. GitHub deployment is supported, but Free accounts use manual **Pull latest → Build & Publish**; automatic deploy on each push is a Premium feature. The Free plan does not include automatic daily backups, e-mail hosting, custom domains, or an availability guarantee. Traffic and features are limited.

**Important:** MonsterASP's Terms restrict Free hosting to development, testing, learning, and evaluation. Free plans are not intended or permitted for production workloads or processing personal data. Use synthetic demo employees and fake payroll records only. Do not enter real employee names, phone numbers, attendance, salaries, payroll or other personal information.

## 1. Use the existing free website

The MonsterASP account already has this website, and its dashboard currently reports it as Enabled on the Free plan with 256 MB RAM and 5 GB storage:

- Website: `al-fares-hr-payroll.flyasp.net`
- Runtime selected in Scripting: `.NET 10.x` (x86)

Do not create another website; the Free plan includes only one. Open this existing website in the Control Panel, then open its **Git deploy** section. Connect the repository:
   `https://github.com/abdelrhman-elmsawy/AL-FARES-HR-PAYROLL.git`
1. Select branch `main`, deployment type **Build .NET app**, and project:
   `backend/AlFares.Api/AlFares.Api.csproj`
2. Use **Pull latest** to fetch the code. The site is not changed until you click **Build & Publish**.

The project targets .NET 10 and explicitly uses the IIS in-process hosting model. The baseline SQL file is included in the published output.

## 2. Create PostgreSQL

1. In the same MonsterASP Control Panel, create the single included database and choose **PostgreSQL 18**.
2. Open the database's connection details and copy its internal Npgsql connection string. Use the internal hostname for the website-to-database connection; do not use a public remote hostname unless connecting from your own computer.
3. Keep the connection string private. Do not commit it to GitHub.

The free PostgreSQL database has a 1 GB storage limit. Remote access for external tools such as pgAdmin or DBeaver must be enabled in the Control Panel if you need it. The database is pooled through PgBouncer in transaction mode.

## 3. Configure the API

In the MonsterASP website, open **Scripting → Environment variables** and add the following values. They are per website; after saving them, click **Restart application** so ASP.NET Core reads the new settings. Also set `ASPNETCORE_ENVIRONMENT=Production`.

| Variable | Value |
| --- | --- |
| `ConnectionStrings__DefaultConnection` | The private internal Npgsql connection string from MonsterASP |
| `Jwt__SigningKey` | A unique random secret of at least 32 UTF-8 bytes |
| `Jwt__Issuer` | `AlFares.HR` |
| `Jwt__Audience` | `AlFares.HR.Client` |
| `Bootstrap__ManagerUsername` | A username for the initial manager |
| `Bootstrap__ManagerPassword` | A unique password of 12+ characters with uppercase, lowercase, digit and symbol |
| `Bootstrap__CompanyName` | `شركة الفارس لتجارة واستيراد الأدوات المنزلية` |
| `Frontend__Origin` | `https://abdelrhman-elmsawy.github.io` |
| `Database__ApplyBaselineSchema` | `true` |

The first startup applies `backend/database/001_initial_schema.sql` only when the database's public schema is completely empty. It checks for the baseline's 27 tables and does not overwrite an existing database. If it finds a partially initialized schema (1–26 tables), startup fails safely; stop and inspect the database instead of deleting tables or data.

After the first successful initialization, the same setting can remain `true`: later starts detect the existing schema and skip the SQL. This is a one-time baseline initializer, not a replacement for versioned migrations when the schema changes in future commits.

### Versioned database upgrades

The baseline initializer does **not** apply later migrations. For an existing database, apply the additive scripts below to the MonsterASP PostgreSQL database, in order, **before** publishing backend code that depends on them:

1. `backend/database/002_financial_reversal_uniqueness.sql` — adds a unique guard so one financial transaction can be reversed only once. It stops without changing data if duplicate reversals already exist.
2. `backend/database/003_attendance_overtime_active_uniqueness.sql` — adds guards for one open break and one pending/approved overtime request per attendance session. It stops if legacy duplicates already exist.
3. `backend/database/004_payroll_payment_idempotency.sql` — adds the nullable payment retry key and its unique partial index; existing payment rows are preserved.
4. `backend/database/005_weekly_payroll_and_advance_plans.sql` — adds weekly salary/pay-cycle columns on `employee_salary_rules`, `PayCycle` + active partial unique index on `payroll_periods`, and the `advance_plans` installment table + link columns on `financial_transactions`. Existing records are preserved with safe defaults (`PayCycle = Monthly` for existing salary rules, `PayCycle = All` for existing periods).

These scripts do not delete or rewrite employee, attendance, finance, or payroll records. **Do not run `001_initial_schema.sql` over an existing database.**

#### Automated migration workflow

The repository now includes **Actions → Production PostgreSQL Migrations**, a manual-only workflow on `main`. It has two modes:

- `preflight`: connects to the selected database, checks the exact database name, required tables/columns, and duplicate groups. It is read-only.
- `apply`: repeats the preflight, then runs migrations 002, 003, 004, and 005 in order and verifies all expected indexes, weekly payroll columns, and `advance_plans` schema. It requires an explicit backup confirmation.

To configure it:

1. In MonsterASP, enable PostgreSQL remote access and use the external database host/port for the GitHub runner. Do not use the internal website-to-database hostname here.
2. In GitHub, open **Settings → Secrets and variables → Actions → New repository secret** and add these five secrets from the MonsterASP database connection details:
   - `PRODUCTION_PGHOST` — external PostgreSQL host
   - `PRODUCTION_PGPORT` — external PostgreSQL port
   - `PRODUCTION_PGDATABASE` — exact database name
   - `PRODUCTION_PGUSER` — database username
   - `PRODUCTION_PGPASSWORD` — database password
3. Open **Actions → Production PostgreSQL Migrations → Run workflow**, select branch `main`, choose `preflight`, and enter the exact database name. Do not choose `apply` until the read-only preflight succeeds.
4. Export a fresh database backup and verify it can be restored. Then run the workflow again with `apply`, confirm the backup, and confirm that this Free-plan database contains synthetic demo data only.
5. After the migration workflow succeeds, open MonsterASP **Git Deploy**, click **Pull latest**, then **Build & Publish** to publish the matching backend code.
6. After publishing, run **Actions → MonsterASP Playwright Smoke Test** manually. It checks the live frontend, API health, PostgreSQL connectivity, and `/health/schema`. The schema endpoint verifies that all four required unique indexes are valid and that `employee_payments.IdempotencyKey` is `varchar(100)`. The smoke test uses mocked UI authentication and does not perform CRUD against production data or independently attest the deployed commit SHA.

If MonsterASP does not permit a secure remote connection from GitHub-hosted runners, use pgAdmin/psql from an authorized environment instead; do not expose database credentials in chat, repository files, or logs.

Never put secrets in `.env.example`, GitHub variables, source code, or commits. Keep the application's runtime connection string and JWT secret in MonsterASP Environment Variables, and keep the migration workflow's database credentials only in GitHub Actions Secrets.

## 4. Enable HTTPS for the API

On the Free plan, HTTPS for the free subdomain requires a support ticket. Ask MonsterASP support to activate a free Let's Encrypt certificate for the API website. Do not connect the frontend or send credentials until the HTTPS URL works.

After activation, verify:

- `https://YOUR-SITE.runasp.net/health`
- `https://YOUR-SITE.runasp.net/health/database`

The first endpoint should return `status: ok`; the second should return `status: connected` and `provider: PostgreSQL`.

## 5. Connect GitHub Pages

1. In the GitHub repository, open **Settings → Pages → Build and deployment** and choose **GitHub Actions** as the source.
2. Open **Settings → Secrets and variables → Actions → Variables** and create:
   - Name: `VITE_API_BASE_URL`
   - Value: the HTTPS API origin only, e.g. `https://YOUR-SITE.runasp.net` (no trailing slash and no `/api`).
3. Run the **Deploy GitHub Pages** workflow from the Actions tab.
4. Open the project page:
   `https://abdelrhman-elmsawy.github.io/AL-FARES-HR-PAYROLL/`

The Pages workflow builds the React frontend with the repository base path and embeds `VITE_API_BASE_URL`. The API's `Frontend__Origin` must be the Pages origin only, without the repository path.

## 6. Future updates

- Frontend changes on `main`: GitHub Actions builds and deploys GitHub Pages automatically.
- Backend changes on `main`: in MonsterASP GitHub Deploy, click **Pull latest**, then **Build & Publish**. Free plan does not automatically publish each Git push.
- Database schema changes: apply a reviewed, versioned SQL migration before deploying code that depends on it. Do not re-run the initial schema over an existing database.

## 7. Final checks

Use only fake test data on the Free plan. Verify manager sign-in, employee creation, attendance check-in/out, schedule editing, leave/overtime review, finance transactions, payroll calculation and payslip access before treating the demo as ready to show.

Official references:
- [MonsterASP Free ASP.NET hosting and plan limits](https://www.monsterasp.net/ASP.NET-Freehosting/)
- [MonsterASP GitHub deployment](https://www.monsterasp.net/GitHub-Deploy/)
- [MonsterASP PostgreSQL hosting](https://www.monsterasp.net/PostgreSQL-Hosting/)
- [MonsterASP Terms of Service](https://www.monsterasp.net/Terms/)
