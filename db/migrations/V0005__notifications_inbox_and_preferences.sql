-- =============================================================================
--  V0005 — Notifications inbox, preferences, device tokens, store access
--  (COMP-005 TASK-008 + COMP-006 TASK-001 + TASK-002)
-- -----------------------------------------------------------------------------
--  This migration materialises every table the API notifications module and the
--  notifications worker already query against:
--
--    vp.Notification             — per-user inbox row (fan-out destination)
--    vp.NotificationPreferences  — per-user-per-category channel + quiet-hours
--    vp.UserStoreAccess          — which users have access to which stores
--                                  (used by DapperRecipientResolver)
--    vp.DeviceToken              — FCM device tokens registered by mobile app
--    vp.UserContact              — email + phone used by ACS email / SMS
--
--  All tables use UTF-8-friendly NVARCHAR. Timestamps are DATETIMEOFFSET(3) in
--  UTC (matches the rest of the schema). Idempotent IF NOT EXISTS guards so
--  the migration is safe to replay.
-- =============================================================================

-- -----------------------------------------------------------------------------
-- vp.Notification — user inbox. Each row is one delivered notification for one
-- user. Key = (UserId, SourceTopic, SourceMessageId) for deterministic dedup.
-- -----------------------------------------------------------------------------
IF NOT EXISTS (SELECT 1 FROM sys.tables WHERE name = 'Notification' AND schema_id = SCHEMA_ID('vp'))
BEGIN
    CREATE TABLE vp.Notification (
        Id               UNIQUEIDENTIFIER NOT NULL
                         CONSTRAINT PK_Notification PRIMARY KEY NONCLUSTERED,
        UserId           NVARCHAR(64)     NOT NULL,
        Category         INT              NOT NULL,   -- NotificationCategory enum value
        Severity         INT              NOT NULL,   -- NotificationSeverity  enum value
        Title            NVARCHAR(200)    NOT NULL,
        Body             NVARCHAR(2000)   NOT NULL,
        StoreId          NVARCHAR(32)     NULL,
        SourceTopic      NVARCHAR(64)     NOT NULL,
        SourceMessageId  NVARCHAR(128)    NOT NULL,
        ActionUrl        NVARCHAR(400)    NULL,
        CreatedAtUtc     DATETIMEOFFSET(3) NOT NULL,
        ReadAtUtc        DATETIMEOFFSET(3) NULL,
        CONSTRAINT UQ_Notification_Source
            UNIQUE (UserId, SourceTopic, SourceMessageId)
    );

    -- Clustered on CreatedAtUtc DESC + Id so the most common query
    -- (inbox page "give me user X's latest N unread") is a seek + range scan.
    CREATE CLUSTERED INDEX IX_Notification_User_Created
        ON vp.Notification (UserId, CreatedAtUtc DESC, Id);

    CREATE INDEX IX_Notification_Unread_By_User
        ON vp.Notification (UserId, CreatedAtUtc DESC)
        WHERE ReadAtUtc IS NULL;
END
GO

-- -----------------------------------------------------------------------------
-- vp.NotificationPreferences — per-user-per-category preference. The Settings
-- column is a small JSON blob with the shape:
--   { "channels": ["push","email","sms"], "quietHoursStart":"22:00", "quietHoursEnd":"07:00" }
-- A missing row means "fall back to defaults" (push + inapp only, info+ floor,
-- no quiet hours).
-- -----------------------------------------------------------------------------
IF NOT EXISTS (SELECT 1 FROM sys.tables WHERE name = 'NotificationPreferences' AND schema_id = SCHEMA_ID('vp'))
BEGIN
    CREATE TABLE vp.NotificationPreferences (
        UserId           NVARCHAR(64)     NOT NULL,
        Category         NVARCHAR(32)     NOT NULL,   -- GAP-007 Danish name: alarmer, godkendelser, ...
        Enabled          BIT              NOT NULL CONSTRAINT DF_NotifPrefs_Enabled DEFAULT 1,
        MinimumSeverity  NVARCHAR(16)     NOT NULL CONSTRAINT DF_NotifPrefs_MinSev  DEFAULT ('info'),
        Settings         NVARCHAR(1000)   NULL,
        UpdatedUtc       DATETIMEOFFSET(3) NOT NULL CONSTRAINT DF_NotifPrefs_Updated DEFAULT SYSUTCDATETIME(),
        CONSTRAINT PK_NotificationPreferences PRIMARY KEY CLUSTERED (UserId, Category),
        CONSTRAINT CK_NotifPrefs_MinSev
            CHECK (MinimumSeverity IN ('info', 'warning', 'critical'))
    );
END
GO

