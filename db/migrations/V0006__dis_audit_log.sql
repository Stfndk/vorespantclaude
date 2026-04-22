-- =============================================================================
--  V0006 — DisAuditLog table (COMP-007 / TASK-001)
-- -----------------------------------------------------------------------------
--  Black-box trail for every inbound DIS-adapter call. One row per request.
--  Populated by Vorespant.Dis.Api.Middleware.DisAuditMiddleware →
--  Vorespant.Dis.Infrastructure.Audit.SqlDisAuditLog (Dapper).
--
--  Design notes:
--    * No request body is ever stored — only the first 16 bytes of its SHA-256
--      hash. Keeps the table GDPR-clean while still letting analysts pair an
--      adapter row with an upstream DIS access log.
--    * Writes are best-effort; the writer swallows exceptions so audit-table
--      outages never surface as 5xx to adapter callers.
--    * We index on CorrelationId because every GAP-005 drift investigation
--      starts with a single correlation id and fans out across DIS calls.
-- =============================================================================

IF NOT EXISTS (SELECT 1 FROM sys.schemas WHERE name = 'vp')
    EXEC('CREATE SCHEMA vp');
GO

IF NOT EXISTS (SELECT 1 FROM sys.tables WHERE name = 'DisAuditLog' AND schema_id = SCHEMA_ID('vp'))
BEGIN
    CREATE TABLE vp.DisAuditLog
    (
        Id              BIGINT            IDENTITY(1,1) NOT NULL,
        CorrelationId   NVARCHAR(64)      NOT NULL,
        Upstream        NVARCHAR(32)      NOT NULL,          -- navision | tomra | zylinc | crm | *-stub | unknown
        Operation       NVARCHAR(200)     NOT NULL,          -- e.g. "GET /navision/chains/{id}"
        StatusCode      INT               NOT NULL,
        DurationMs      BIGINT            NOT NULL,
        PayloadHash     CHAR(32)          NULL,              -- SHA-256 first 16 bytes, lowercase hex; NULL for GET
        ErrorType       NVARCHAR(200)     NULL,              -- short type name of the thrown exception, or NULL
        OccurredAt      DATETIMEOFFSET(3) NOT NULL,
        CONSTRAINT PK_DisAuditLog PRIMARY KEY CLUSTERED (Id ASC)
    );

    -- Correlation-first lookup — 99 % of audit queries start with a known id.
    CREATE NONCLUSTERED INDEX IX_DisAuditLog_CorrelationId_OccurredAt
        ON vp.DisAuditLog (CorrelationId ASC, OccurredAt ASC)
        INCLUDE (Upstream, Operation, StatusCode, DurationMs, ErrorType);

    -- Operator dashboards — error rate and slowest calls per upstream per hour.
    CREATE NONCLUSTERED INDEX IX_DisAuditLog_Upstream_OccurredAt
        ON vp.DisAuditLog (Upstream ASC, OccurredAt DESC)
        INCLUDE (StatusCode, DurationMs, ErrorType);

    -- Housekeeping — the retention job (COMP-008) sweeps rows older than 90 d
    -- using OccurredAt, so keep that column at the head of a dedicated index.
    CREATE NONCLUSTERED INDEX IX_DisAuditLog_OccurredAt
        ON vp.DisAuditLog (OccurredAt ASC);
END
GO
