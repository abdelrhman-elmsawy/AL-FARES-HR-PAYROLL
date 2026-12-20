# Free deployment guide — Al Fares HR & Payroll

This deployment is intentionally split into a static frontend, a Docker-hosted ASP.NET Core API, and an external PostgreSQL database.

## Free-tier architecture

- Render Static Site (Free) for the React frontend.
- Render Web Service (Free, Docker) for the ASP.NET Core API.
- Neon PostgreSQL (Free) for persisted relational data.

This is a low-traffic evaluation setup, not a production recommendation for employee or payroll data. Free web instances sleep after inactivity and have limited compute. Neon Free has monthly compute and storage quotas and scales to zero. Render Free Postgres expires after 30 days; do not use it for persisted payroll data.

## Render API service

- Repository: this GitHub repository
- Branch: main
- Runtime: Docker
- Dockerfile: backend/AlFares.Api/Dockerfile
- Docker context: repository root
- Health check: /health
- Plan: Free

Set these environment variables in the Render dashboard (never commit their values):
- ConnectionStrings__DefaultConnection = Neon Npgsql connection string with SSL enabled
- Jwt__SigningKey = unique random secret, at least 32 bytes
- Jwt__Issuer = AlFares.HR
- Jwt__Audience = AlFares.HR.Client
- Bootstrap__ManagerUsername = chosen initial manager username
- Bootstrap__ManagerPassword = strong unique password (12+ chars, upper/lowercase, digit, symbol)
- Bootstrap__CompanyName = company display name
- Frontend__Origin = exact static-site origin, for example https://your-site.onrender.com

## Database initialization

Create a Neon Free Postgres project in a European region. Run backend/database/001_initial_schema.sql once in the Neon SQL Editor before starting the API for the first time. Save the database connection string in Render only. Use SSL.

## Render frontend static site

- Repository: this GitHub repository
- Branch: main
- Root Directory: frontend
- Build Command: npm install && npm run build
- Publish Directory: dist
- Plan: Free
- Build environment variable: VITE_API_BASE_URL = API service origin, e.g. https://your-api.onrender.com

The frontend uses a relative API URL when VITE_API_BASE_URL is unset, which keeps local Docker Compose and the Nginx reverse proxy working. For the split hosted deployment, the build-time variable points API requests to the Render web service.

## Operational constraints

- Free Render web services spin down after 15 minutes without inbound traffic and can take about a minute to wake.
- Neon Free has 100 CU-hours/project/month, 1 GB Postgres storage/project, 5 GB network transfer/project/month, and pauses compute after 5 minutes of inactivity.
- Do not store real employee or payroll information in this free evaluation deployment. Free tiers do not provide production-grade uptime, backups, or operational guarantees.
- Never put secrets, real credentials, or connection strings into Git.