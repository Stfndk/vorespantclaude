/**
 * Client-side telemetry for the Vores Pant web app.
 *
 * The web stack is intentionally double-pronged:
 *   - Application Insights (auto-instrumented page views, AJAX deps, correlation
 *     with the backend traces via the distributed-tracing header propagation).
 *   - Sentry (server + browser error capture with source-mapped stack traces and
 *     release health — the thing the app team actually opens at 02:00 when a
 *     customer writes "website is broken").
 *
 * Both are lazy-loaded to keep the initial bundle small and to tolerate missing
 * env vars gracefully (local dev has none). Call `initTelemetry()` from the
 * top-level layout's `useEffect` on the client side.
 *
 * **Stub:** the concrete Sentry + App Insights SDKs are not yet installed — they
 * land in COMP-002 (web client implementation tasks). The init functions below
 * compile and no-op in dev, so any consumer can call them today without crashing.
 */

type TelemetryConfig = {
  /** Application Insights connection string — injected by the server env. */
  appInsightsConnectionString?: string;
  /** Sentry DSN — web project. */
  sentryDsn?: string;
  /** Release identifier — typically `GIT_SHA`. */
  release?: string;
  /** Deployment environment name (e.g. `"dev"`, `"staging"`, `"prod"`). */
  environment?: string;
};

/**
 * One-shot initialiser. Idempotent — safe to call on every client render.
 * Reads config from `NEXT_PUBLIC_*` env vars at call time so unit tests can stub.
 */
export function initTelemetry(overrides: TelemetryConfig = {}): void {
  if (typeof window === "undefined") {
    // SSR path — telemetry is initialised server-side elsewhere.
    return;
  }
  if (initialised) {
    return;
  }
  const config: TelemetryConfig = {
    appInsightsConnectionString:
      overrides.appInsightsConnectionString ??
      process.env.NEXT_PUBLIC_APPINSIGHTS_CONNECTION_STRING,
    sentryDsn: overrides.sentryDsn ?? process.env.NEXT_PUBLIC_SENTRY_DSN,
    release: overrides.release ?? process.env.NEXT_PUBLIC_RELEASE,
    environment: overrides.environment ?? process.env.NEXT_PUBLIC_ENVIRONMENT ?? "dev",
  };

  initSentry(config);
  initAppInsights(config);
  initialised = true;
}

/**
 * Records an error to both providers with a shared breadcrumb payload.
 * Call from top-level error boundaries and the global `window.onerror` handler.
 */
export function captureError(error: unknown, context: Record<string, unknown> = {}): void {
  // eslint-disable-next-line no-console
  console.error("[telemetry] capture", error, context);
  // TODO (COMP-002 TASK-N): forward to Sentry.captureException + AI trackException
}

// ----- internals -------------------------------------------------------------

let initialised = false;

function initSentry(cfg: TelemetryConfig): void {
  if (!cfg.sentryDsn) {
    return;
  }
  // TODO (COMP-002 TASK-N): dynamic import @sentry/nextjs and call Sentry.init.
  // Keeping this a stub for M1 so the telemetry surface is stable while the
  // SDK + source-map upload pipeline land in a later task.
}

function initAppInsights(cfg: TelemetryConfig): void {
  if (!cfg.appInsightsConnectionString) {
    return;
  }
  // TODO (COMP-002 TASK-N): dynamic import @microsoft/applicationinsights-web
  // and wire enableAutoRouteTracking + distributed-tracing correlation headers.
}
