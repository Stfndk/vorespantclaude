-- =============================================================================
-- V0001 — Initial schema (COMP-009 / TASK-002)
-- =============================================================================
-- Every table in this schema follows these conventions:
--   Id           UNIQUEIDENTIFIER    NOT NULL  DEFAULT NEWSEQUENTIALID()
--                                    PRIMARY KEY NONCLUSTERED
--   CreatedAt    DATETIMEOFFSET(3)   NOT NULL  DEFAULT SYSUTCDATETIME()
--   UpdatedAt    DATETIMEOFFSET(3)   NOT NULL  DEFAULT SYSUTCDATETIME()
--   DeletedAt    DATETIMEOFFSET(3)   NULL                        -- soft delete
--
-- The clustered key is a monotonic CreatedAt-based column — we do NOT cluster
-- on the GUID primary key to avoid page-split churn on inserts. Instead we
-- use a BIGINT IDENTITY surrogate `ClusterKey` with a CLUSTERED INDEX. Joins
-- and lookups always go through the GUID (NONCLUSTERED PK).
--
-- Naming conventions:
--   * Schema  = vp
--   * Tables  = PascalCase singular (Store, Visit, User) — except junction
--     tables which keep both names (e.g. UserRole).
--   * Indexes = IX_{Table}_{Columns}
--   * Foreign keys = FK_{Child}_{Parent}_{Column}
--   * Check constraints = CK_{Table}_{Description}
-- =============================================================================

-- -----------------------------------------------------------------------------
--  Schema
-- -----------------------------------------------------------------------------
IF NOT EXISTS (SELECT 1 FROM sys.schemas WHERE name = 'vp')
    EXEC('CREATE SCHEMA vp');
GO

-- -----------------------------------------------------------------------------
--  Roles — fixed reference list. Seeded in V0002.
-- -----------------------------------------------------------------------------
IF NOT EXISTS (SELECT 1 FROM sys.tables WHERE name = 'Role' AND schema_id = SCHEMA_ID('vp'))
BEGIN
    CREATE TABLE vp.Role (
        Id              UNIQUEIDENTIFIER    NOT NULL  DEFAULT NEWSEQUENTIALID()
                            CONSTRAINT PK_Role PRIMARY KEY NONCLUSTERED,
        ClusterKey      BIGINT IDENTITY(1,1) NOT NULL,
        Code            NVARCHAR(50)        NOT NULL,
        DisplayName     NVARCHAR(120)       NOT NULL,
        Description     NVARCHAR(400)       NULL,
        CreatedAt       DATETIMEOFFSET(3)   NOT NULL  DEFAULT SYSUTCDATETIME(),
        UpdatedAt       DATETIMEOFFSET(3)   NOT NULL  DEFAULT SYSUTCDATETIME(),
        DeletedAt       DATETIMEOFFSET(3)   NULL,
        CONSTRAINT UX_Role_Code UNIQUE (Code)
    );
    CREATE CLUSTERED INDEX IX_Role_ClusterKey ON vp.Role (ClusterKey);
END
GO

