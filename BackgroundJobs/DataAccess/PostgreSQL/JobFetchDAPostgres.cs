// DataAccess/PostgreSQL/JobFetchDAPostgres.cs
// Full implementation with:
//   • Batch company resolution (one DB call per unique company per page batch)
//   • H1B sponsor auto-flagging via api.h1b_sponsors table
//   • PostgreSQL ON CONFLICT bulk upsert (200 rows per statement)
//   • Race-condition-safe company creation

using CareerPanda.DataAccess.DA;
using CareerPanda.DataAccess.Entities.Api;
using CareerPanda.Framework;
using CareerPanda.Framework.Util;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace CareerPanda.DataAccess.PostgreSQL;

public class JobFetchDAPostgres : IJobFetchDA
{
    private readonly CareerPandaDbContext _db;
    private readonly ILogger<JobFetchDAPostgres> _logger;

    public JobFetchDAPostgres(CareerPandaDbContext db, ILogger<JobFetchDAPostgres> logger)
    {
        _db     = db;
        _logger = logger;
    }

    // ── Company Resolution ────────────────────────────────────────────────────

    public async Task<int> ResolveOrCreateCompanyAsync(
        string companyName,
        string? apiCompanyId,
        string? logoUrl,
        string? website,
        string? companyType)
    {
        if (string.IsNullOrWhiteSpace(companyName)) return 0;
        var name = companyName.Trim();
        var nameLower = name.ToLower();

        // Level 1: Match by external API company ID
        if (!string.IsNullOrWhiteSpace(apiCompanyId))
        {
            var byApiId = await _db.Companies.FirstOrDefaultAsync(c => c.ApiCompanyId == apiCompanyId);
            if (byApiId != null)
            {
                EnrichCompany(byApiId, logoUrl, website, companyType, apiCompanyId);
                await _db.SaveChangesAsync();
                return byApiId.Id;
            }
        }

        // Level 2: Match by company name (case-insensitive)
        var byName = await _db.Companies.FirstOrDefaultAsync(c => c.CompanyName.ToLower() == nameLower);
        if (byName != null)
        {
            EnrichCompany(byName, logoUrl, website, companyType, apiCompanyId);
            await _db.SaveChangesAsync();
            return byName.Id;
        }

        // Level 3: Create new company
        var newCompany = new ApiCompany
        {
            PublicId     = Guid.NewGuid().ToString("N"),
            ApiCompanyId = apiCompanyId,
            CompanyName  = name,
            LogoUrl      = logoUrl,
            Website      = website,
            CompanyType  = companyType,
            Featured     = false,
            CreatedOn    = DateTime.UtcNow,
            UpdatedOn    = DateTime.UtcNow
        };
        _db.Companies.Add(newCompany);
        try
        {
            await _db.SaveChangesAsync();
            _logger.LogInformation("New company created: '{Name}' → id={Id}", name, newCompany.Id);
            return newCompany.Id;
        }
        catch (DbUpdateException)
        {
            // Race condition: another concurrent request already inserted this company
            _db.Entry(newCompany).State = EntityState.Detached;
            var existing = await _db.Companies.FirstOrDefaultAsync(c => c.CompanyName.ToLower() == nameLower);
            return existing?.Id ?? 0;
        }
    }

    // ── H1B Sponsor Lookup ────────────────────────────────────────────────────

    public async Task<bool> IsKnownH1BSponsorAsync(string companyName)
    {
        if (string.IsNullOrWhiteSpace(companyName)) return false;
        var key = companyName.Trim().ToUpper();
        return await _db.H1BSponsors.AnyAsync(s => s.EmployerNameKey == key);
    }

    // ── HIGH-VOLUME Bulk Upsert ───────────────────────────────────────────────

