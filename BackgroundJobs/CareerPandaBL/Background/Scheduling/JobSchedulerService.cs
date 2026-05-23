// CareerPandaBL/Background/Scheduling/JobSchedulerService.cs
// IHostedService — runs on app startup and registers all 7 Hangfire recurring jobs.
// Job IDs are stable strings, so re-deploying updates the schedule without duplicates.
// Disabled categories get their Hangfire job removed automatically.

using CareerPanda.Framework.Configuration;
using Hangfire;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace CareerPanda.BL.Background.Scheduling;

public class JobSchedulerService : IHostedService
{
    private readonly JobScheduleSettings _settings;
    private readonly IRecurringJobManager _recurringJobs;
    private readonly ILogger<JobSchedulerService> _logger;

    public JobSchedulerService(
        IOptions<JobScheduleSettings> settings,
        IRecurringJobManager recurringJobs,
        ILogger<JobSchedulerService> logger)
    {
        _settings      = settings.Value;
        _recurringJobs = recurringJobs;
        _logger        = logger;
    }

    public Task StartAsync(CancellationToken cancellationToken)
    {
        _logger.LogInformation("[Scheduler] Registering recurring Hangfire jobs (UTC cron)...");

        Register("cp-fetch-alljobs",         r => r.RunAllJobsAsync(),         _settings.AllJobs);
        Register("cp-fetch-startupjobs",     r => r.RunStartupJobsAsync(),     _settings.StartupJobs);
        Register("cp-fetch-universityjobs",  r => r.RunUniversityJobsAsync(),  _settings.UniversityJobs);
        Register("cp-fetch-nonprofitjobs",   r => r.RunNonProfitJobsAsync(),   _settings.NonProfitJobs);
        Register("cp-fetch-contractjobs",    r => r.RunContractJobsAsync(),    _settings.ContractJobs);
        Register("cp-fetch-h1bjobs",         r => r.RunH1BJobsAsync(),         _settings.H1BJobs);
        Register("cp-fetch-primevendorjobs", r => r.RunPrimeVendorJobsAsync(), _settings.PrimeVendorJobs);

        _logger.LogInformation("[Scheduler] All jobs registered. Hangfire dashboard → /hangfire");
        return Task.CompletedTask;
    }

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    private void Register(
        string jobId,
        System.Linq.Expressions.Expression<Func<ScheduledJobRunner, Task>> method,
        CategorySchedule schedule)
    {
        if (schedule.Enabled)
        {
            _recurringJobs.AddOrUpdate(jobId, method, schedule.CronExpression,
                new RecurringJobOptions { TimeZone = TimeZoneInfo.Utc });

            _logger.LogInformation("  ✓ {Id}  cron={Cron}  terms={T}  pages={P}",
                jobId, schedule.CronExpression, schedule.SearchTerms.Length, schedule.MaxPages);
        }
        else
        {
            _recurringJobs.RemoveIfExists(jobId);
            _logger.LogInformation("  ✗ {Id}  DISABLED — job removed from Hangfire", jobId);
        }
    }
}