-- -----------------------------------------------------------------------------
--  User — identity mapped from Entra tenants (workforce + External ID)
-- -----------------------------------------------------------------------------
IF NOT EXISTS (SELECT 1 FROM sys.tables WHERE name = 'User' AND schema_id = SCHEMA_ID('vp'))
BEGIN
    CREATE TABLE vp.[User] (
        Id                  UNIQUEIDENTIFIER    NOT NULL  DEFAULT NEWSEQUENTIALID()
                                CONSTRAINT PK_User PRIMARY KEY NONCLUSTERED,
        ClusterKey          BIGINT IDENTITY(1,1) NOT NULL,
        EntraObjectId       UNIQUEIDENTIFIER    NOT NULL,              -- OID claim
        TenantId            UNIQUEIDENTIFIER    NOT NULL,              -- TID claim
        IssuerTag           NVARCHAR(40)        NOT NULL,              -- 'external' | 'workforce'
        Email               NVARCHAR(320)       NULL,
        DisplayName         NVARCHAR(200)       NOT NULL,
        PhoneE164           NVARCHAR(20)        NULL,
        PreferredLanguage   NVARCHAR(10)        NOT NULL  DEFAULT 'da',
        LastLoginAt         DATETIMEOFFSET(3)   NULL,
        CreatedAt           DATETIMEOFFSET(3)   NOT NULL  DEFAULT SYSUTCDATETIME(),
        UpdatedAt           DATETIMEOFFSET(3)   NOT NULL  DEFAULT SYSUTCDATETIME(),
        DeletedAt           DATETIMEOFFSET(3)   NULL,
        CONSTRAINT UX_User_Entra UNIQUE (EntraObjectId, TenantId),
        CONSTRAINT CK_User_IssuerTag CHECK (IssuerTag IN ('external', 'workforce'))
    );
    CREATE CLUSTERED INDEX IX_User_ClusterKey ON vp.[User] (ClusterKey);
    CREATE INDEX IX_User_Email ON vp.[User] (Email) WHERE Email IS NOT NULL;
END
GO

-- -----------------------------------------------------------------------------
--  Store — retail locations registered with DRS
-- -----------------------------------------------------------------------------
IF NOT EXISTS (SELECT 1 FROM sys.tables WHERE name = 'Store' AND schema_id = SCHEMA_ID('vp'))
BEGIN
    CREATE TABLE vp.Store (
        Id                  UNIQUEIDENTIFIER    NOT NULL  DEFAULT NEWSEQUENTIALID()
                                CONSTRAINT PK_Store PRIMARY KEY NONCLUSTERED,
        ClusterKey          BIGINT IDENTITY(1,1) NOT NULL,
        DrsStoreNumber      NVARCHAR(20)        NOT NULL,
        CvrNumber           NVARCHAR(8)         NOT NULL,              -- Danish CVR
        LegalName           NVARCHAR(300)       NOT NULL,
        TradingName         NVARCHAR(300)       NULL,
        AddressLine1        NVARCHAR(300)       NOT NULL,
        AddressLine2        NVARCHAR(300)       NULL,
        PostalCode          NVARCHAR(10)        NOT NULL,
        City                NVARCHAR(200)       NOT NULL,
        Country             NVARCHAR(2)         NOT NULL  DEFAULT 'DK',
        LatitudeE6          INT                 NULL,
        LongitudeE6         INT                 NULL,
        TimeZone            NVARCHAR(60)        NOT NULL  DEFAULT 'Europe/Copenhagen',
        HasRvm              BIT                 NOT NULL  DEFAULT 0,
        RvmCount            INT                 NOT NULL  DEFAULT 0,
        PickupScheduleJson  NVARCHAR(MAX)       NULL,                  -- cached from DIS
        Status              NVARCHAR(30)        NOT NULL  DEFAULT 'active',
        CreatedAt           DATETIMEOFFSET(3)   NOT NULL  DEFAULT SYSUTCDATETIME(),
        UpdatedAt           DATETIMEOFFSET(3)   NOT NULL  DEFAULT SYSUTCDATETIME(),
        DeletedAt           DATETIMEOFFSET(3)   NULL,
        CONSTRAINT UX_Store_DrsStoreNumber UNIQUE (DrsStoreNumber),
        CONSTRAINT CK_Store_Status CHECK (Status IN ('active', 'suspended', 'closed'))
    );
    CREATE CLUSTERED INDEX IX_Store_ClusterKey ON vp.Store (ClusterKey);
    CREATE INDEX IX_Store_CvrNumber ON vp.Store (CvrNumber);
    CREATE INDEX IX_Store_PostalCode ON vp.Store (PostalCode);
END
GO