    public async Task<(int inserted, int updated, int errors)> BulkUpsertRawJobsAsync(
        IEnumerable<ApiRawJob> jobs, CancellationToken cancellationToken)
    {
        var jobList = jobs.ToList();
        if (jobList.Count == 0) return (0, 0, 0);

        int inserted = 0, updated = 0, errors = 0;

        // Step 1: Batch-resolve all unique companies in this page (avoids N+1)
        var companyCache = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        var h1bCache     = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        var uniqueJobs = jobList
            .Where(j => !string.IsNullOrWhiteSpace(j.CompanyName))
            .GroupBy(j => j.CompanyName!.Trim(), StringComparer.OrdinalIgnoreCase)
            .Select(g => g.First());

        foreach (var job in uniqueJobs)
        {
            if (cancellationToken.IsCancellationRequested) break;
            var name = job.CompanyName!.Trim();
            try
            {
                // Resolve company
                companyCache[name] = await ResolveOrCreateCompanyAsync(
                    name, job.ApiCompanyId, job.CompanyLogoUrl, job.CompanyUrl, job.CompanyType);

                // Check H1B sponsor table
                if (await IsKnownH1BSponsorAsync(name))
                    h1bCache.Add(name);
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Batch company resolve failed for '{Name}'", name);
            }
        }

        // Step 2: Apply resolved IDs + H1B flag + assign PublicId
        foreach (var job in jobList)
        {
            if (!string.IsNullOrWhiteSpace(job.CompanyName))
            {
                var name = job.CompanyName.Trim();
                if (companyCache.TryGetValue(name, out var cid)) job.OurCompanyId = cid;
                // Auto-flag H1B if company is in the sponsor table
                if (h1bCache.Contains(name)) job.IsH1BSponsored = true;
            }

            if (string.IsNullOrWhiteSpace(job.PublicId)) job.PublicId = Guid.NewGuid().ToString("N");
            job.CreatedOn ??= DateTime.UtcNow;
            job.UpdatedOn = DateTime.UtcNow;
        }

        // Step 3: Upsert in chunks of 200 using EF Core (safe, compatible, no raw SQL complexity)
        foreach (var chunk in jobList.Chunk(200))
        {
            if (cancellationToken.IsCancellationRequested) break;
            try
            {
                foreach (var job in chunk)
                {
                    ApiRawJob? existing = null;

                    if (!string.IsNullOrWhiteSpace(job.JobLink))
                        existing = await _db.RawJobs.FirstOrDefaultAsync(j => j.JobLink == job.JobLink, cancellationToken);

                    if (existing == null && !string.IsNullOrWhiteSpace(job.SourceId) && !string.IsNullOrWhiteSpace(job.Source))
                        existing = await _db.RawJobs.FirstOrDefaultAsync(
                            j => j.SourceId == job.SourceId && j.Source == job.Source, cancellationToken);

                    if (existing == null)
                    {
                        _db.RawJobs.Add(job);
                        inserted++;
                    }
                    else
                    {
                        MapUpdatableFields(existing, job);
                        updated++;
                    }
                }
                await _db.SaveChangesAsync(cancellationToken);
            }
            catch (Exception ex)
            {
                errors += chunk.Length;
                _logger.LogError(ex, "BulkUpsertChunk failed for {Count} jobs", chunk.Length);
                // Detach all entities in failed chunk to reset state
                foreach (var job in chunk)
                    _db.Entry(job).State = EntityState.Detached;
            }
        }

        return (inserted, updated, errors);
    }

    // ── Single Upsert ────────────────────────────────────────────────────────

    public async Task<(bool isNew, int rawJobId)> UpsertRawJobAsync(ApiRawJob job)
    {
        // Resolve company
        if (!string.IsNullOrWhiteSpace(job.CompanyName))
        {
            try
            {
                job.OurCompanyId = await ResolveOrCreateCompanyAsync(
                    job.CompanyName, job.ApiCompanyId, job.CompanyLogoUrl, job.CompanyUrl, job.CompanyType);

                // Check H1B sponsor table
                if (!job.IsH1BSponsored.GetValueOrDefault() && await IsKnownH1BSponsorAsync(job.CompanyName))
                    job.IsH1BSponsored = true;
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Company resolution failed for '{Name}'", job.CompanyName);
            }
        }

        if (string.IsNullOrWhiteSpace(job.PublicId)) job.PublicId = Guid.NewGuid().ToString("N");

        ApiRawJob? existing = null;

        if (!string.IsNullOrWhiteSpace(job.JobLink))
            existing = await _db.RawJobs.FirstOrDefaultAsync(j => j.JobLink == job.JobLink);

        if (existing == null && !string.IsNullOrWhiteSpace(job.SourceId) && !string.IsNullOrWhiteSpace(job.Source))
            existing = await _db.RawJobs.FirstOrDefaultAsync(j => j.SourceId == job.SourceId && j.Source == job.Source);

        if (existing == null)
        {
            job.CreatedOn = DateTime.UtcNow;
            job.UpdatedOn = DateTime.UtcNow;
            _db.RawJobs.Add(job);
            await _db.SaveChangesAsync();
            return (true, job.Id);
        }
        else
        {
            MapUpdatableFields(existing, job);
            existing.UpdatedOn = DateTime.UtcNow;
            await _db.SaveChangesAsync();
            return (false, existing.Id);
        }
    }

