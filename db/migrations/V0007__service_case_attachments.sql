-- =============================================================================
--  V0007 — rvm schema: ServiceCase + ServiceCaseAttachment (COMP-011 / TASK-002)
-- -----------------------------------------------------------------------------
--  Creates the `rvm` schema and its two tables:
--    * rvm.ServiceCase            — the service-case aggregate root written by
--                                    the API's RVM module (Open → InProgress →
--                                    Resolved → Closed state machine, with
--                                    Escalated and Cancelled side-paths).
--    * rvm.ServiceCaseAttachment  — blob-storage artefacts bound to a single
--                                    service case.
--
--  Why a dedicated `rvm` schema and not `vp.*`?
--  --------------------------------------------
--  The RVM subsystem is owned by a distinct module (Vorespant.*.Rvm) with
--  its own lifecycle, repositories, and integration surface (Tomra DIS).
--  Keeping the tables under `rvm.*` gives us a clean boundary for future
--  permission grants (e.g. the DIS adapter's SQL user only needs SELECT on
--  `rvm.*`, never on `vp.*`) and mirrors the Clean Architecture layering
--  on the code side. This schema is disjoint from V0001's `vp.RvmServiceCase`
--  — that table was an earlier design that never got wired to the code
--  (no repository targets it) and is left in place for historical continuity
--  until a future migration retires it.
--
--  Design notes (ServiceCase):
--    * Clustered PK on Id (UNIQUEIDENTIFIER DEFAULT NEWID()) mirrors the
--      attachment table below. No ClusterKey surrogate — this table's insert
--      rate is bounded by field activity (dozens/day per store, not millions),
--      so GUID page-split churn is not a concern.
--    * RowVersion powers the repository's optimistic concurrency check
--      (`WHERE @RowVersion IS NULL OR RowVersion = @RowVersion`). No soft
--      delete — service cases are never purged; they reach a terminal
--      Closed or Cancelled state and stay there for audit.
--    * Status is an NVARCHAR with a CHECK — the allowed set is pinned to
--      the domain's ServiceCaseStatus enum. `Unknown` is included so the
--      repository's `Enum.TryParse` fallback never violates the constraint
--      on a forensic insert from a bad source.
--    * FKs to vp.Store and vp.[User] — the `rvm` schema depends on `vp`
--      for identity and store lookups; the reverse is never true.
--
--  Design notes (ServiceCaseAttachment):
--    * Client-direct upload means the only authoritative record that an
--      attachment actually exists (and was allowed) is this table. The
--      storage account is the payload store; this table is the ledger.
--    * Deletions are soft (DeletedAt) so audit queries always see the
--      historical list. The lifecycle policy on the `attachments` container
--      handles physical purge after 5 years.
--    * SizeBytes is validated <= 20 MB (20,971,520) on write to keep the
--      mobile app bundles sensible. Enforced both in the app handler and
--      as a CHECK constraint here for defence in depth.
--    * ContentType is a narrow allow-list enforced at the API layer; we
--      persist whatever the validator accepted so forensic queries can
--      reconstruct exactly what the client claimed to upload.
-- =============================================================================

IF NOT EXISTS (SELECT 1 FROM sys.schemas WHERE name = 'rvm')
    EXEC('CREATE SCHEMA rvm');
GO