-- -----------------------------------------------------------------------------
--  UserRole — junction; a user can have N roles, scoped optionally to a store
-- -----------------------------------------------------------------------------
IF NOT EXISTS (SELECT 1 FROM sys.tables WHERE name = 'UserRole' AND schema_id = SCHEMA_ID('vp'))
BEGIN
    CREATE TABLE vp.UserRole (
        Id                  UNIQUEIDENTIFIER    NOT NULL  DEFAULT NEWSEQUENTIALID()
                                CONSTRAINT PK_UserRole PRIMARY KEY NONCLUSTERED,
        ClusterKey          BIGINT IDENTITY(1,1) NOT NULL,
        UserId              UNIQUEIDENTIFIER    NOT NULL,
        RoleId              UNIQUEIDENTIFIER    NOT NULL,
        StoreId             UNIQUEIDENTIFIER    NULL,                  -- NULL = org-wide role
        GrantedAt           DATETIMEOFFSET(3)   NOT NULL  DEFAULT SYSUTCDATETIME(),
        GrantedBy           UNIQUEIDENTIFIER    NULL,
        CreatedAt           DATETIMEOFFSET(3)   NOT NULL  DEFAULT SYSUTCDATETIME(),
        UpdatedAt           DATETIMEOFFSET(3)   NOT NULL  DEFAULT SYSUTCDATETIME(),
        DeletedAt           DATETIMEOFFSET(3)   NULL,
        CONSTRAINT FK_UserRole_User   FOREIGN KEY (UserId)  REFERENCES vp.[User] (Id),
        CONSTRAINT FK_UserRole_Role   FOREIGN KEY (RoleId)  REFERENCES vp.Role   (Id),
        CONSTRAINT FK_UserRole_Store  FOREIGN KEY (StoreId) REFERENCES vp.Store  (Id)
    );
    CREATE CLUSTERED INDEX IX_UserRole_ClusterKey ON vp.UserRole (ClusterKey);
    CREATE UNIQUE INDEX UX_UserRole_User_Role_Store
        ON vp.UserRole (UserId, RoleId, StoreId)
        WHERE DeletedAt IS NULL;
    CREATE INDEX IX_UserRole_StoreId ON vp.UserRole (StoreId) WHERE StoreId IS NOT NULL;
END
GO

-- -----------------------------------------------------------------------------
--  Session — logical session for auditing (device, store context)
-- -----------------------------------------------------------------------------
IF NOT EXISTS (SELECT 1 FROM sys.tables WHERE name = 'Session' AND schema_id = SCHEMA_ID('vp'))
BEGIN
    CREATE TABLE vp.[Session] (
        Id                  UNIQUEIDENTIFIER    NOT NULL  DEFAULT NEWSEQUENTIALID()
                                CONSTRAINT PK_Session PRIMARY KEY NONCLUSTERED,
        ClusterKey          BIGINT IDENTITY(1,1) NOT NULL,
        UserId              UNIQUEIDENTIFIER    NOT NULL,
        StoreId             UNIQUEIDENTIFIER    NULL,
        DeviceId            NVARCHAR(200)       NULL,
        DevicePlatform      NVARCHAR(20)        NULL,                  -- 'ios' | 'android' | 'web'
        AppVersion          NVARCHAR(40)        NULL,
        IpHash              BINARY(32)          NULL,
        StartedAt           DATETIMEOFFSET(3)   NOT NULL  DEFAULT SYSUTCDATETIME(),
        EndedAt             DATETIMEOFFSET(3)   NULL,
        CreatedAt           DATETIMEOFFSET(3)   NOT NULL  DEFAULT SYSUTCDATETIME(),
        UpdatedAt           DATETIMEOFFSET(3)   NOT NULL  DEFAULT SYSUTCDATETIME(),
        DeletedAt           DATETIMEOFFSET(3)   NULL,
        CONSTRAINT FK_Session_User  FOREIGN KEY (UserId)  REFERENCES vp.[User] (Id),
        CONSTRAINT FK_Session_Store FOREIGN KEY (StoreId) REFERENCES vp.Store  (Id),
        CONSTRAINT CK_Session_Platform CHECK (DevicePlatform IS NULL OR DevicePlatform IN ('ios','android','web'))
    );
    CREATE CLUSTERED INDEX IX_Session_ClusterKey ON vp.[Session] (ClusterKey);
    CREATE INDEX IX_Session_User_StartedAt ON vp.[Session] (UserId, StartedAt DESC);