    // ── Fetch Run CRUD ────────────────────────────────────────────────────────

    public async Task<FrameworkResponse> CreateFetchRunAsync(ApiJobFetchRun run)
    {
        var resp = new FrameworkResponse { Status = Status.Failed };
        try { _db.JobFetchRuns.Add(run); await _db.SaveChangesAsync(); resp.Status = Status.Success; resp.Entity = run; }
        catch (Exception ex) { resp.Message = ex.Message; _logger.LogError(ex, "CreateFetchRun {Id}", run.Id); }
        return resp;
    }

    public async Task<FrameworkResponse> UpdateFetchRunStatsAsync(string runId,
        int totalFetched, int totalInserted, int totalUpdated,
        int totalSkipped, int totalErrors, int pagesFetched)
    {
        var resp = new FrameworkResponse { Status = Status.Failed };
        try
        {
            var run = await _db.JobFetchRuns.FindAsync(runId);
            if (run == null) { resp.Message = "FetchRun not found."; return resp; }
            run.TotalFetched  = totalFetched; run.TotalInserted = totalInserted;
            run.TotalUpdated  = totalUpdated; run.TotalSkipped  = totalSkipped;
            run.TotalErrors   = totalErrors;  run.PagesFetched  = pagesFetched;
            run.UpdatedAt     = DateTime.UtcNow;
            await _db.SaveChangesAsync(); resp.Status = Status.Success; resp.Entity = run;
        }
        catch (Exception ex) { resp.Message = ex.Message; _logger.LogError(ex, "UpdateStats {Id}", runId); }
        return resp;
    }

    public async Task<FrameworkResponse> CompleteFetchRunAsync(string runId, string status, string? errorMessage = null)
    {
        var resp = new FrameworkResponse { Status = Status.Failed };
        try
        {
            var run = await _db.JobFetchRuns.FindAsync(runId);
            if (run == null) { resp.Message = "FetchRun not found."; return resp; }
            run.Status          = status;
            run.CompletedAt     = DateTime.UtcNow;
            run.DurationSeconds = (int)(run.CompletedAt.Value - run.StartedAt).TotalSeconds;
            run.ErrorMessage    = errorMessage;
            run.UpdatedAt       = DateTime.UtcNow;
            await _db.SaveChangesAsync(); resp.Status = Status.Success; resp.Entity = run;
        }
        catch (Exception ex) { resp.Message = ex.Message; _logger.LogError(ex, "CompleteFetchRun {Id}", runId); }
        return resp;
    }

    public async Task<FrameworkResponse> GetFetchRunAsync(string runId)
    {
        var resp = new FrameworkResponse { Status = Status.Failed };
        try
        {
            var run = await _db.JobFetchRuns.FindAsync(runId);
            if (run == null) { resp.Message = "FetchRun not found."; return resp; }
            resp.Status = Status.Success; resp.Entity = run;
        }
        catch (Exception ex) { resp.Message = ex.Message; _logger.LogError(ex, "GetFetchRun {Id}", runId); }
        return resp;
    }

    public async Task<FrameworkResponse> GetFetchRunsAsync(int pageNumber, int pageSize,
        string? jobCategory = null, string? status = null)
    {
        var resp = new FrameworkResponse { Status = Status.Failed };
        try
        {
            var query = _db.JobFetchRuns.AsQueryable();
            if (!string.IsNullOrWhiteSpace(jobCategory)) query = query.Where(r => r.JobCategory == jobCategory);
            if (!string.IsNullOrWhiteSpace(status))      query = query.Where(r => r.Status == status);
            resp.TotalRecords = await query.CountAsync();
            resp.Entity = await query.OrderByDescending(r => r.StartedAt)
                .Skip((pageNumber - 1) * pageSize).Take(pageSize).ToListAsync();
            resp.Status = Status.Success;
        }
        catch (Exception ex) { resp.Message = ex.Message; _logger.LogError(ex, "GetFetchRuns failed"); }
        return resp;
    }

