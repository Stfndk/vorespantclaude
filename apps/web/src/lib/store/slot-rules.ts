import type { VisitSlot } from "@/types/visits";

/**
 * Slot-picker rules — the client-side mirror of the GAP-002 server logic.
 *
 * These helpers are **presentation-only**. The server is always the
 * source of truth for auto-approval — the client just renders the badge
 * and disables the row consistently. Keeping the logic pure (no React,
 * no fetches) lets us unit-test every edge case around DST and the 48h
 * cutoff without spinning up a component.
 *
 * ### Semantics
 *
 * - `isAutoApproveEligible(slot, now)` — true when the slot starts > 48h
 *   from `now` AND the server already marked it eligible. We do not
 *   invent eligibility client-side; we only *remove* it when the clock
 *   is past the cutoff during the picker session (covers "user left the
 *   tab open for two days").
 *
 * - `slotCutoffMinutes(slot, now)` — negative if the slot is before the
 *   cutoff, positive otherwise. Callers use this to decide between the
 *   green-check and amber-clock badge.
 *
 * - `describeSlotAvailability(slot, now)` — one of a small set of
 *   presentation tags the slot-picker renders. Keeps the JSX lean.
 */

/** 48 hours = the GAP-002 auto-approve cutoff. */
export const AUTO_APPROVE_CUTOFF_MINUTES = 48 * 60;

/**
 * Parse a slot's `startUtc` to a Date. Invalid inputs collapse to
 * `Number.POSITIVE_INFINITY` on the cutoff math so those slots fall
 * into the "not eligible" branch rather than explode the UI.
 */
function slotStartMs(slot: VisitSlot): number {
  const t = Date.parse(slot.startUtc);
  return Number.isFinite(t) ? t : Number.NaN;
}

/**
 * Minutes between `now` and the slot's start. Positive means the slot
 * is in the future.
 */
export function slotMinutesFromNow(slot: VisitSlot, now: Date = new Date()): number {
  const ms = slotStartMs(slot);
  if (!Number.isFinite(ms)) return Number.NEGATIVE_INFINITY;
  return (ms - now.getTime()) / 60_000;
}

/**
 * True when the slot is strictly more than 48 hours ahead of `now`.
 * Used as the client-side half of the GAP-002 eligibility check.
 */
export function isBeforeAutoApproveCutoff(
  slot: VisitSlot,
  now: Date = new Date(),
): boolean {
  return slotMinutesFromNow(slot, now) > AUTO_APPROVE_CUTOFF_MINUTES;
}

/**
 * True when the slot should render the green auto-approve badge:
 *
 *   - server said `eligibleForAutoApprove`
 *   - slot is still strictly more than 48h ahead
 *   - slot is still `available`
 *
 * All three must hold — any one of them missing downgrades the badge to
 * amber (or disables the row if `available` is false).
 */
export function isAutoApproveEligible(
  slot: VisitSlot,
  now: Date = new Date(),
): boolean {
  return (
    slot.available &&
    slot.eligibleForAutoApprove &&
    isBeforeAutoApproveCutoff(slot, now)
  );
}

/**
 * Slot presentation tag. The slot-picker renders one badge per row:
 *
 * | Tag              | Meaning                                         | UI     |
 * |------------------|-------------------------------------------------|--------|
 * | `auto-approve`   | GAP-002 green path — book instantly             | green  |
 * | `approval-req`   | Bookable, but needs DRS approval (<48h or flagged) | amber |
 * | `full`           | Capacity exhausted — disabled                   | muted  |
 * | `unavailable`    | Closed slot / holiday / maintenance — disabled  | muted  |
 */
export type SlotAvailabilityTag =
  | "auto-approve"
  | "approval-req"
  | "full"
  | "unavailable";

/**
 * Single place to compute the badge tag — keeps the slot-picker JSX
 * declarative and keeps the test surface small.
 *
 * Ordering matters:
 *   1. If the slot is not `available`, render `unavailable` regardless
 *      of capacity (server may mark a whole day closed).
 *   2. If capacity is exhausted, render `full`.
 *   3. Otherwise fall through to auto-approve vs approval-required.
 */
export function describeSlotAvailability(
  slot: VisitSlot,
  now: Date = new Date(),
): SlotAvailabilityTag {
  if (!slot.available) return "unavailable";
  if (slot.capacityRemaining <= 0) return "full";
  return isAutoApproveEligible(slot, now) ? "auto-approve" : "approval-req";
}

/**
 * True when the slot can be selected in the picker UI. Disables rows
 * whose availability tag is `full` or `unavailable`. All other tags are
 * clickable — including `approval-req`, which the user can still book
 * (the server will mark it for approval instead of auto-approving).
 */
export function isSlotSelectable(slot: VisitSlot, now: Date = new Date()): boolean {
  const tag = describeSlotAvailability(slot, now);
  return tag === "auto-approve" || tag === "approval-req";
}
