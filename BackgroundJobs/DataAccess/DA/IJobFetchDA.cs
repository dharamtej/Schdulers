// DataAccess/DA/IJobFetchDA.cs
using CareerPanda.DataAccess.Entities.Api;
using CareerPanda.Framework;

namespace CareerPanda.DataAccess.DA;

public interface IJobFetchDA
{
    // ── Fetch Run ───────────────────────────────────────────────────────────
    Task<FrameworkResponse> CreateFetchRunAsync(ApiJobFetchRun run);

    Task<FrameworkResponse> UpdateFetchRunStatsAsync(
        string runId,
        int totalFetched,
        int totalInserted,
        int totalUpdated,
        int totalSkipped,
        int totalErrors,
        int pagesFetched);

    Task<FrameworkResponse> CompleteFetchRunAsync(
        string runId,
        string status,
        string? errorMessage = null);

    Task<FrameworkResponse> GetFetchRunAsync(string runId);

    Task<FrameworkResponse> GetFetchRunsAsync(
        int pageNumber,
        int pageSize,
        string? jobCategory = null,
        string? status = null);

    // ── Company Resolution (public — used by batch resolvers) ───────────────
    /// <summary>
    /// Finds or creates a company in api.companies.
    /// Priority: api_company_id match → company_name match → INSERT new.
    /// Returns the resolved api.companies.id (set as OurCompanyId on raw_jobs).
    /// </summary>
    Task<int> ResolveOrCreateCompanyAsync(
        string companyName,
        string? apiCompanyId,
        string? logoUrl,
        string? website,
        string? companyType);

    // ── H1B Sponsor lookup ──────────────────────────────────────────────────
    /// <summary>
    /// Checks api.h1b_sponsors to see if a company is a known H1B sponsor.
    /// Uses UPPER(TRIM(companyName)) = employer_name_key for matching.
    /// </summary>
    Task<bool> IsKnownH1BSponsorAsync(string companyName);

    // ── Raw Jobs (upsert) ───────────────────────────────────────────────────
    Task<(bool isNew, int rawJobId)> UpsertRawJobAsync(ApiRawJob job);

    /// <summary>
    /// High-volume bulk upsert:
    ///   1. Batch-resolves all unique companies in the list (avoids N+1)
    ///   2. Checks H1B sponsor table to auto-flag is_h1b_sponsored
    ///   3. Upserts in chunks of 200 using PostgreSQL ON CONFLICT
    /// </summary>
    Task<(int inserted, int updated, int errors)> BulkUpsertRawJobsAsync(
        IEnumerable<ApiRawJob> jobs,
        CancellationToken cancellationToken);
}