-- -----------------------------------------------------------------------------
--  rvm.ServiceCase — service-case aggregate root
-- -----------------------------------------------------------------------------
IF NOT EXISTS (SELECT 1 FROM sys.tables WHERE name = 'ServiceCase' AND schema_id = SCHEMA_ID('rvm'))
BEGIN
    CREATE TABLE rvm.ServiceCase
    (
        Id                UNIQUEIDENTIFIER  NOT NULL CONSTRAINT DF_ServiceCase_Id DEFAULT NEWID(),
        StoreId           UNIQUEIDENTIFIER  NOT NULL,
        RvmSerial         NVARCHAR(60)      NOT NULL,
        Status            NVARCHAR(30)      NOT NULL,
        Description       NVARCHAR(1000)    NOT NULL,
        OpenedByUserId    UNIQUEIDENTIFIER  NOT NULL,
        AssignedToUserId  UNIQUEIDENTIFIER  NULL,
        TomraTicketId     NVARCHAR(100)     NULL,
        Reason            NVARCHAR(400)     NULL,
        OpenedAt          DATETIMEOFFSET(3) NOT NULL CONSTRAINT DF_ServiceCase_OpenedAt DEFAULT SYSUTCDATETIME(),
        ClosedAt          DATETIMEOFFSET(3) NULL,
        RowVersion        ROWVERSION        NOT NULL,

        CONSTRAINT PK_ServiceCase PRIMARY KEY CLUSTERED (Id ASC),
        CONSTRAINT FK_ServiceCase_Store
            FOREIGN KEY (StoreId) REFERENCES vp.Store (Id),
        CONSTRAINT FK_ServiceCase_OpenedByUser
            FOREIGN KEY (OpenedByUserId) REFERENCES vp.[User] (Id),
        CONSTRAINT FK_ServiceCase_AssignedToUser
            FOREIGN KEY (AssignedToUserId) REFERENCES vp.[User] (Id),
        CONSTRAINT CK_ServiceCase_Status
            CHECK (Status IN ('Open','InProgress','Escalated','Resolved','Closed','Cancelled','Unknown'))
    );

    -- "List for store, optionally filtered by status, newest first" — primary
    -- query path from the API's ListForStoreAsync.
    CREATE NONCLUSTERED INDEX IX_ServiceCase_Store_OpenedAt
        ON rvm.ServiceCase (StoreId ASC, OpenedAt DESC)
        INCLUDE (RvmSerial, Status, Description, OpenedByUserId, AssignedToUserId,
                 TomraTicketId, Reason, ClosedAt);

    -- "How many live cases are already open against this RVM?" — supports
    -- CountLiveForRvmAsync's dedup guard.
    CREATE NONCLUSTERED INDEX IX_ServiceCase_RvmSerial_Status
        ON rvm.ServiceCase (RvmSerial ASC, Status ASC);
END
GO

-- -----------------------------------------------------------------------------
--  rvm.ServiceCaseAttachment — blob-storage artefacts bound to a case
-- -----------------------------------------------------------------------------
IF NOT EXISTS (SELECT 1 FROM sys.tables WHERE name = 'ServiceCaseAttachment' AND schema_id = SCHEMA_ID('rvm'))
BEGIN
    CREATE TABLE rvm.ServiceCaseAttachment
    (
        Id               UNIQUEIDENTIFIER  NOT NULL CONSTRAINT DF_ServiceCaseAttachment_Id DEFAULT NEWID(),
        ServiceCaseId    UNIQUEIDENTIFIER  NOT NULL,
        BlobContainer    NVARCHAR(64)      NOT NULL,              -- always 'attachments' today; kept explicit for future multi-container
        BlobPath         NVARCHAR(512)     NOT NULL,              -- relative path inside the container (case-id/uuid.ext)
        OriginalFileName NVARCHAR(256)     NOT NULL,              -- what the client named the file; sanitised but preserved
        ContentType      NVARCHAR(128)     NOT NULL,              -- MIME from the allow-list (image/jpeg, image/png, application/pdf, ...)
        SizeBytes        BIGINT            NOT NULL,
        UploadedByUserId UNIQUEIDENTIFIER  NOT NULL,
        UploadedAt       DATETIMEOFFSET(3) NOT NULL CONSTRAINT DF_ServiceCaseAttachment_UploadedAt DEFAULT SYSDATETIMEOFFSET(),
        DeletedAt        DATETIMEOFFSET(3) NULL,
        DeletedByUserId  UNIQUEIDENTIFIER  NULL,
        RowVersion       ROWVERSION        NOT NULL,

        CONSTRAINT PK_ServiceCaseAttachment PRIMARY KEY CLUSTERED (Id ASC),
        CONSTRAINT FK_ServiceCaseAttachment_ServiceCase
            FOREIGN KEY (ServiceCaseId) REFERENCES rvm.ServiceCase (Id),
        CONSTRAINT CK_ServiceCaseAttachment_SizeBytes
            CHECK (SizeBytes > 0 AND SizeBytes <= 20971520),       -- 20 MB cap
        CONSTRAINT UQ_ServiceCaseAttachment_BlobPath
            UNIQUE (BlobContainer, BlobPath)                        -- SAS replay / duplicate-confirm guard
    );

    -- Case detail page lists attachments per case in upload-order.
    CREATE NONCLUSTERED INDEX IX_ServiceCaseAttachment_CaseId_UploadedAt
        ON rvm.ServiceCaseAttachment (ServiceCaseId ASC, UploadedAt ASC)
        INCLUDE (BlobContainer, BlobPath, OriginalFileName, ContentType, SizeBytes, DeletedAt);

    -- Audit sweep: "who uploaded what across the whole system in window X".
    CREATE NONCLUSTERED INDEX IX_ServiceCaseAttachment_UploadedAt
        ON rvm.ServiceCaseAttachment (UploadedAt DESC)
        WHERE DeletedAt IS NULL;
END
GO