END
GO

-- -----------------------------------------------------------------------------
--  Visit — a planned/actual DRS visit to a store (pickup, service, audit)
-- -----------------------------------------------------------------------------
IF NOT EXISTS (SELECT 1 FROM sys.tables WHERE name = 'Visit' AND schema_id = SCHEMA_ID('vp'))
BEGIN
    CREATE TABLE vp.Visit (
        Id                  UNIQUEIDENTIFIER    NOT NULL  DEFAULT NEWSEQUENTIALID()
                                CONSTRAINT PK_Visit PRIMARY KEY NONCLUSTERED,
        ClusterKey          BIGINT IDENTITY(1,1) NOT NULL,
        StoreId             UNIQUEIDENTIFIER    NOT NULL,
        VisitType           NVARCHAR(30)        NOT NULL,              -- 'pickup' | 'rvm-service' | 'audit'
        ScheduledFor        DATETIMEOFFSET(3)   NOT NULL,
        Window              NVARCHAR(40)        NULL,                  -- e.g. '08:00-12:00'
        Status              NVARCHAR(30)        NOT NULL  DEFAULT 'scheduled',
        CheckedInAt         DATETIMEOFFSET(3)   NULL,
        CompletedAt         DATETIMEOFFSET(3)   NULL,
        DriverName          NVARCHAR(200)       NULL,
        VehicleRegistration NVARCHAR(20)        NULL,
        ExternalRef         NVARCHAR(100)       NULL,                  -- DIS correlation id
        NotesEncrypted      VARBINARY(MAX)      NULL,                  -- Always Encrypted-ready
        CreatedAt           DATETIMEOFFSET(3)   NOT NULL  DEFAULT SYSUTCDATETIME(),
        UpdatedAt           DATETIMEOFFSET(3)   NOT NULL  DEFAULT SYSUTCDATETIME(),
        DeletedAt           DATETIMEOFFSET(3)   NULL,
        CONSTRAINT FK_Visit_Store FOREIGN KEY (StoreId) REFERENCES vp.Store (Id),
        CONSTRAINT CK_Visit_Type   CHECK (VisitType IN ('pickup','rvm-service','audit')),
        CONSTRAINT CK_Visit_Status CHECK (Status IN ('scheduled','en-route','arrived','in-progress','completed','cancelled','no-show'))
    );
    CREATE CLUSTERED INDEX IX_Visit_ClusterKey ON vp.Visit (ClusterKey);
    CREATE INDEX IX_Visit_Store_ScheduledFor ON vp.Visit (StoreId, ScheduledFor DESC);
    CREATE INDEX IX_Visit_ScheduledFor ON vp.Visit (ScheduledFor) WHERE DeletedAt IS NULL;
    CREATE INDEX IX_Visit_Status ON vp.Visit (Status) WHERE DeletedAt IS NULL;
END
GO