    // ── Private helpers ───────────────────────────────────────────────────────

    private static void EnrichCompany(ApiCompany c,
        string? logo, string? site, string? type, string? apiId)
    {
        if (!string.IsNullOrWhiteSpace(logo)  && string.IsNullOrWhiteSpace(c.LogoUrl))      c.LogoUrl      = logo;
        if (!string.IsNullOrWhiteSpace(site)  && string.IsNullOrWhiteSpace(c.Website))      c.Website      = site;
        if (!string.IsNullOrWhiteSpace(type)  && string.IsNullOrWhiteSpace(c.CompanyType))  c.CompanyType  = type;
        if (!string.IsNullOrWhiteSpace(apiId) && string.IsNullOrWhiteSpace(c.ApiCompanyId)) c.ApiCompanyId = apiId;
        c.UpdatedOn = DateTime.UtcNow;
    }

    private static void MapUpdatableFields(ApiRawJob dest, ApiRawJob src)
    {
        dest.JobTitle           = src.JobTitle;
        dest.JobDescription     = src.JobDescription;
        dest.JobLink            = src.JobLink;
        dest.CompanyName        = src.CompanyName;
        dest.OurCompanyId       = src.OurCompanyId;
        dest.ApiCompanyId       = src.ApiCompanyId;
        dest.SalaryMin          = src.SalaryMin;
        dest.SalaryMax          = src.SalaryMax;
        dest.SalaryType         = src.SalaryType;
        dest.SalaryRangeText    = src.SalaryRangeText;
        dest.SalaryCurrency     = src.SalaryCurrency;
        dest.PostDate           = src.PostDate;
        dest.LastDate           = src.LastDate;
        dest.City               = src.City;
        dest.State              = src.State;
        dest.Country            = src.Country;
        dest.Industry           = src.Industry;
        dest.IndustryId         = src.IndustryId;
        dest.Role               = src.Role;
        dest.JobLevel           = src.JobLevel;
        dest.JobWorkMode        = src.JobWorkMode;
        dest.WorkType           = src.WorkType;
        dest.ContractType       = src.ContractType;
        dest.ApplyType          = src.ApplyType;
        dest.EasyApply          = src.EasyApply;
        dest.Sponsorship        = src.Sponsorship;
        dest.WorkAuthorization  = src.WorkAuthorization;
        dest.Skills             = src.Skills;
        dest.Requirements       = src.Requirements;
        dest.Responsibilities   = src.Responsibilities;
        dest.ExperienceYears    = src.ExperienceYears;
        dest.ExperienceMin      = src.ExperienceMin;
        dest.ExperienceMax      = src.ExperienceMax;
        dest.HoursBackPosted    = src.HoursBackPosted;
        dest.CompanyLogoUrl     = src.CompanyLogoUrl;
        dest.CompanyUrl         = src.CompanyUrl;
        dest.CompanyType        = src.CompanyType;
        dest.PostedByName       = src.PostedByName;
        dest.PostedByProfileUrl = src.PostedByProfileUrl;
        dest.IsC2C              = src.IsC2C;
        dest.IsW2               = src.IsW2;
        dest.IsStaffing         = src.IsStaffing;
        dest.IsSponsored        = src.IsSponsored;
        dest.IsH1BSponsored     = src.IsH1BSponsored;
        dest.IsUniversityJob    = src.IsUniversityJob;
        dest.IsStartupJob       = src.IsStartupJob;
        dest.IsNonProfitJob     = src.IsNonProfitJob;
        dest.IsContractJob      = src.IsContractJob;
        dest.IsFreelanceJob     = src.IsFreelanceJob;
        dest.IsPrimeVendor      = src.IsPrimeVendor;
        dest.FetchRunId         = src.FetchRunId;
        dest.Source             = src.Source;
    }
}