-- -----------------------------------------------------------------------------
-- vp.UserStoreAccess — explicit store-membership table. The aggregate view is
-- derived from vp.UserRole + store scoping, but for fast recipient fan-out we
-- denormalise to a UserId → StoreId list. Populated by the API on store
-- assignment / revocation.
-- -----------------------------------------------------------------------------
IF NOT EXISTS (SELECT 1 FROM sys.tables WHERE name = 'UserStoreAccess' AND schema_id = SCHEMA_ID('vp'))
BEGIN
    CREATE TABLE vp.UserStoreAccess (
        UserId        NVARCHAR(64)     NOT NULL,
        StoreId       NVARCHAR(32)     NOT NULL,
        GrantedUtc    DATETIMEOFFSET(3) NOT NULL CONSTRAINT DF_UserStoreAccess_Granted DEFAULT SYSUTCDATETIME(),
        CONSTRAINT PK_UserStoreAccess PRIMARY KEY CLUSTERED (UserId, StoreId)
    );

    -- Reverse lookup: "who has access to store S?" used by DapperRecipientResolver.
    CREATE INDEX IX_UserStoreAccess_Store ON vp.UserStoreAccess (StoreId, UserId);
END
GO

-- -----------------------------------------------------------------------------
-- vp.DeviceToken — FCM device tokens registered by the mobile app on login.
-- A user may have multiple active tokens (one per device). Inactive tokens are
-- soft-deleted by setting RevokedUtc; FcmPushSender filters those out.
-- -----------------------------------------------------------------------------
IF NOT EXISTS (SELECT 1 FROM sys.tables WHERE name = 'DeviceToken' AND schema_id = SCHEMA_ID('vp'))
BEGIN
    CREATE TABLE vp.DeviceToken (
        Id             UNIQUEIDENTIFIER NOT NULL
                       CONSTRAINT PK_DeviceToken PRIMARY KEY NONCLUSTERED
                       CONSTRAINT DF_DeviceToken_Id DEFAULT NEWID(),
        UserId         NVARCHAR(64)     NOT NULL,
        Token          NVARCHAR(512)    NOT NULL,
        Platform       NVARCHAR(16)     NOT NULL,     -- ios | android
        AppVersion     NVARCHAR(32)     NULL,
        RegisteredUtc  DATETIMEOFFSET(3) NOT NULL CONSTRAINT DF_DeviceToken_Reg DEFAULT SYSUTCDATETIME(),
        LastSeenUtc    DATETIMEOFFSET(3) NULL,
        RevokedUtc     DATETIMEOFFSET(3) NULL,
        CONSTRAINT UQ_DeviceToken_User_Token UNIQUE (UserId, Token),
        CONSTRAINT CK_DeviceToken_Platform CHECK (Platform IN ('ios', 'android'))
    );

    CREATE CLUSTERED INDEX IX_DeviceToken_User_Active
        ON vp.DeviceToken (UserId, RevokedUtc);
END
GO

-- -----------------------------------------------------------------------------
-- vp.UserContact — authoritative email + phone for a user. Kept separate from
-- vp.[User] because vp.[User] is the identity aggregate; contact details churn
-- and get updated out-of-band (HR sync, profile edits) so we want the audit
-- trail isolated. ACS email / SMS senders join through here.
-- -----------------------------------------------------------------------------
IF NOT EXISTS (SELECT 1 FROM sys.tables WHERE name = 'UserContact' AND schema_id = SCHEMA_ID('vp'))
BEGIN
    CREATE TABLE vp.UserContact (
        UserId          NVARCHAR(64)     NOT NULL
                        CONSTRAINT PK_UserContact PRIMARY KEY CLUSTERED,
        Email           NVARCHAR(254)    NULL,
        EmailVerified   BIT              NOT NULL CONSTRAINT DF_UserContact_EmailVerified DEFAULT 0,
        PhoneE164       NVARCHAR(32)     NULL,
        PhoneVerified   BIT              NOT NULL CONSTRAINT DF_UserContact_PhoneVerified DEFAULT 0,
        UpdatedUtc      DATETIMEOFFSET(3) NOT NULL CONSTRAINT DF_UserContact_Updated DEFAULT SYSUTCDATETIME(),
        CONSTRAINT CK_UserContact_AtLeastOne
            CHECK (Email IS NOT NULL OR PhoneE164 IS NOT NULL)
    );

    -- Reverse lookup by email for identity conflict detection + by phone for
    -- inbound-SMS reply correlation (future feature).
    CREATE INDEX IX_UserContact_Email ON vp.UserContact (Email) WHERE Email IS NOT NULL;
    CREATE INDEX IX_UserContact_Phone ON vp.UserContact (PhoneE164) WHERE PhoneE164 IS NOT NULL;
END
GO

-- -----------------------------------------------------------------------------
-- Retention-policy DELETE view: used by jobs-service weekly sweep (GAP-007
-- mandates 90-day inbox retention). Read-only selector — jobs-service issues
-- the DELETE itself using the same predicate.
-- -----------------------------------------------------------------------------
IF NOT EXISTS (SELECT 1 FROM sys.views WHERE name = 'NotificationExpiredCandidates' AND schema_id = SCHEMA_ID('vp'))
BEGIN
    EXEC('
    CREATE VIEW vp.NotificationExpiredCandidates AS
    SELECT Id, UserId, CreatedAtUtc
    FROM   vp.Notification
    WHERE  CreatedAtUtc < DATEADD(day, -90, SYSUTCDATETIME());
    ');
END
GO