-- -----------------------------------------------------------------------------
--  PickupChangeRequest — store asks DRS to shift the pickup schedule
-- -----------------------------------------------------------------------------
IF NOT EXISTS (SELECT 1 FROM sys.tables WHERE name = 'PickupChangeRequest' AND schema_id = SCHEMA_ID('vp'))
BEGIN
    CREATE TABLE vp.PickupChangeRequest (
        Id                  UNIQUEIDENTIFIER    NOT NULL  DEFAULT NEWSEQUENTIALID()
                                CONSTRAINT PK_PickupChangeRequest PRIMARY KEY NONCLUSTERED,
        ClusterKey          BIGINT IDENTITY(1,1) NOT NULL,
        StoreId             UNIQUEIDENTIFIER    NOT NULL,
        SubmittedByUserId   UNIQUEIDENTIFIER    NOT NULL,
        OriginalVisitId     UNIQUEIDENTIFIER    NULL,
        RequestedDate       DATE                NOT NULL,
        RequestedWindow     NVARCHAR(40)        NULL,
        Reason              NVARCHAR(500)       NULL,
        Status              NVARCHAR(30)        NOT NULL  DEFAULT 'pending',
        DecisionAt          DATETIMEOFFSET(3)   NULL,
        DecisionByUserId    UNIQUEIDENTIFIER    NULL,
        DecisionComment     NVARCHAR(500)       NULL,
        ExternalRef         NVARCHAR(100)       NULL,
        CreatedAt           DATETIMEOFFSET(3)   NOT NULL  DEFAULT SYSUTCDATETIME(),
        UpdatedAt           DATETIMEOFFSET(3)   NOT NULL  DEFAULT SYSUTCDATETIME(),
        DeletedAt           DATETIMEOFFSET(3)   NULL,
        CONSTRAINT FK_PCR_Store            FOREIGN KEY (StoreId)           REFERENCES vp.Store  (Id),
        CONSTRAINT FK_PCR_SubmittedByUser  FOREIGN KEY (SubmittedByUserId) REFERENCES vp.[User] (Id),
        CONSTRAINT FK_PCR_OriginalVisit    FOREIGN KEY (OriginalVisitId)   REFERENCES vp.Visit  (Id),
        CONSTRAINT FK_PCR_DecisionByUser   FOREIGN KEY (DecisionByUserId)  REFERENCES vp.[User] (Id),
        CONSTRAINT CK_PCR_Status CHECK (Status IN ('pending','approved','rejected','withdrawn','auto-rejected'))
    );
    CREATE CLUSTERED INDEX IX_PCR_ClusterKey ON vp.PickupChangeRequest (ClusterKey);
    CREATE INDEX IX_PCR_Store_Status ON vp.PickupChangeRequest (StoreId, Status);
    CREATE INDEX IX_PCR_Status_Created ON vp.PickupChangeRequest (Status, CreatedAt DESC) WHERE DeletedAt IS NULL;
END
GO

-- -----------------------------------------------------------------------------
--  RvmServiceCase — store-reported RVM fault or service call
-- -----------------------------------------------------------------------------
IF NOT EXISTS (SELECT 1 FROM sys.tables WHERE name = 'RvmServiceCase' AND schema_id = SCHEMA_ID('vp'))
BEGIN
    CREATE TABLE vp.RvmServiceCase (
        Id                  UNIQUEIDENTIFIER    NOT NULL  DEFAULT NEWSEQUENTIALID()
                                CONSTRAINT PK_RvmServiceCase PRIMARY KEY NONCLUSTERED,
        ClusterKey          BIGINT IDENTITY(1,1) NOT NULL,
        StoreId             UNIQUEIDENTIFIER    NOT NULL,
        ReportedByUserId    UNIQUEIDENTIFIER    NOT NULL,
        RvmIdentifier       NVARCHAR(60)        NULL,                  -- Tomra serial
        Symptom             NVARCHAR(80)        NOT NULL,              -- e.g. 'jam', 'offline'
        Description         NVARCHAR(1000)      NULL,
        Priority            NVARCHAR(20)        NOT NULL  DEFAULT 'normal',
        Status              NVARCHAR(30)        NOT NULL  DEFAULT 'open',
        SlaTargetAt         DATETIMEOFFSET(3)   NULL,
        AssignedAt          DATETIMEOFFSET(3)   NULL,
        ResolvedAt          DATETIMEOFFSET(3)   NULL,
        ExternalRef         NVARCHAR(100)       NULL,                  -- Zylinc / service desk
        CreatedAt           DATETIMEOFFSET(3)   NOT NULL  DEFAULT SYSUTCDATETIME(),
        UpdatedAt           DATETIMEOFFSET(3)   NOT NULL  DEFAULT SYSUTCDATETIME(),
        DeletedAt           DATETIMEOFFSET(3)   NULL,
        CONSTRAINT FK_Rvm_Store            FOREIGN KEY (StoreId)          REFERENCES vp.Store  (Id),
        CONSTRAINT FK_Rvm_ReportedByUser   FOREIGN KEY (ReportedByUserId) REFERENCES vp.[User] (Id),
        CONSTRAINT CK_Rvm_Priority CHECK (Priority IN ('low','normal','high','critical')),
        CONSTRAINT CK_Rvm_Status   CHECK (Status   IN ('open','triaged','dispatched','on-site','resolved','cancelled'))
    );
    CREATE CLUSTERED INDEX IX_Rvm_ClusterKey ON vp.RvmServiceCase (ClusterKey);
    CREATE INDEX IX_Rvm_Store_Status ON vp.RvmServiceCase (StoreId, Status);
    CREATE INDEX IX_Rvm_Priority_Status ON vp.RvmServiceCase (Priority, Status) WHERE DeletedAt IS NULL;
