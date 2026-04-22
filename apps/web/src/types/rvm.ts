/**
 * RVM — shared type definitions.
 *
 * Mirrors the DTOs in `Vorespant.Application.Rvm.Dtos.*`. Severity and
 * outcome vocabularies are lowercased by the server before they reach the
 * browser; keep the string-union literals here matching that contract.
 */

/** Lowercased severity vocabulary emitted by the API. */
export type RvmAlarmSeverity = "p1" | "p2" | "p3";

/**
 * An active (or cleared) alarm row on an RVM. Mirrors `RvmAlarmDto`.
 */
export interface RvmAlarm {
  id: string;
  storeId: string;
  rvmSerial: string;
  alarmCode: string;
  severity: RvmAlarmSeverity | string;
  occurredAt: string;
  clearedAt: string | null;
  description: string | null;
}

/** Lowercased outcome vocabulary emitted by the API for a reset. */
export type RvmResetOutcome = "queued" | "success" | "failed";

/**
 * A remote-reset attempt against an RVM. Mirrors `RvmResetDto`. Carries the
 * caller's daily-cap state so the UI can render "3 of 5 resets used today"
 * without a second round-trip.
 */
export interface RvmReset {
  id: string;
  storeId: string;
  rvmSerial: string;
  triggeringAlarmId: string | null;
  actorUserId: string;
  actorRole: string;
  requestedAt: string;
  outcome: RvmResetOutcome | string;
  completedAt: string | null;
  failureReason: string | null;
  usedResetsToday: number;
  dailyCap: number;
}

/** Request body for POST /api/v1/rvm/{serial}/reset. */
export interface ConfirmResetBody {
  storeId: string;
  triggeringAlarmId?: string | null;
  actorUserId: string;
  actorRole: string;
}

/**
 * Point-in-time status of an individual RVM — firmware, fill level, last
 * alarm, last service. Mirrors `RvmStatusDto`.
 */
export interface RvmStatus {
  rvmSerial: string;
  storeId: string;
  online: boolean;
  fillPercent: number | null;
  lastAlarmCode: string | null;
  lastAlarmAt: string | null;
  lastServiceAt: string | null;
  firmwareVersion: string | null;
}

/** Lowercased service-case status vocabulary emitted by the API. */
export type ServiceCaseStatus =
  | "open"
  | "in-progress"
  | "escalated"
  | "resolved"
  | "closed"
  | "cancelled";

/**
 * A service case opened against an RVM (SCR-014 / SCR-003 active cases strip).
 * Mirrors `ServiceCaseDto`.
 */
export interface ServiceCase {
  id: string;
  storeId: string;
  rvmSerial: string;
  status: ServiceCaseStatus | string;
  description: string;
  openedByUserId: string;
  assignedToUserId: string | null;
  tomraTicketId: string | null;
  reason: string | null;
  openedAt: string;
  closedAt: string | null;
}

/** Request body for POST /api/v1/cases — create a new service case. */
export interface CreateServiceCaseBody {
  storeId: string;
  rvmSerial: string;
  description: string;
  openedByUserId: string;
  reason?: string | null;
  triggeringAlarmId?: string | null;
}
