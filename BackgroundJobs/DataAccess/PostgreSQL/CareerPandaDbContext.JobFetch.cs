// DataAccess/PostgreSQL/CareerPandaDbContext.JobFetch.cs
// Partial DbContext — registers job-fetch related DbSets.
using CareerPanda.DataAccess.Entities.Api;
using Microsoft.EntityFrameworkCore;

namespace CareerPanda.DataAccess.PostgreSQL;

public partial class CareerPandaDbContext
{
    /// <summary>api.job_fetch_runs — one row per background fetch trigger (statistics tracker).</summary>
    public DbSet<ApiJobFetchRun> JobFetchRuns { get; set; } = null!;

    /// <summary>api.h1b_sponsors — 33,585 verified H1B-sponsoring companies from USCIS FY2026 data.</summary>
    public DbSet<ApiH1BSponsor> H1BSponsors { get; set; } = null!;
}