END
GO

-- -----------------------------------------------------------------------------
--  NotificationLog — every notification we attempted to send
-- -----------------------------------------------------------------------------
IF NOT EXISTS (SELECT 1 FROM sys.tables WHERE name = 'NotificationLog' AND schema_id = SCHEMA_ID('vp'))
BEGIN
    CREATE TABLE vp.NotificationLog (
        Id                  UNIQUEIDENTIFIER    NOT NULL  DEFAULT NEWSEQUENTIALID()
                                CONSTRAINT PK_NotificationLog PRIMARY KEY NONCLUSTERED,
        ClusterKey          BIGINT IDENTITY(1,1) NOT NULL,
        UserId              UNIQUEIDENTIFIER    NULL,                  -- NULL for broadcast
        StoreId             UNIQUEIDENTIFIER    NULL,
        Channel             NVARCHAR(20)        NOT NULL,              -- 'push' | 'email' | 'sms'
        Template            NVARCHAR(100)       NOT NULL,
        PayloadJson         NVARCHAR(MAX)       NULL,
        CorrelationId       NVARCHAR(80)        NULL,
        ExternalMessageId   NVARCHAR(200)       NULL,                  -- FCM id / ACS id
        Status              NVARCHAR(30)        NOT NULL  DEFAULT 'queued',
        AttemptedAt         DATETIMEOFFSET(3)   NULL,
        DeliveredAt         DATETIMEOFFSET(3)   NULL,
        FailureReason       NVARCHAR(500)       NULL,
        CreatedAt           DATETIMEOFFSET(3)   NOT NULL  DEFAULT SYSUTCDATETIME(),
        UpdatedAt           DATETIMEOFFSET(3)   NOT NULL  DEFAULT SYSUTCDATETIME(),
        DeletedAt           DATETIMEOFFSET(3)   NULL,
        CONSTRAINT FK_NotifLog_User  FOREIGN KEY (UserId)  REFERENCES vp.[User] (Id),
        CONSTRAINT FK_NotifLog_Store FOREIGN KEY (StoreId) REFERENCES vp.Store  (Id),
        CONSTRAINT CK_NotifLog_Channel CHECK (Channel IN ('push','email','sms')),
        CONSTRAINT CK_NotifLog_Status  CHECK (Status IN ('queued','sent','delivered','failed','suppressed'))
    );
    CREATE CLUSTERED INDEX IX_NotifLog_ClusterKey ON vp.NotificationLog (ClusterKey);
    CREATE INDEX IX_NotifLog_User_Created  ON vp.NotificationLog (UserId, CreatedAt DESC);
    CREATE INDEX IX_NotifLog_Correlation   ON vp.NotificationLog (CorrelationId) WHERE CorrelationId IS NOT NULL;
END
GO

