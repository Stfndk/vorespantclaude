/**
 * Visits — shared type definitions.
 *
 * Mirrors `Vorespant.Application.Visits.Dtos.VisitDto`. Keep in lock-step with
 * the C# record — the Zod schema in `lib/visits-api.ts` validates every
 * response against this shape, so drift surfaces immediately at the boundary.
 */

/**
 * Visit lifecycle vocabulary (lowercased) returned by the API.
 * Source: `Vorespant.Domain.Visits.VisitStatus`, lowercased at the DTO edge.
 */
export type VisitStatus =
  | "requested"
  | "approved"
  | "autoapproved"
  | "scheduled"
  | "cancelled"
  | "completed";

/**
 * API-facing projection of a pickup/wash-area visit. The wire shape matches
 * `VisitDto` on the server.
 */
export interface Visit {
  id: string;
  storeId: string;
  scheduledFor: string; // ISO 8601
  status: VisitStatus | string;
  requestedByUserId: string;
  notes: string | null;
  autoApprovedAt: string | null;
}

/**
 * A single bookable slot returned by the backend capacity service (pending
 * COMP-005 TASK-005 — the endpoint is stubbed at 48h granularity for now).
 * The slot picker (SCR-031) renders these with the GAP-002 auto-approve UX:
 *
 * - `eligibleForAutoApprove` and 48h in the future → green check.
 * - `eligibleForAutoApprove: false` but still bookable → amber clock.
 * - `available: false` → disabled row, explains why via `unavailableReason`.
 */
export interface VisitSlot {
  startUtc: string;
  endUtc: string;
  available: boolean;
  unavailableReason: string | null;
  eligibleForAutoApprove: boolean;
  capacityRemaining: number;
  capacityTotal: number;
}

/** Request body for POST /api/v1/visits — shape matches `CreateVisitRequest`. */
export interface CreateVisitBody {
  storeId: string;
  scheduledForUtc: string; // ISO 8601
  requestedByUserId: string;
  notes?: string | null;
}

/** Request body for PATCH /api/v1/visits/{id}/reschedule. */
export interface RescheduleVisitBody {
  newScheduledForUtc: string;
  reason?: string | null;
}

/** Request body for POST /api/v1/visits/{id}/cancel. */
export interface CancelVisitBody {
  reason?: string | null;
}
