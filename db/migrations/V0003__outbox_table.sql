-- =============================================================================
--  V0003 — OutboxMessages table (COMP-012 / TASK-002)
-- -----------------------------------------------------------------------------
--  Transactional outbox used by Vorespant.Messaging.ServiceBusPublisher.
--  Writes land inside the caller's SQL transaction and are shipped to Azure
--  Service Bus asynchronously by the OutboxDispatcher hosted service.
-- =============================================================================

IF OBJECT_ID('dbo.OutboxMessages', 'U') IS NULL
BEGIN
    CREATE TABLE dbo.OutboxMessages
    (
        Id                  BIGINT           IDENTITY(1,1) NOT NULL,
        Topic               NVARCHAR(128)    NOT NULL,
        MessageId           CHAR(32)         NOT NULL,
        Body                NVARCHAR(MAX)    NOT NULL,
        OccurredAt          DATETIMEOFFSET(3) NOT NULL,
        EventType           NVARCHAR(200)    NOT NULL,
        CorrelationId       NVARCHAR(64)     NOT NULL,
        PublishedAt         DATETIMEOFFSET(3) NULL,
        FailedAttempts      INT              NOT NULL CONSTRAINT DF_OutboxMessages_FailedAttempts DEFAULT(0),
        LastFailureReason   NVARCHAR(1000)   NULL,
        LastFailedAt        DATETIMEOFFSET(3) NULL,
        CreatedAt           DATETIMEOFFSET(3) NOT NULL CONSTRAINT DF_OutboxMessages_CreatedAt DEFAULT(SYSUTCDATETIME()),
        CONSTRAINT PK_OutboxMessages PRIMARY KEY CLUSTERED (Id ASC),
        CONSTRAINT UQ_OutboxMessages_MessageId UNIQUE (MessageId)
    );

    -- Pending-row index — every dispatcher tick issues
    --    SELECT TOP(N) ... WHERE PublishedAt IS NULL ORDER BY Id
    -- so a filtered index keeps that read O(N) regardless of backlog size.
    CREATE NONCLUSTERED INDEX IX_OutboxMessages_Pending
        ON dbo.OutboxMessages (Id ASC)
        INCLUDE (Topic, MessageId, OccurredAt, EventType, CorrelationId, FailedAttempts)
        WHERE PublishedAt IS NULL;

    -- Housekeeping index — operators grep by Topic + LastFailedAt when
    -- triaging a stuck backlog.
    CREATE NONCLUSTERED INDEX IX_OutboxMessages_Failed
        ON dbo.OutboxMessages (LastFailedAt DESC)
        WHERE FailedAttempts > 0 AND PublishedAt IS NULL;
END
GO
