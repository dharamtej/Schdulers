// CareerPandaBL/Background/Scheduling/ScheduledJobRunner.cs
// This is the class Hangfire calls on each configured cron trigger.
// One method per category — Hangfire identifies jobs by method name.
//
// Flow per trigger:
//   For each SearchTerm in the category config:
//     → Calls JobFetchBL.TriggerFetchAsync → queues into existing BackgroundJobQueue
//     → Each queued item creates its own api.job_fetch_runs row
//   All queued items run in parallel via the existing BackgroundJobWorker.

using CareerPanda.BL.Background.Handlers;
using CareerPanda.BL.Logic;
using CareerPanda.Framework.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace CareerPanda.BL.Background.Scheduling;

public class ScheduledJobRunner
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly JobScheduleSettings _settings;
    private readonly ILogger<ScheduledJobRunner> _logger;

    public ScheduledJobRunner(
        IServiceScopeFactory scopeFactory,
        IOptions<JobScheduleSettings> settings,
        ILogger<ScheduledJobRunner> logger)
    {
        _scopeFactory = scopeFactory;
        _settings     = settings.Value;
        _logger       = logger;
    }

    // ── One method per category — Hangfire calls these by method reference ───

    public Task RunAllJobsAsync()         => RunCategoryAsync("alljobs",         _settings.AllJobs);
    public Task RunStartupJobsAsync()     => RunCategoryAsync("startupjobs",     _settings.StartupJobs);
    public Task RunUniversityJobsAsync()  => RunCategoryAsync("universityjobs",  _settings.UniversityJobs);
    public Task RunNonProfitJobsAsync()   => RunCategoryAsync("nonprofitjobs",   _settings.NonProfitJobs);
    public Task RunContractJobsAsync()    => RunCategoryAsync("contractjobs",    _settings.ContractJobs);
    public Task RunH1BJobsAsync()         => RunCategoryAsync("h1bjobs",         _settings.H1BJobs);
    public Task RunPrimeVendorJobsAsync() => RunCategoryAsync("primevendorjobs", _settings.PrimeVendorJobs);

    // ── Core execution ────────────────────────────────────────────────────────

    private async Task RunCategoryAsync(string category, CategorySchedule schedule)
    {
        if (!schedule.Enabled)
        {
            _logger.LogInformation("[Scheduler] {Category} is DISABLED — skipping.", category);
            return;
        }

        _logger.LogInformation(
            "[Scheduler] Triggering {Category} — {Terms} terms × {Pages} pages × ~10 jobs ≈ {Total} jobs",
            category, schedule.SearchTerms.Length, schedule.MaxPages,
            schedule.SearchTerms.Length * schedule.MaxPages * 10);

        using var scope   = _scopeFactory.CreateScope();
        var fetchBl = scope.ServiceProvider.GetRequiredService<JobFetchBL>();

        int queued = 0, failed = 0;

        for (int i = 0; i < schedule.SearchTerms.Length; i++)
        {
            var term = schedule.SearchTerms[i];

            // Small stagger to avoid thundering-herd on the API at trigger time
            if (i > 0) await Task.Delay(500);

            var input = new JobFetchInput
            {
                HoursBack     = schedule.HoursBack,
                MaxPages      = schedule.MaxPages,
                ParallelPages = schedule.ParallelPages,
                SearchQuery   = term,
                Location      = schedule.Location
            };

            var resp = await fetchBl.TriggerFetchAsync(category, input, "scheduler");

            if (resp.Status == Framework.Util.Status.Success)
            {
                queued++;
                _logger.LogInformation("[Scheduler] Queued [{Category}] '{Term}' → runId={Id}",
                    category, term, resp.Message);
            }
            else
            {
                failed++;
                _logger.LogWarning("[Scheduler] FAILED to queue [{Category}] '{Term}': {Err}",
                    category, term, resp.Message);
            }
        }

        _logger.LogInformation("[Scheduler] {Category} complete — {Q} queued, {F} failed.",
            category, queued, failed);
    }
}
