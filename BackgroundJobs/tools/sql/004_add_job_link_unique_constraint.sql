-- ============================================================
-- CareerPanda Migration 004
-- Adds UNIQUE partial index on api.raw_jobs.job_link
-- Required for PostgreSQL ON CONFLICT bulk upsert (high-volume inserts).
-- Composite fallback index for jobs without a URL (source + source_id).
-- ============================================================

-- Step 1: Remove duplicate job_link rows — keep the most recently updated one
DELETE FROM api.raw_jobs a
USING api.raw_jobs b
WHERE a.id < b.id
  AND a.job_link = b.job_link
  AND a.job_link IS NOT NULL;

-- Step 2: Unique partial index on job_link (NULL values excluded — they don't conflict)
CREATE UNIQUE INDEX IF NOT EXISTS uix_raw_jobs_job_link
    ON api.raw_jobs (job_link)
    WHERE job_link IS NOT NULL;

-- Step 3: Composite unique index for jobs without a URL (source + source_id fallback)
CREATE UNIQUE INDEX IF NOT EXISTS uix_raw_jobs_source_source_id
    ON api.raw_jobs (source, source_id)
    WHERE source IS NOT NULL AND source_id IS NOT NULL AND job_link IS NULL;

-- Verify
SELECT COUNT(*) AS total_jobs,
       COUNT(DISTINCT job_link) FILTER (WHERE job_link IS NOT NULL) AS unique_job_links
FROM api.raw_jobs;
