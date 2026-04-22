-- =============================================================================
--  V0002 — seed reference data
-- -----------------------------------------------------------------------------
--  Establishes the reference data surface that the platform needs in every
--  environment from day one:
--    * vp.Role              — the six role codes used by identity/authz.
--                             The table is defined in V0001; this script
--                             MERGEs the canonical rows.
--    * vp.ReferenceData     — generic key-value lookup table. Created here
--                             (not in V0001) because it is tightly coupled
--                             to the seed data below — the table has no
--                             purpose without rows, and the rows have no
--                             home without the table. See rule 9 in
--                             `db/migrations/README.md`: "New tables require
--                             … an explicit CREATE TRIGGER … in the
--                             migration that adds the table."
--  Seeded ReferenceData content types:
--    * `holiday`         — Danish 2026 public-holiday calendar, used by the
--                          scheduling engine to suppress visit reminders.
--    * `deposit-tariff`  — the DRS tariff codes used in KPI computation
--                          (`vp.KpiSnapshot`) to segment returned volumes by
--                          deposit class.
--
--  Why a dedicated ReferenceData table (not vp.ContentMetadata)?
--  -----------------------------------------------------------
--  `vp.ContentMetadata` (V0001) is a CMS articles table — Slug, Title,
--  Summary, Category, BlobPath, PublishedAt, Status — with its own indexing
--  and lifecycle aimed at published content. Lookup reference data has a
--  different shape (key/type/payload), different access pattern (point
--  lookups by key, never paginated), and a different lifecycle (edits are
--  rare, deletes are almost never). Squeezing both shapes into one table
--  would compromise both, so they get their own.
--
--  Why MERGE + deterministic GUIDs?
--  --------------------------------
--  We seed with explicit UNIQUEIDENTIFIER values rather than letting
--  NEWSEQUENTIALID() pick them, because these rows are referenced by:
--    * application code (role lookups by code, holiday lookups by key)
--    * integration tests
--    * CI/CD smoke tests that assert "role X exists"
--  Letting the defaults kick in would give us a different GUID per
--  environment, which makes cross-env diagnosis painful and forces every
--  test fixture to do a lookup-by-code. Hard-coded GUIDs remove that noise.
--
--  Idempotency: every MERGE uses WHEN NOT MATCHED BY TARGET for inserts
--  and WHEN MATCHED for updates of non-key descriptive columns. Re-running
--  the script is safe and will sync any edits to descriptions/labels.
-- =============================================================================

SET XACT_ABORT ON;
SET NOCOUNT ON;
GO

-- -----------------------------------------------------------------------------
--  vp.ReferenceData — generic key-value lookup table
-- -----------------------------------------------------------------------------
--  Columns follow the standard audit convention from README.md §7.
--  RowVersion is intentionally omitted — matches vp.Role in V0001, which is
--  the other pure-lookup table, and reference rows are never updated
--  concurrently by end-users (they are admin-only).
--
--  Indexes:
--    * Clustered on ClusterKey (insert order) to avoid GUID page splits.
--    * Unique on ContentKey filtered to DeletedAt IS NULL so re-creating a
--      row after a soft delete with the same natural key is allowed
--      (README.md §8).
--    * Non-unique on ContentType for `WHERE ContentType = 'holiday'`
--      style scans from the scheduling engine.
IF NOT EXISTS (SELECT 1 FROM sys.tables
               WHERE name = 'ReferenceData' AND schema_id = SCHEMA_ID('vp'))
BEGIN
    CREATE TABLE vp.ReferenceData (
        Id              UNIQUEIDENTIFIER    NOT NULL  DEFAULT NEWSEQUENTIALID()
                            CONSTRAINT PK_ReferenceData PRIMARY KEY NONCLUSTERED,
        ClusterKey      BIGINT IDENTITY(1,1) NOT NULL,
        ContentKey      NVARCHAR(120)       NOT NULL,
        ContentType     NVARCHAR(60)        NOT NULL,
        JsonPayload     NVARCHAR(MAX)       NOT NULL,
        CreatedAt       DATETIMEOFFSET(3)   NOT NULL  DEFAULT SYSUTCDATETIME(),
        UpdatedAt       DATETIMEOFFSET(3)   NOT NULL  DEFAULT SYSUTCDATETIME(),
        DeletedAt       DATETIMEOFFSET(3)   NULL
    );
    CREATE CLUSTERED INDEX IX_ReferenceData_ClusterKey ON vp.ReferenceData (ClusterKey);
    CREATE UNIQUE INDEX UX_ReferenceData_ContentKey
        ON vp.ReferenceData (ContentKey)
        WHERE DeletedAt IS NULL;
    CREATE INDEX IX_ReferenceData_ContentType
        ON vp.ReferenceData (ContentType)
        WHERE DeletedAt IS NULL;
