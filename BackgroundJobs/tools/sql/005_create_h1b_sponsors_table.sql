-- ============================================================
-- CareerPanda Migration 005
-- Creates api.h1b_sponsors table for verified H1B sponsoring companies.
-- Source: USCIS H-1B Employer Data Hub + DOL OFLC LCA disclosure data.
--
-- After creating this table, run the data insert file separately:
--   → 005_create_h1b_sponsors.sql  (33,585 unique companies, ~5MB)
--
-- The data file was generated from Employer_Information.csv
-- (USCIS FY2026 H1B petition data — 36,631 rows → 33,585 after dedup).
-- ============================================================

CREATE TABLE IF NOT EXISTS api.h1b_sponsors (
    id                  SERIAL          PRIMARY KEY,
    employer_name       VARCHAR(512)    NOT NULL,
    employer_name_key   VARCHAR(512)    NOT NULL,   -- UPPERCASE normalized — used for matching against raw_jobs
    naics_code          VARCHAR(20),
    industry            VARCHAR(256),
    city                VARCHAR(256),
    state               VARCHAR(10),
    zip_code            VARCHAR(20),
    total_approvals     INTEGER         NOT NULL DEFAULT 0,
    total_denials       INTEGER         NOT NULL DEFAULT 0,
    total_petitions     INTEGER         NOT NULL DEFAULT 0,
    fiscal_year         VARCHAR(10)     DEFAULT '2026',
    created_on          TIMESTAMPTZ     NOT NULL DEFAULT NOW(),
    updated_on          TIMESTAMPTZ     NOT NULL DEFAULT NOW()
);

-- Unique index on normalized name — prevents duplicates and enables fast ON CONFLICT upserts
CREATE UNIQUE INDEX IF NOT EXISTS uix_h1b_sponsors_name_key
    ON api.h1b_sponsors (employer_name_key);

-- Index for fast cross-reference queries against raw_jobs
CREATE INDEX IF NOT EXISTS ix_h1b_sponsors_state
    ON api.h1b_sponsors (state);

CREATE INDEX IF NOT EXISTS ix_h1b_sponsors_total_approvals
    ON api.h1b_sponsors (total_approvals DESC);

-- ── STEP 2: Cross-reference existing raw_jobs after data is loaded ──────────
-- Run this AFTER loading data into api.h1b_sponsors to flag existing jobs:
--
-- UPDATE api.raw_jobs r
-- SET is_h1b_sponsored = TRUE
-- FROM api.h1b_sponsors s
-- WHERE UPPER(TRIM(r.company_name)) = s.employer_name_key
--   AND r.is_h1b_sponsored IS DISTINCT FROM TRUE;

-- ── Verify ─────────────────────────────────────────────────────────────────
SELECT COUNT(*) AS total_sponsors FROM api.h1b_sponsors;
