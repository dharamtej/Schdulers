# CareerPanda — Schedulers Repository

Background job fetching system for CareerPanda. Fetches jobs from multiple APIs across 7 categories, stores them in PostgreSQL, and exposes a REST API + Hangfire dashboard for management.

## Repository Structure

```
Schdulers/
├── BackgroundJobs/          .NET 8 API project (backend)
│   ├── CareerPandaWeb/      ASP.NET Core API + controllers
│   ├── CareerPandaBL/       Business logic + background job handlers
│   ├── DataAccess/          EF Core entities + PostgreSQL DA
│   ├── Framework/           Shared utilities, config, auth
│   ├── tools/sql/           Database migration scripts (run in order)
│   └── Dockerfile           Production build for Railway
├── UI/
│   ├── src/components/
│   │   └── JobDashboard.jsx React dashboard component
│   └── README.md            Setup instructions for the UI
└── railway.toml             Railway deployment config
```

## Quick Start

### 1. Database Migrations

Run these SQL files in order against your PostgreSQL database:

```sql
\i BackgroundJobs/tools/sql/001_add_raw_jobs_fetch_columns.sql
\i BackgroundJobs/tools/sql/002_create_api_job_fetch_runs.sql
\i BackgroundJobs/tools/sql/003_add_company_name_to_raw_jobs.sql
\i BackgroundJobs/tools/sql/004_add_job_link_unique_constraint.sql
\i BackgroundJobs/tools/sql/005_create_h1b_sponsors_table.sql
-- Then load the H1B sponsor data (33,585 companies):
\i 005_create_h1b_sponsors.sql   -- generated separately from USCIS CSV
```

### 2. Local Development

```bash
cd BackgroundJobs

# Set connection string via User Secrets
dotnet user-secrets set "Connection:Connection" "postgresql://user:pass@host:port/db" --project CareerPandaWeb

dotnet restore
dotnet run --project CareerPandaWeb
```

Open:
- Swagger UI: http://localhost:5280/swagger
- Hangfire Dashboard: http://localhost:5280/hangfire

### 3. Deploy to Railway

See [Railway Deployment](#railway-deployment) section below.

## API Keys Required

Set these in `appsettings.json` or as Railway environment variables:

| Key | Source | Cost |
|-----|--------|------|
| `JSearchApiKey` | [rapidapi.com → JSearch](https://rapidapi.com/letscrape-6bRBa3QguO5/api/jsearch) | Free 200 req/mo |
| `UsaJobsAuthKey` | [developer.usajobs.gov](https://developer.usajobs.gov/) | Free |
| `MuseApiKey` | [themuse.com/developers](https://www.themuse.com/developers) | Free |

## Job Categories

| Category | JobType | API Source | Daily Schedule (UTC) |
|----------|---------|------------|---------------------|
| All Jobs | `AllJobs` | JSearch | 1:00 AM |
| Startup Jobs | `StartupJobs` | TheMuse | 2:00 AM |
| University Jobs | `UniversityJobs` | USAJobs.gov | 3:00 AM |
| Non-Profit Jobs | `NonProfitJobs` | TheMuse | 4:00 AM |
| Contract Jobs | `ContractJobs` | JSearch | 12:00 AM |
| H1B Jobs | `H1BJobs` | JSearch | 5:00 AM |
| Prime Vendor Jobs | `PrimeVendorJobs` | JSearch | 6:00 AM |

## Trigger a Fetch Manually

```bash
# Get auth token first
POST /api/login   { "email": "...", "password": "..." }

# Trigger any category
POST /api/fetchjobs/alljobs/run
{ "hoursBack": 24, "maxPages": 50, "parallelPages": 3, "searchQuery": "java developer" }

# Check status
GET /api/fetchjobs/run/{runId}
```

## Railway Deployment

1. Push this repo to GitHub
2. In Railway: **New Project → Deploy from GitHub → Select this repo**
3. Railway auto-detects `railway.toml` at the root
4. Set these environment variables in Railway Dashboard:

```
CAREERPANDA_DB_CONNECTION   = postgresql://user:pass@host:port/dbname
Crypto__Key                 = your-32-char-jwt-secret
JobApiSettings__JSearchApiKey     = your-rapidapi-key
JobApiSettings__UsaJobsAuthKey    = your-usajobs-key
JobApiSettings__MuseApiKey        = your-muse-key
Redis__Enabled              = false
```

5. Deploy — Railway builds the Dockerfile and starts the service.
6. Access Hangfire dashboard at: `https://your-service.railway.app/hangfire`
