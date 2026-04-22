/**
 * Biometric unlock wrapper around `expo-local-authentication`.
 *
 * Use cases:
 * - **Resume-from-background unlock** — when the app has been backgrounded for
 *   more than `BIOMETRIC_GRACE_MS`, prompt for Face ID / fingerprint before
 *   revealing protected screens. Implemented in the tabs layout.
 * - **Step-up auth** — sensitive actions (quota override, disabling an alarm,
 *   signing a pickup) can call `requireBiometric(reason)` to gate the action
 *   behind a local-authentication prompt.
 *
 * This module does NOT touch tokens — it is purely a local presence check.
 * A successful biometric result does not produce credentials; it simply
 * returns `true`. The React Native auth-store remains the single source of
 * truth for what "logged-in" means.
 */

import * as LocalAuthentication from "expo-local-authentication";
import { addBreadcrumb } from "@/lib/telemetry";

/** Re-prompt threshold — 5 minutes. Matches the web portal's inactivity lock. */
export const BIOMETRIC_GRACE_MS = 5 * 60 * 1000;

export type BiometricResult =
  | { ok: true }
  | { ok: false; reason: "unavailable" | "not-enrolled" | "cancelled" | "failed" };

/** True if the device has a biometric sensor and at least one enrolled credential. */
export async function isBiometricAvailable(): Promise<boolean> {
  const [hasHardware, isEnrolled] = await Promise.all([
    LocalAuthentication.hasHardwareAsync(),
    LocalAuthentication.isEnrolledAsync(),
  ]);
  return hasHardware && isEnrolled;
}

/**
 * Prompt for biometric authentication.
 *
 * @param reason  User-facing copy shown in the system prompt. Danish by default.
 * @returns       `{ ok: true }` on success, otherwise a typed reason.
 */
export async function requireBiometric(
  reason = "Bekræft din identitet for at fortsætte",
): Promise<BiometricResult> {
  const hasHardware = await LocalAuthentication.hasHardwareAsync();
  if (!hasHardware) {
    addBreadcrumb("auth", "biometric.unavailable");
    return { ok: false, reason: "unavailable" };
  }
  const isEnrolled = await LocalAuthentication.isEnrolledAsync();
  if (!isEnrolled) {
    addBreadcrumb("auth", "biometric.not-enrolled");
    return { ok: false, reason: "not-enrolled" };
  }

  const result = await LocalAuthentication.authenticateAsync({
    promptMessage: reason,
    cancelLabel: "Annullér",
    disableDeviceFallback: false,
    // We allow device-passcode fallback so users without Face ID still pass.
  });

  if (result.success) {
    addBreadcrumb("auth", "biometric.ok");
    return { ok: true };
  }
  if ("error" in result && (result.error === "user_cancel" || result.error === "system_cancel")) {
    return { ok: false, reason: "cancelled" };
  }
  addBreadcrumb("auth", "biometric.failed", {
    error: "error" in result ? result.error : undefined,
  });
  return { ok: false, reason: "failed" };
}
