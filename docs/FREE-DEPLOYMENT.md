# Free evaluation deployment — Al Fares HR & Payroll

## Architecture

- Frontend: GitHub Pages, using the repository project URL.
- Backend: Render Web Service, Docker runtime, branch `main`.
- Database: Render PostgreSQL Free, in the same Frankfurt region as the API.

## Free plan limitations

- A free Render web service spins down after 15 minutes without inbound traffic and may take about a minute to wake on the next request.
- A free Render PostgreSQL database has 1 GB of storage and expires 30 days after creation. It has no managed backups; after expiry, it becomes inaccessible, and Render deletes it after the 14-day grace period unless upgraded.
- Do not use this setup for real employee records, personal data, payroll or production workloads. Use synthetic test data only.
- Render may require payment information on the account before it allows a free Postgres database to be created. Select only the `Free` plan; do not choose a paid plan.

## Create the database

1. In Render, open **My Workspace → New → PostgreSQL**.
2. Name it `al-fares-hr-db`, select **Free**, choose **Frankfurt**, and create it.
3. Copy the database's **Internal Database URL** from its Connect panel. Keep it private.
4. Do not store any real employee or payroll data in this 30-day evaluation database.

## Create the API web service

1. In Render, open **My Workspace → New → Web Service** and connect the public repository `https://github.com/abdelrhman-elmsawy/AL-FARES-HR-PAYROLL`.
2. Select branch `main`, runtime **Docker**, plan **Free**, and region **Frankfurt**.
3. Set the Dockerfile path to `backend/AlFares.Api/Dockerfile` and Docker context to the repository root (`.`).
4. Set the health check path to `/health`.
5. Add these environment variables in Render (never commit them):

| Variable | Value |
| --- | --- |
| `ConnectionStrings__DefaultConnection` | The Postgres Internal Database URL |
| `Jwt__SigningKey` | A unique random secret of at least 32 UTF-8 bytes |
| `Jwt__Issuer` | `AlFares.HR` |
| `Jwt__Audience` | `AlFares.HR.Client` |
| `Bootstrap__ManagerUsername` | The first manager's username |
| `Bootstrap__ManagerPassword` | A unique password of 12+ characters meeting the configured password policy |
| `Bootstrap__CompanyName` | `شركة الفارس لتجارة واستيراد الأدوات المنزلية` |
| `Frontend__Origin` | `https://abdelrhman-elmsawy.github.io` |
| `Database__ApplyBaselineSchema` | `true` |
| `ForwardedHeaders__Enabled` | `true` |

The container includes `backend/database/001_initial_schema.sql`. When the API starts with `Database__ApplyBaselineSchema=true`, it applies the baseline only if the public database schema has zero tables. If it finds a partially initialized schema, startup fails rather than changing it silently. The baseline script is not a versioned migration system; future schema changes require reviewed migrations.

Render supplies `PORT` automatically. The API binds to it and trusts forwarded protocol headers only when `ForwardedHeaders__Enabled=true`, which should be set only on the Render-hosted service behind Render's proxy.

## Connect GitHub Pages to the API

1. After the Render API deploy is live, verify `https://YOUR-API.onrender.com/health` and `/health/database`.
2. In GitHub repository **Settings → Secrets and variables → Actions → Variables**, create `VITE_API_BASE_URL` with the API origin only, for example `https://YOUR-API.onrender.com` (no trailing slash and no `/api`).
3. In **Settings → Pages → Build and deployment**, choose **GitHub Actions** as the source.
4. Run **Deploy GitHub Pages** from Actions. It will also run after frontend changes on `main` once the variable is configured.

The frontend is built with the project base path `/AL-FARES-HR-PAYROLL/`. The API CORS origin is the GitHub Pages site origin without the repository path.

## Ongoing updates

- Frontend: auto-deploys through GitHub Actions after relevant pushes to `main`, once `VITE_API_BASE_URL` exists.
- Backend: Render automatically deploys changes from `main`.
- Database: do not rerun the baseline script over an existing schema. Apply reviewed, versioned SQL migrations for later schema updates.
- Before the free Postgres database expires, export any test data you need. The free database has no backup service.

Never commit secrets, database connection strings, passwords, real employee data or payroll records.
