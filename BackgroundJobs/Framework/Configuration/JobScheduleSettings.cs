// Framework/Configuration/JobScheduleSettings.cs
// Per-category schedule configuration — read from "JobScheduleSettings" in appsettings.json.
// Controls WHEN each category runs, HOW MANY pages, WHICH search terms, and concurrency.

namespace CareerPanda.Framework.Configuration;

/// <summary>Root config — maps to "JobScheduleSettings" in appsettings.json.</summary>
public class JobScheduleSettings
{
    public CategorySchedule AllJobs         { get; set; } = new();
    public CategorySchedule StartupJobs     { get; set; } = new();
    public CategorySchedule UniversityJobs  { get; set; } = new();
    public CategorySchedule NonProfitJobs   { get; set; } = new();
    public CategorySchedule ContractJobs    { get; set; } = new();
    public CategorySchedule H1BJobs         { get; set; } = new();
    public CategorySchedule PrimeVendorJobs { get; set; } = new();
}

/// <summary>Schedule config for one job category.</summary>
public class CategorySchedule
{
    /// <summary>
    /// Cron expression (UTC). Examples:
    ///   "0 1 * * *"     = 1:00 AM UTC daily
    ///   "0 */6 * * *"   = every 6 hours
    ///   "0 0,12 * * *"  = midnight and noon
    /// Build expressions at: https://crontab.guru
    /// </summary>
    public string CronExpression { get; set; } = "0 2 * * *";

    /// <summary>Set false to disable without removing config — removes the Hangfire recurring job.</summary>
    public bool Enabled { get; set; } = true;

    /// <summary>Hours of job history to pull. Use 25 so daily runs overlap slightly.</summary>
    public int HoursBack { get; set; } = 25;

    /// <summary>
    /// Max API pages per search term per run.
    /// Total jobs = SearchTerms.Length × MaxPages × ~10 jobs/page.
    /// Example: 10 terms × 50 pages × 10 jobs = 5,000 jobs/run.
    /// </summary>
    public int MaxPages { get; set; } = 50;

    /// <summary>Pages fetched simultaneously. Higher = faster, but watch API rate limits. Max: 5.</summary>
    public int ParallelPages { get; set; } = 3;

    /// <summary>
    /// Search terms to cycle through. One background job is queued per term.
    /// More terms = more total jobs per daily run.
    /// </summary>
    public string[] SearchTerms { get; set; } =
    [
        "software engineer",
        "developer",
        "data analyst",
        "product manager",
        "devops engineer"
    ];

    /// <summary>Location filter passed to the API.</summary>
    public string Location { get; set; } = "United States";
}
