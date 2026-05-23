# CareerPanda Job Dashboard UI

React component for managing and monitoring all 7 background job fetch categories.

## Features

- **Dashboard** — 7 category cards with live status, stats, cron schedule, Run Now button
- **Run History** — paginated table with filters, cancel running jobs, auto-refresh every 5s
- **Trigger Modal** — configure hours back, max pages, parallel pages, search query, location
- **Live Progress** — animated progress bar while a job is Running
- **Auto-flagging** — H1B jobs auto-flagged when company matches USCIS sponsor list

## Setup

### 1. Install dependencies

The component uses only React built-ins — no extra packages needed.
Make sure your project has:
- `react` + `react-dom`
- Tailwind CSS (or your existing CSS setup)
- Lucide icons (already uses Tabler icons via CDN if in claude.ai)

### 2. Add to your routing

```jsx
// App.jsx or your router file
import JobDashboard from './components/JobDashboard';

// Add this route:
<Route path="/admin/jobs" element={<JobDashboard />} />
```

### 3. Connect to the API

1. Open `/admin/jobs` in your browser
2. Enter your API base URL (e.g. `https://your-app.railway.app`)
3. Get a Bearer token: call `POST /api/login` with your admin credentials
4. Paste the token → click **Connect**

## API Endpoints Used

| Action | Endpoint |
|--------|----------|
| Load all runs | `GET /api/fetchjobs/runs` |
| Filter by category | `GET /api/fetchjobs/runs/{category}` |
| Trigger a fetch | `POST /api/fetchjobs/{category}/run` |
| Cancel a job | `POST /api/fetchjobs/cancel/{taskId}` |
| List categories | `GET /api/fetchjobs/categories` |

## Customizing the Schedule Display

The cron expressions shown in the dashboard come from `appsettings.json → JobScheduleSettings`.
To change a schedule:
1. Edit `BackgroundJobs/CareerPandaWeb/appsettings.json`
2. Update `CronExpression` for the desired category
3. Redeploy — Hangfire picks up the new schedule automatically on restart

## Categories

| Category | API Source | Default Schedule |
|----------|-----------|-----------------|
| All Jobs | JSearch (RapidAPI) | Daily 1:00 AM UTC |
| Startup Jobs | The Muse | Daily 2:00 AM UTC |
| University Jobs | USAJobs.gov | Daily 3:00 AM UTC |
| Non-Profit Jobs | The Muse | Daily 4:00 AM UTC |
| Contract Jobs | JSearch (RapidAPI) | Daily midnight UTC |
| H1B Jobs | JSearch (RapidAPI) | Daily 5:00 AM UTC |
| Prime Vendor Jobs | JSearch (RapidAPI) | Daily 6:00 AM UTC |