-- -----------------------------------------------------------------------------
--  AuditLog — security/admin-relevant actions (cross-table)
-- -----------------------------------------------------------------------------
IF NOT EXISTS (SELECT 1 FROM sys.tables WHERE name = 'AuditLog' AND schema_id = SCHEMA_ID('vp'))
BEGIN
    CREATE TABLE vp.AuditLog (
        Id                  UNIQUEIDENTIFIER    NOT NULL  DEFAULT NEWSEQUENTIALID()
                                CONSTRAINT PK_AuditLog PRIMARY KEY NONCLUSTERED,
        ClusterKey          BIGINT IDENTITY(1,1) NOT NULL,
        ActorUserId         UNIQUEIDENTIFIER    NULL,                  -- NULL for system actor
        ActorDisplayName    NVARCHAR(200)       NULL,
        Action              NVARCHAR(80)        NOT NULL,              -- e.g. 'role.granted'
        TargetTable         NVARCHAR(80)        NULL,
        TargetId            UNIQUEIDENTIFIER    NULL,
        PayloadJson         NVARCHAR(MAX)       NULL,
        CorrelationId       NVARCHAR(80)        NULL,
        CreatedAt           DATETIMEOFFSET(3)   NOT NULL  DEFAULT SYSUTCDATETIME(),
        CONSTRAINT FK_AuditLog_Actor FOREIGN KEY (ActorUserId) REFERENCES vp.[User] (Id)
    );
    CREATE CLUSTERED INDEX IX_AuditLog_ClusterKey ON vp.AuditLog (ClusterKey);
    CREATE INDEX IX_AuditLog_Actor_Created ON vp.AuditLog (ActorUserId, CreatedAt DESC);
    CREATE INDEX IX_AuditLog_Target ON vp.AuditLog (TargetTable, TargetId) WHERE TargetId IS NOT NULL;
    CREATE INDEX IX_AuditLog_Correlation ON vp.AuditLog (CorrelationId) WHERE CorrelationId IS NOT NULL;
END
GO

-- -----------------------------------------------------------------------------
--  KpiSnapshot — daily aggregates computed by KpiAggregateJob
-- -----------------------------------------------------------------------------
IF NOT EXISTS (SELECT 1 FROM sys.tables WHERE name = 'KpiSnapshot' AND schema_id = SCHEMA_ID('vp'))
BEGIN
    CREATE TABLE vp.KpiSnapshot (
        Id                  UNIQUEIDENTIFIER    NOT NULL  DEFAULT NEWSEQUENTIALID()
                                CONSTRAINT PK_KpiSnapshot PRIMARY KEY NONCLUSTERED,
        ClusterKey          BIGINT IDENTITY(1,1) NOT NULL,
        SnapshotDate        DATE                NOT NULL,
        Scope               NVARCHAR(40)        NOT NULL,              -- 'platform' | 'store'
        StoreId             UNIQUEIDENTIFIER    NULL,
        MetricsJson         NVARCHAR(MAX)       NOT NULL,              -- { activeStores, receiptCount, ... }
        CreatedAt           DATETIMEOFFSET(3)   NOT NULL  DEFAULT SYSUTCDATETIME(),
        UpdatedAt           DATETIMEOFFSET(3)   NOT NULL  DEFAULT SYSUTCDATETIME(),
        DeletedAt           DATETIMEOFFSET(3)   NULL,
        CONSTRAINT FK_KpiSnapshot_Store FOREIGN KEY (StoreId) REFERENCES vp.Store (Id),
        CONSTRAINT CK_KpiSnapshot_Scope CHECK (Scope IN ('platform','store'))
    );
    CREATE CLUSTERED INDEX IX_KpiSnapshot_ClusterKey ON vp.KpiSnapshot (ClusterKey);
    CREATE UNIQUE INDEX UX_KpiSnapshot_Date_Scope_Store
        ON vp.KpiSnapshot (SnapshotDate, Scope, StoreId)
        WHERE DeletedAt IS NULL;
END
GO

