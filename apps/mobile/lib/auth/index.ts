/**
 * Barrel export for the auth module. Feature code imports from `@/lib/auth`
 * rather than the individual files.
 */
export {
  getAuthConfig,
  signIn,
  refresh,
  signOut,
} from "./auth-client";
export type { AuthConfig, AuthSessionTokens } from "./auth-client";

export { RefreshManager, refreshManager } from "./refresh-manager";

export {
  BIOMETRIC_GRACE_MS,
  isBiometricAvailable,
  requireBiometric,
} from "./biometric";
export type { BiometricResult } from "./biometric";
