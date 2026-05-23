// CareerPandaBL/Background/Handlers/JobFetchBaseHandler.cs
// Abstract base for all 7 fetch handlers.
//
// HIGH-VOLUME PARALLEL FETCH FLOW:
//   1. Parse InputPayload → JobFetchInput
//   2. Create api.job_fetch_runs row (statistics tracker)
//   3. Parallel page fetching using SemaphoreSlim(ParallelPages):
//        – Dispatches up to ParallelPages concurrent FetchPageAsync calls
//        – Collects results in batches, then BulkUpserts
//   4. BulkUpsertRawJobsAsync → batch company resolve + H1B flag + chunk upsert
//   5. Live stats update after every batch
//   6. Mark run Completed / Failed / Cancelled on exit

using System.Collections.Concurrent;
using System.Text.Json;
using CareerPanda.DataAccess.DA;
using CareerPanda.DataAccess.Entities.Api;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace CareerPanda.BL.Background.Handlers;

public abstract class JobFetchBaseHandler : IJobHandler
{
    public abstract string JobType { get; }
    protected abstract string JobCategory { get; }
    protected abstract string ApiSource { get; }

    /// <summary>Delay between parallel batches (ms). Override per handler to respect rate limits.</summary>
    protected virtual int BatchDelayMs => 300;

    private readonly IServiceScopeFactory _scopeFactory;
    protected readonly ILogger Logger;

    protected JobFetchBaseHandler(IServiceScopeFactory scopeFactory, ILogger logger)
    {
        _scopeFactory = scopeFactory;
        Logger        = logger;
    }

    // ── IJobHandler entry point ──────────────────────────────────────────────

    public async Task ExecuteAsync(
        JobWorkRequest request,
        IJobProgressReporter progress,
        CancellationToken cancellationToken)
    {
        var input = ParseInput(request.InputPayload);

        using var scope = _scopeFactory.CreateScope();
        var fetchDa = scope.ServiceProvider.GetRequiredService<IJobFetchDA>();

        // Create the fetch-run statistics row
        var run = new ApiJobFetchRun
        {
            Id               = request.JobId,
            BackgroundTaskId = request.JobId,
            JobCategory      = JobCategory,
            ApiSource        = ApiSource,
            Status           = "Running",
            StartedAt        = DateTime.UtcNow,
            HoursBack        = input.HoursBack,
            MaxPages         = input.MaxPages,
            SearchQuery      = input.SearchQuery,
            LocationFilter   = input.Location,
            CreatedById      = request.UserId
        };
        await fetchDa.CreateFetchRunAsync(run);

        int totalFetched = 0, totalInserted = 0, totalUpdated = 0,
            totalSkipped = 0, totalErrors  = 0, pagesFetched  = 0;

        try
        {
            var parallelLimit = Math.Max(1, Math.Min(input.ParallelPages, 10));
            var semaphore     = new SemaphoreSlim(parallelLimit, parallelLimit);

            // Process pages in batches of (parallelLimit * 2) to keep memory bounded
            var batchSize = parallelLimit * 2;

            for (int batchStart = 1; batchStart <= input.MaxPages; batchStart += batchSize)
            {
                if (cancellationToken.IsCancellationRequested) break;

                var batchEnd  = Math.Min(batchStart + batchSize - 1, input.MaxPages);
                var pageRange = Enumerable.Range(batchStart, batchEnd - batchStart + 1);

                Logger.LogInformation("[{T}] Fetching pages {S}-{E}/{M} (parallel={P})",
                    JobType, batchStart, batchEnd, input.MaxPages, parallelLimit);

                var results   = new ConcurrentBag<ApiRawJob>();
                var pageTasks = pageRange.Select(async page =>
                {
                    await semaphore.WaitAsync(cancellationToken);
                    try
                    {
                        var jobs = await FetchPageAsync(page, input, run.Id, cancellationToken);
                        foreach (var j in jobs) results.Add(j);
                        return jobs.Count;
                    }
                    catch (OperationCanceledException) { throw; }
                    catch (Exception ex)
                    {
                        Logger.LogError(ex, "[{T}] Page {P} failed", JobType, page);
                        Interlocked.Increment(ref totalErrors);
                        return 0;
                    }
                    finally { semaphore.Release(); }
                });

                var pageCounts = await Task.WhenAll(pageTasks);
                pagesFetched += pageCounts.Count(c => c > 0);

                var batch = results.ToList();
                if (batch.Count == 0)
                {
                    Logger.LogInformation("[{T}] Batch pages {S}-{E} returned 0 results — stopping early",
                        JobType, batchStart, batchEnd);
                    break;
                }

                totalFetched += batch.Count;

                // Bulk upsert with batch company resolution + H1B flagging
                var (ins, upd, err) = await fetchDa.BulkUpsertRawJobsAsync(batch, cancellationToken);
                totalInserted += ins;
                totalUpdated  += upd;
                totalErrors   += err;
                totalSkipped  += batch.Count - ins - upd - err;

                // Update live stats
                await fetchDa.UpdateFetchRunStatsAsync(
                    run.Id, totalFetched, totalInserted, totalUpdated,
                    totalSkipped, totalErrors, pagesFetched);

                int pct = (int)((double)batchEnd / input.MaxPages * 90);
                await progress.ReportProgressAsync(pct,
                    $"Pages {batchEnd}/{input.MaxPages} — Inserted: {totalInserted} Updated: {totalUpdated}");

                // Polite delay between batches to respect API rate limits
                if (batchEnd < input.MaxPages)
                    await Task.Delay(BatchDelayMs, cancellationToken);
            }

            await fetchDa.CompleteFetchRunAsync(run.Id, "Completed");
        }
        catch (OperationCanceledException)
        {
            await fetchDa.CompleteFetchRunAsync(run.Id, "Cancelled", "Cancelled by user.");
            throw;
        }
        catch (Exception ex)
        {
            await fetchDa.CompleteFetchRunAsync(run.Id, "Failed", ex.Message);
            throw;
        }

        Logger.LogInformation(
            "[{T}] Done — Fetched={F} Inserted={I} Updated={U} Skipped={S} Errors={E}",
            JobType, totalFetched, totalInserted, totalUpdated, totalSkipped, totalErrors);
    }

    // ── Implemented per concrete handler ─────────────────────────────────────

    protected abstract Task<List<ApiRawJob>> FetchPageAsync(
        int page, JobFetchInput input, string fetchRunId, CancellationToken ct);

    // ── Shared helpers ────────────────────────────────────────────────────────

    protected static JobFetchInput ParseInput(string? payload)
    {
        if (string.IsNullOrWhiteSpace(payload)) return new JobFetchInput();
        try { return JsonSerializer.Deserialize<JobFetchInput>(payload) ?? new JobFetchInput(); }
        catch { return new JobFetchInput(); }
    }

    protected static DateTime? ParsePostDate(string? raw) =>
        !string.IsNullOrWhiteSpace(raw) && DateTime.TryParse(raw, out var dt)
            ? dt.ToUniversalTime() : null;

    protected static int? ParseHoursBack(DateTime? postDate) =>
        postDate.HasValue ? (int)(DateTime.UtcNow - postDate.Value).TotalHours : null;

    protected static bool ContainsAny(string? text, params string[] keywords) =>
        !string.IsNullOrWhiteSpace(text) &&
        keywords.Any(k => text.Contains(k, StringComparison.OrdinalIgnoreCase));
}
