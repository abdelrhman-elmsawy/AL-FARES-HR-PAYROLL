# Free evaluation deployment — Al Fares HR & Payroll

## Architecture

- Frontend: GitHub Pages, using the repository's `github.io` project URL.
- Backend: MonsterASP.NET Free, ASP.NET Core .NET 10.
- Database: the one free PostgreSQL database offered with the MonsterASP free website.

## Free plan constraints

MonsterASP currently advertises one website, 5 GB website storage, 256 MB RAM, and one database up to 1 GB on its $0 plan, with no credit card required. Its free plan requires manual Git pull/publish; automatic GitHub webhook deployment is Premium. HTTPS for a free subdomain must be requested from support.

**Do not use this free deployment for real employee records, personal data, payroll or production workloads.** MonsterASP's Terms of Service explicitly restrict free hosting to development, testing, learning and evaluation; they disclaim SLA, backups and availability guarantees and may archive/delete inactive or unverified free sites.

## API deployment

1. Create one MonsterASP Free website, select ASP.NET Core / .NET 10.
2. In Websites → your website → Git deploy, connect `https://github.com/abdelrhman-elmsawy/AL-FARES-HR-PAYROLL.git`, choose branch `main`, deployment type `Build .NET app`, and select `backend/AlFares.Api/AlFares.Api.csproj`.
3. Create one PostgreSQL database (up to 1 GB). Run `backend/database/001_initial_schema.sql` once using WebPGSQL/Adminer.
4. In the website's Environment Variables configure:
   - `ConnectionStrings__DefaultConnection`: copy the Npgsql connection string from the database's Local access tab (keep it secret).
   - `Jwt__SigningKey`: unique random value of at least 32 bytes.
   - `Jwt__Issuer`: `AlFares.HR`.
   - `Jwt__Audience`: `AlFares.HR.Client`.
   - `Bootstrap__ManagerUsername`: initial manager username.
   - `Bootstrap__ManagerPassword`: strong unique password, 12+ characters and all required character classes.
   - `Bootstrap__CompanyName`: company display name.
   - `Frontend__Origin`: `https://abdelrhman-elmsawy.github.io` (the Pages origin, no repository path).
5. Request free HTTPS activation for the website's MonsterASP subdomain from MonsterASP support. Do not send JWTs or credentials over HTTP.
6. Pull and Build & Publish the selected .NET project from Git deploy.
7. Verify `https://YOUR-API-HOST/health` and `/health/database` before connecting the frontend.

## Frontend on GitHub Pages

1. In repository Settings → Secrets and variables → Actions → Variables, create `VITE_API_BASE_URL` with the HTTPS API origin only, e.g. `https://YOUR-API-HOST` (no trailing slash and no `/api`).
2. In repository Settings → Pages → Build and deployment, set Source to GitHub Actions.
3. Run the `Deploy GitHub Pages` workflow from Actions. The workflow also runs after relevant pushes to main once `VITE_API_BASE_URL` has been configured.

The frontend build uses `/AL-FARES-HR-PAYROLL/` as the GitHub Pages base path and sends API requests to `VITE_API_BASE_URL`.

## Ongoing updates

- Frontend: auto-deploys through GitHub Actions on relevant pushes to `main`.
- Backend: on the free MonsterASP plan, manually click Pull latest then Build & Publish for backend changes.
- Database schema changes: apply a reviewed SQL migration before deploying code that needs it; do not rerun the initial schema over an existing populated database.

Never commit secrets, database connection strings, passwords, real employee data or payroll records.