END
GO

-- -----------------------------------------------------------------------------
--  UpdatedAt trigger for vp.ReferenceData
-- -----------------------------------------------------------------------------
--  Matches the shape produced by the cursor in V0001 so the behaviour is
--  uniform across every vp.* table. CREATE TRIGGER must be the only
--  statement in its batch, hence the GO split.
IF OBJECT_ID('vp.trg_ReferenceData_UpdatedAt', 'TR') IS NOT NULL
    DROP TRIGGER vp.trg_ReferenceData_UpdatedAt;
GO

CREATE TRIGGER vp.trg_ReferenceData_UpdatedAt
    ON vp.ReferenceData
    AFTER UPDATE
AS
BEGIN
    SET NOCOUNT ON;
    UPDATE t
        SET UpdatedAt = SYSUTCDATETIME()
      FROM vp.ReferenceData AS t
      INNER JOIN inserted AS i ON t.Id = i.Id;
END
GO

-- -----------------------------------------------------------------------------
--  Roles
-- -----------------------------------------------------------------------------
--  Code values are the canonical identifier used in JWT role claims and in
--  app-level authorization checks. Do NOT rename codes without a coordinated
--  rollout across identity/auth service + mobile + web + Container Apps env
--  vars — they are a cross-cutting contract.

MERGE INTO vp.Role AS tgt
USING (VALUES
    ('11111111-1111-4000-8000-000000000001', 'store-admin',        'Store administrator',        'Primary store contact — approves reschedules, manages staff, receives all notifications'),
    ('11111111-1111-4000-8000-000000000002', 'store-staff',        'Store staff',                'Day-to-day RVM operators — can report issues and view KPIs'),
    ('11111111-1111-4000-8000-000000000003', 'drs-platform',       'DRS platform admin',         'Internal platform engineering — full access including schema migrations'),
    ('11111111-1111-4000-8000-000000000004', 'drs-customer-care',  'DRS customer care',          'Handles store enquiries and reschedule approvals'),
    ('11111111-1111-4000-8000-000000000005', 'drs-driver',         'DRS collection driver',      'Field operator executing collection visits'),
    ('11111111-1111-4000-8000-000000000006', 'drs-auditor',        'DRS compliance auditor',     'Read-only cross-store access for compliance reporting')
) AS src (Id, Code, DisplayName, Description)
ON tgt.Code = src.Code
WHEN NOT MATCHED BY TARGET THEN
    INSERT (Id, Code, DisplayName, Description)
    VALUES (src.Id, src.Code, src.DisplayName, src.Description)
WHEN MATCHED AND (
        tgt.DisplayName <> src.DisplayName
     OR ISNULL(tgt.Description, '') <> ISNULL(src.Description, '')
) THEN
    UPDATE SET
        DisplayName = src.DisplayName,
        Description = src.Description
        -- UpdatedAt is bumped by the AFTER UPDATE trigger from V0001
;
GO

-- -----------------------------------------------------------------------------
--  Danish public-holiday calendar for 2026
-- -----------------------------------------------------------------------------
--  Stored in vp.ReferenceData as a tag lookup referenced by the scheduling
--  engine and by the notification suppression rules. Future years are seeded
--  by a separate annual migration (V00NN__seed_holidays_2027.sql etc.) so
--  the schema does not need to change when the calendar rolls over.
--
--  Content key pattern: holiday:dk:YYYY-MM-DD
--  JsonPayload carries display name (Danish + English) and whether RVM
--  pickups are suspended (some holidays are collection-on, e.g. 5. juni
--  Grundlovsdag is a half day in most municipalities).

