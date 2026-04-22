-- =============================================================================
--  V0004 — Visit approval workflow columns (COMP-005 / TASK-005)
-- -----------------------------------------------------------------------------
--  GAP-002 mandates that a pickup request created < 48h before the scheduled
--  date, or on a day where capacity is exhausted, lands in a PendingApproval
--  state for DRS staff to resolve. Visits created > 48h out with capacity
--  available are auto-approved. The existing vp.Visit.Status column tracks
--  the lifecycle once approved (scheduled → en-route → arrived → …) but it
--  doesn't distinguish "approved to schedule" from "awaiting approval".
--
--  This migration adds three nullable columns on vp.Visit so approval state
--  is first-class data (not a notes-field convention) without disturbing any
--  existing row: legacy visits simply carry NULL approval metadata which the
--  application layer treats as "approved" by convention.
-- =============================================================================

IF COL_LENGTH('vp.Visit', 'ApprovalStatus') IS NULL
BEGIN
    ALTER TABLE vp.Visit
        ADD ApprovalStatus      NVARCHAR(20)        NULL,
            RequestedByUserId   UNIQUEIDENTIFIER    NULL,
            AutoApprovedAt      DATETIMEOFFSET(3)   NULL;
END
GO

-- CHECK constraint is added after the columns exist (same migration; separate
-- batch because ALTER TABLE ADD COLUMN needs its own GO on SQL Server).
IF NOT EXISTS (
    SELECT 1
    FROM sys.check_constraints
    WHERE name = 'CK_Visit_ApprovalStatus' AND parent_object_id = OBJECT_ID('vp.Visit')
)
BEGIN
    ALTER TABLE vp.Visit
        ADD CONSTRAINT CK_Visit_ApprovalStatus
        CHECK (ApprovalStatus IS NULL
               OR ApprovalStatus IN ('pending-approval', 'auto-approved', 'approved'));
END
GO

-- Partial index — handlers filter by ApprovalStatus = 'pending-approval' when
-- building the DRS staff queue. Rowcount is bounded (pending-only) so the
-- filtered index stays tiny.
IF NOT EXISTS (
    SELECT 1 FROM sys.indexes
    WHERE name = 'IX_Visit_ApprovalStatus_Pending' AND object_id = OBJECT_ID('vp.Visit')
)
BEGIN
    CREATE NONCLUSTERED INDEX IX_Visit_ApprovalStatus_Pending
        ON vp.Visit (ApprovalStatus, ScheduledFor)
        INCLUDE (StoreId, RequestedByUserId)
        WHERE ApprovalStatus = 'pending-approval' AND DeletedAt IS NULL;
END
GO
