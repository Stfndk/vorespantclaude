/**
 * Pure helpers for the 6-digit OTP entry screen (SCR-092).
 *
 * Kept in `lib/auth` rather than inline in the screen so they can be unit-
 * tested without React Native. The OTP flow has edge cases — paste of a full
 * code, backspace across fields, non-digit rejection — that are easier to
 * exercise as plain functions.
 */

export const OTP_LENGTH = 6;

/** Build a fresh empty OTP array, always exactly {@link OTP_LENGTH} slots. */
export function emptyOtp(): string[] {
  return Array.from({ length: OTP_LENGTH }, () => "");
}

/**
 * Apply a single keystroke at a given slot index.
 *
 * @param current  Current OTP slots.
 * @param index    Slot that received the keystroke.
 * @param input    Raw input — may be empty string (delete), a single digit,
 *                 or a pasted run of digits (we spread across slots).
 * @returns        `{ next, focus }` — the new slot array and the index that
 *                 should receive focus after the keystroke.
 */
export function applyKey(
  current: string[],
  index: number,
  input: string,
): { next: string[]; focus: number } {
  const next = [...current];
  // Backspace / clear.
  if (input === "") {
    next[index] = "";
    return { next, focus: Math.max(0, index - 1) };
  }
  // Reject any non-digit characters; strip paste of formatted codes.
  const digits = input.replace(/\D/g, "");
  if (digits.length === 0) return { next, focus: index };

  // Spread across slots (handles paste).
  let cursor = index;
  for (const ch of digits) {
    if (cursor >= OTP_LENGTH) break;
    next[cursor] = ch;
    cursor++;
  }
  return { next, focus: Math.min(cursor, OTP_LENGTH - 1) };
}

/** `true` if every slot holds a digit. */
export function isComplete(otp: string[]): boolean {
  return otp.length === OTP_LENGTH && otp.every((d) => /^\d$/.test(d));
}

/** Render as a 6-char string or "" if incomplete. */
export function joinOtp(otp: string[]): string {
  return isComplete(otp) ? otp.join("") : "";
}

/** Format a seconds count as `mm:ss` for the expiry timer. */
export function formatCountdown(totalSeconds: number): string {
  const s = Math.max(0, Math.floor(totalSeconds));
  const mm = String(Math.floor(s / 60)).padStart(2, "0");
  const ss = String(s % 60).padStart(2, "0");
  return `${mm}:${ss}`;
}