MERGE INTO vp.ReferenceData AS tgt
USING (VALUES
    ('21111111-2026-4000-8000-000000000101', 'holiday:dk:2026-01-01', 'holiday', N'{"nameDa":"Nytårsdag","nameEn":"New Year''s Day","pickupsSuspended":true}'),
    ('21111111-2026-4000-8000-000000000102', 'holiday:dk:2026-04-02', 'holiday', N'{"nameDa":"Skærtorsdag","nameEn":"Maundy Thursday","pickupsSuspended":true}'),
    ('21111111-2026-4000-8000-000000000103', 'holiday:dk:2026-04-03', 'holiday', N'{"nameDa":"Langfredag","nameEn":"Good Friday","pickupsSuspended":true}'),
    ('21111111-2026-4000-8000-000000000104', 'holiday:dk:2026-04-05', 'holiday', N'{"nameDa":"Påskedag","nameEn":"Easter Sunday","pickupsSuspended":true}'),
    ('21111111-2026-4000-8000-000000000105', 'holiday:dk:2026-04-06', 'holiday', N'{"nameDa":"2. påskedag","nameEn":"Easter Monday","pickupsSuspended":true}'),
    ('21111111-2026-4000-8000-000000000106', 'holiday:dk:2026-05-01', 'holiday', N'{"nameDa":"1. maj","nameEn":"Labour Day (half day)","pickupsSuspended":false}'),
    ('21111111-2026-4000-8000-000000000107', 'holiday:dk:2026-05-14', 'holiday', N'{"nameDa":"Kristi himmelfartsdag","nameEn":"Ascension Day","pickupsSuspended":true}'),
    ('21111111-2026-4000-8000-000000000108', 'holiday:dk:2026-05-24', 'holiday', N'{"nameDa":"Pinsedag","nameEn":"Pentecost Sunday","pickupsSuspended":true}'),
    ('21111111-2026-4000-8000-000000000109', 'holiday:dk:2026-05-25', 'holiday', N'{"nameDa":"2. pinsedag","nameEn":"Whit Monday","pickupsSuspended":true}'),
    ('21111111-2026-4000-8000-000000000110', 'holiday:dk:2026-06-05', 'holiday', N'{"nameDa":"Grundlovsdag","nameEn":"Constitution Day (half day)","pickupsSuspended":false}'),
    ('21111111-2026-4000-8000-000000000111', 'holiday:dk:2026-12-24', 'holiday', N'{"nameDa":"Juleaftensdag","nameEn":"Christmas Eve","pickupsSuspended":true}'),
    ('21111111-2026-4000-8000-000000000112', 'holiday:dk:2026-12-25', 'holiday', N'{"nameDa":"Juledag","nameEn":"Christmas Day","pickupsSuspended":true}'),
    ('21111111-2026-4000-8000-000000000113', 'holiday:dk:2026-12-26', 'holiday', N'{"nameDa":"2. juledag","nameEn":"Boxing Day","pickupsSuspended":true}'),
    ('21111111-2026-4000-8000-000000000114', 'holiday:dk:2026-12-31', 'holiday', N'{"nameDa":"Nytårsaftensdag","nameEn":"New Year''s Eve","pickupsSuspended":true}')
) AS src (Id, ContentKey, ContentType, JsonPayload)
ON tgt.ContentKey = src.ContentKey
WHEN NOT MATCHED BY TARGET THEN
    INSERT (Id, ContentKey, ContentType, JsonPayload)
    VALUES (src.Id, src.ContentKey, src.ContentType, src.JsonPayload)
WHEN MATCHED AND (
        tgt.ContentType <> src.ContentType
     OR CAST(tgt.JsonPayload AS NVARCHAR(MAX)) <> CAST(src.JsonPayload AS NVARCHAR(MAX))
) THEN
    UPDATE SET
        ContentType = src.ContentType,
        JsonPayload = src.JsonPayload
;
GO

-- -----------------------------------------------------------------------------
--  Deposit-type lookup (DRS tariff codes)
-- -----------------------------------------------------------------------------
--  Stored under ContentType = 'deposit-tariff'. These are the active DRS
--  tariff codes used in KPI computation (vp.KpiSnapshot) to segment returned
--  volumes by deposit class. Codes are the same in every environment —
--  they come from the DRS tariff schedule, not per-store config.
--
--  Amounts are in DKK øre (1/100 DKK) to avoid decimal serialisation
--  surprises. Kept as a reference table rather than enum to allow future
--  tariff changes without a deploy.

MERGE INTO vp.ReferenceData AS tgt
USING (VALUES
    ('31111111-1111-4000-8000-000000000001', 'deposit-tariff:A', 'deposit-tariff', N'{"code":"A","description":"Aluminium dåser < 1L","amountOre":100}'),
    ('31111111-1111-4000-8000-000000000002', 'deposit-tariff:B', 'deposit-tariff', N'{"code":"B","description":"Glas- og plastflasker < 1L","amountOre":150}'),
    ('31111111-1111-4000-8000-000000000003', 'deposit-tariff:C', 'deposit-tariff', N'{"code":"C","description":"Glas- og plastflasker >= 1L","amountOre":300}')
) AS src (Id, ContentKey, ContentType, JsonPayload)
ON tgt.ContentKey = src.ContentKey
WHEN NOT MATCHED BY TARGET THEN
    INSERT (Id, ContentKey, ContentType, JsonPayload)
    VALUES (src.Id, src.ContentKey, src.ContentType, src.JsonPayload)
WHEN MATCHED AND (
        tgt.ContentType <> src.ContentType
     OR CAST(tgt.JsonPayload AS NVARCHAR(MAX)) <> CAST(src.JsonPayload AS NVARCHAR(MAX))
) THEN
    UPDATE SET
        ContentType = src.ContentType,
        JsonPayload = src.JsonPayload
;
GO
