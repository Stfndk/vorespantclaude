/**
 * Client-side telemetry for the Vores Pant mobile app.
 *
 * Mobile telemetry differs from web in two meaningful ways:
 * 1. **Offline-first.** Events must buffer locally and flush when connectivity
 *    returns — `@sentry/react-native` does this natively.
 * 2. **Native crashes.** Sentry captures JS *and* native crashes via the
 *    Expo plugin. Application Insights has no equivalent for RN, so
 *    structured logs are the only AI counterpart.
 *
 * Initialisation is one-shot and safe to call repeatedly. Re-entrant
 * calls are no-ops to keep hot-reload ergonomic.
 */

import Constants from "expo-constants";
import * as Sentry from "@sentry/react-native";

export type TelemetryConfig = {
  /** Sentry DSN for the mobile project — from KV → EAS secrets at build time. */
  sentryDsn?: string | undefined;
  /** Release identifier — typically the build number or Git SHA. */
  release?: string | undefined;
  /** Deployment environment name (dev | staging | production). */
  environment?: string | undefined;
};

/**
 * Initialise Sentry. Call from the root `_layout.tsx` before any navigation.
 * Safe to call multiple times — subsequent invocations are ignored.
 *
 * @param overrides Optional overrides; values default to `app.json → extra`
 *                  then to `EXPO_PUBLIC_*` environment variables.
 */
export function initTelemetry(overrides: TelemetryConfig = {}): void {
  if (initialised) return;

  const extra = (Constants.expoConfig?.extra ?? {}) as Record<string, string | undefined>;
  const dsn = overrides.sentryDsn ?? extra["sentryDsn"] ?? process.env["EXPO_PUBLIC_SENTRY_DSN"];
  const release =
    overrides.release ?? extra["release"] ?? Constants.expoConfig?.version ?? "local";
  const environment = overrides.environment ?? extra["environment"] ?? "dev";

  if (!dsn) {
    if (__DEV__) {
      // eslint-disable-next-line no-console
      console.info("[telemetry] No Sentry DSN configured — telemetry disabled.");
    }
    initialised = true;
    return;
  }

  Sentry.init({
    dsn,
    release,
    environment,
    enableNative: true,
    enableAutoSessionTracking: true,
    // Fewer breadcrumbs → smaller envelopes on metered networks.
    maxBreadcrumbs: 50,
    tracesSampleRate: environment === "production" ? 0.05 : 0.2,
    beforeSend: (event) => {
      // Strip PII from user context — email / phone must never leave the device.
      if (event.user) {
        delete event.user.email;
        delete event.user.ip_address;
      }
      return event;
    },
  });

  initialised = true;
}

/**
 * Attach a user context to all subsequent events. Called by the auth store on
 * login and cleared on logout. We deliberately send only the internal user ID
 * — not the email or name — per `architecture/decisions/ADR-007-pii.md`.
 */
export function setTelemetryUser(userId: string | null): void {
  if (userId) {
    Sentry.setUser({ id: userId });
  } else {
    Sentry.setUser(null);
  }
}

/**
 * Records an error with optional structured context.
 * Use from error boundaries and `Promise` rejection handlers.
 */
export function captureError(error: unknown, context: Record<string, unknown> = {}): void {
  if (__DEV__) {
    // eslint-disable-next-line no-console
    console.warn("[telemetry] capture", error, context);
  }
  Sentry.captureException(error, { extra: context });
}

/**
 * Records a breadcrumb attached to the next error Sentry observes.
 * Keep messages short and structured — breadcrumbs are rate-limited on the wire.
 */
export function addBreadcrumb(
  category: "navigation" | "network" | "ui" | "auth" | "lifecycle",
  message: string,
  data?: Record<string, unknown>,
): void {
  Sentry.addBreadcrumb({
    category,
    message,
    level: "info",
    data: data ?? undefined,
  });
}

/**
 * Higher-order component that wraps the root with Sentry's native error boundary.
 * Re-exported so call sites only need to import from `@/lib/telemetry`.
 */
export const wrapWithTelemetry = Sentry.wrap;

// ----- internals -------------------------------------------------------------

let initialised = false;