-- -----------------------------------------------------------------------------
--  ContentMetadata — news/howto content surfaced in the in-app feed
-- -----------------------------------------------------------------------------
IF NOT EXISTS (SELECT 1 FROM sys.tables WHERE name = 'ContentMetadata' AND schema_id = SCHEMA_ID('vp'))
BEGIN
    CREATE TABLE vp.ContentMetadata (
        Id                  UNIQUEIDENTIFIER    NOT NULL  DEFAULT NEWSEQUENTIALID()
                                CONSTRAINT PK_ContentMetadata PRIMARY KEY NONCLUSTERED,
        ClusterKey          BIGINT IDENTITY(1,1) NOT NULL,
        Slug                NVARCHAR(120)       NOT NULL,
        Title               NVARCHAR(300)       NOT NULL,
        Summary             NVARCHAR(1000)      NULL,
        Category            NVARCHAR(60)        NOT NULL,
        Language            NVARCHAR(10)        NOT NULL  DEFAULT 'da',
        BlobPath            NVARCHAR(500)       NOT NULL,              -- markdown body in blob
        PublishedAt         DATETIMEOFFSET(3)   NULL,
        ExpiresAt           DATETIMEOFFSET(3)   NULL,
        AudienceJson        NVARCHAR(MAX)       NULL,                  -- targeting rules
        Status              NVARCHAR(20)        NOT NULL  DEFAULT 'draft',
        CreatedAt           DATETIMEOFFSET(3)   NOT NULL  DEFAULT SYSUTCDATETIME(),
        UpdatedAt           DATETIMEOFFSET(3)   NOT NULL  DEFAULT SYSUTCDATETIME(),
        DeletedAt           DATETIMEOFFSET(3)   NULL,
        CONSTRAINT UX_ContentMetadata_Slug_Lang UNIQUE (Slug, Language),
        CONSTRAINT CK_ContentMetadata_Status CHECK (Status IN ('draft','scheduled','published','archived'))
    );
    CREATE CLUSTERED INDEX IX_Content_ClusterKey ON vp.ContentMetadata (ClusterKey);
    CREATE INDEX IX_Content_Category_Published ON vp.ContentMetadata (Category, PublishedAt DESC) WHERE Status = 'published';
END
GO

-- -----------------------------------------------------------------------------
--  UpdatedAt triggers — keep UpdatedAt monotonic on UPDATE without the app
--  needing to remember. One trigger per table for clarity; they are tiny.
-- -----------------------------------------------------------------------------
DECLARE @sql NVARCHAR(MAX);
DECLARE @tbl NVARCHAR(128);
DECLARE c CURSOR LOCAL FAST_FORWARD FOR
    SELECT name FROM sys.tables
    WHERE schema_id = SCHEMA_ID('vp')
      AND name IN ('Role','User','Store','UserRole','Session','Visit',
                   'PickupChangeRequest','RvmServiceCase','NotificationLog',
                   'KpiSnapshot','ContentMetadata');

OPEN c;
FETCH NEXT FROM c INTO @tbl;
WHILE @@FETCH_STATUS = 0
BEGIN
    SET @sql = N'
        IF OBJECT_ID(''vp.trg_' + @tbl + N'_UpdatedAt'', ''TR'') IS NOT NULL
            DROP TRIGGER vp.trg_' + @tbl + N'_UpdatedAt;';
    EXEC (@sql);

    SET @sql = N'
        CREATE TRIGGER vp.trg_' + @tbl + N'_UpdatedAt
            ON vp.[' + @tbl + N']
            AFTER UPDATE
        AS
        BEGIN
            SET NOCOUNT ON;
            UPDATE t
                SET UpdatedAt = SYSUTCDATETIME()
              FROM vp.[' + @tbl + N'] AS t
              INNER JOIN inserted AS i ON t.Id = i.Id;
        END';
    EXEC (@sql);

    FETCH NEXT FROM c INTO @tbl;
END
CLOSE c;
DEALLOCATE c;
GO
