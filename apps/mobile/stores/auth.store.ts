import { create } from "zustand";
import * as SecureStore from "expo-secure-store";
import { setTelemetryUser } from "@/lib/telemetry";

/**
 * Keys used in SecureStore. Access tokens are in-memory only — only the
 * refresh token + user metadata are persisted so we can rehydrate the
 * session on cold start.
 */
const KEY_REFRESH = "vp.auth.refresh";
const KEY_USER = "vp.auth.userId";
const KEY_EXPIRES_AT = "vp.auth.expiresAt";
const KEY_MFA_ENROLLED = "vp.auth.mfaEnrolled";
const KEY_BIOMETRIC_ENABLED = "vp.auth.biometricEnabled";
/** @deprecated Access tokens must live in memory only — retained for backward-compat cleanup. */
const LEGACY_ACCESS = "vp.auth.token";

type AuthState = {
  /** Short-lived access token. Held in memory only — never persisted. */
  token: string | null;
  /** Refresh token persisted in SecureStore. */
  refreshToken: string | null;
  /** Internal user ID (Entra `oid`) — NOT email or display name. */
  userId: string | null;
  /** Epoch ms at which the current access token expires. */
  expiresAt: number | null;
  /** True once the user has completed MFA enrolment at least once. */
  mfaEnrolled: boolean;
  /** Whether the user has opted into biometric unlock on this device. */
  biometricEnabled: boolean;
  /** `true` once `hydrate()` has finished — guards navigation from flashing on boot. */
  hydrated: boolean;
  /**
   * Epoch ms when the app was last backgrounded. Drives the biometric
   * re-prompt after `BIOMETRIC_GRACE_MS`. Not persisted.
   */
  backgroundedAt: number | null;
  /**
   * Set when the API returns a step-up MFA challenge (response `mfa_required`).
   * Routes the UI to SCR-092. Cleared once the user completes the OTP flow.
   */
  pendingMfaChallenge: {
    sessionId: string;
    method: "authenticator" | "sms" | "email";
    expiresAt: number;
  } | null;

  hydrate: () => Promise<void>;
  setSession: (args: {
    token: string;
    refreshToken: string;
    userId: string;
    expiresAt: number;
  }) => Promise<void>;
  setAccessToken: (token: string | null, expiresAt: number | null) => void;
  setMfaEnrolled: (enrolled: boolean) => Promise<void>;
  setBiometricEnabled: (enabled: boolean) => Promise<void>;
  markBackgrounded: () => void;
  clearBackgrounded: () => void;
  setPendingMfaChallenge: (challenge: AuthState["pendingMfaChallenge"]) => void;
  clear: () => Promise<void>;
};

/**
 * Central auth state. Components select the narrowest slice they need —
 * never subscribe to the whole store with a bare `useAuth()` call.
 */
export const useAuth = create<AuthState>((set) => ({
  token: null,
  refreshToken: null,
  userId: null,
  expiresAt: null,
  mfaEnrolled: false,
  biometricEnabled: false,
  hydrated: false,
  backgroundedAt: null,
  pendingMfaChallenge: null,

  async hydrate() {
    // Legacy migration: drop any persisted access token from an older build.
    await SecureStore.deleteItemAsync(LEGACY_ACCESS).catch(() => undefined);

    const [refreshToken, userId, expiresAtRaw, mfaFlag, bioFlag] = await Promise.all([
      SecureStore.getItemAsync(KEY_REFRESH),
      SecureStore.getItemAsync(KEY_USER),
      SecureStore.getItemAsync(KEY_EXPIRES_AT),
      SecureStore.getItemAsync(KEY_MFA_ENROLLED),
      SecureStore.getItemAsync(KEY_BIOMETRIC_ENABLED),
    ]);
    setTelemetryUser(userId);
    const expiresAt = expiresAtRaw ? Number.parseInt(expiresAtRaw, 10) : null;
    set({
      refreshToken,
      userId,
      expiresAt: Number.isFinite(expiresAt) ? expiresAt : null,
      mfaEnrolled: mfaFlag === "1",
      biometricEnabled: bioFlag === "1",
      hydrated: true,
    });
  },

  async setSession({ token, refreshToken, userId, expiresAt }) {
    await Promise.all([
      SecureStore.setItemAsync(KEY_REFRESH, refreshToken, {
        keychainAccessible: SecureStore.AFTER_FIRST_UNLOCK_THIS_DEVICE_ONLY,
      }),
      SecureStore.setItemAsync(KEY_USER, userId),
      SecureStore.setItemAsync(KEY_EXPIRES_AT, String(expiresAt)),
    ]);
    setTelemetryUser(userId);
    set({ token, refreshToken, userId, expiresAt, pendingMfaChallenge: null });
  },

  setAccessToken(token, expiresAt) {
    set({ token, expiresAt });
    if (expiresAt !== null) {
      void SecureStore.setItemAsync(KEY_EXPIRES_AT, String(expiresAt)).catch(() => undefined);
    }
  },

  async setMfaEnrolled(enrolled) {
    await SecureStore.setItemAsync(KEY_MFA_ENROLLED, enrolled ? "1" : "0");
    set({ mfaEnrolled: enrolled });
  },

  async setBiometricEnabled(enabled) {
    await SecureStore.setItemAsync(KEY_BIOMETRIC_ENABLED, enabled ? "1" : "0");
    set({ biometricEnabled: enabled });
  },

  markBackgrounded() {
    set({ backgroundedAt: Date.now() });
  },

  clearBackgrounded() {
    set({ backgroundedAt: null });
  },

  setPendingMfaChallenge(challenge) {
    set({ pendingMfaChallenge: challenge });
  },

  async clear() {
    await Promise.all([
      SecureStore.deleteItemAsync(KEY_REFRESH),
      SecureStore.deleteItemAsync(KEY_USER),
      SecureStore.deleteItemAsync(KEY_EXPIRES_AT),
      // Intentionally keep MFA / biometric flags — device preferences survive sign-out.
    ]);
    setTelemetryUser(null);
    set({
      token: null,
      refreshToken: null,
      userId: null,
      expiresAt: null,
      pendingMfaChallenge: null,
      backgroundedAt: null,
    });
  },
}));

/** Read the current access token synchronously — used by the API client. */
export function getCurrentAccessToken(): string | null {
  return useAuth.getState().token;
}

/** Read the current refresh token synchronously — used by the refresh interceptor. */
export function getCurrentRefreshToken(): string | null {
  return useAuth.getState().refreshToken;
}
