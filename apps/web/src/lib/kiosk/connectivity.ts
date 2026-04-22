"use client";

import type { ConnectivityProbe } from "@/types/kiosk";

/**
 * Kiosk connectivity detector — small, well-tested state machine that
 * owns two questions the SCR-110/111 surface keeps asking:
 *
 *   1. "Is the tablet currently online?"
 *   2. "How long has it been offline?"
 *
 * The detector fires an HTTP probe against the kiosk proxy every
 * {@link DEFAULT_PROBE_INTERVAL_MS} and accumulates a rolling state
 * tracking the last successful probe and the current "offline since"
 * timestamp. Consumers wire it up via {@link createConnectivityDetector}
 * and observe state through a subscribe callback.
 *
 * The detector is deliberately UI-free — no React, no DOM — so the
 * logic can be unit-tested with a fake timer and a mocked fetch.
 * `src/components/kiosk/ConnectivityBanner.tsx` adapts it to a React
 * subscription via `useSyncExternalStore`.
 *
 * @remarks
 * Why not `navigator.onLine`? Because it only reflects link-layer
 * reachability — a kiosk can have full Wi-Fi while the backend or
 * Next.js proxy is down, in which case the tablet should still show
 * the orange SCR-111 banner. A real round-trip probe is the only
 * honest answer.
 */

/** Probe cadence. GAP-008 says "offline within 30 s", so 30 s is it. */
export const DEFAULT_PROBE_INTERVAL_MS = 30_000;

/** How long a single probe is allowed to stall before it's counted as a miss. */
export const DEFAULT_PROBE_TIMEOUT_MS = 8_000;

export type ConnectivityStatus = "online" | "offline" | "unknown";

export interface ConnectivityState {
  status: ConnectivityStatus;
  /**
   * When the detector first lost contact. Null while online or on
   * first boot before the first probe has fired.
   */
  offlineSince: Date | null;
  /** Last time any probe succeeded. Null while we've never been online. */
  lastOnline: Date | null;
  /** The raw details of the most recent probe, useful for debug surfaces. */
  lastProbe: ConnectivityProbe | null;
}

export interface ConnectivityDetector {
  /** Current state — same object reference until a subscriber sees a change. */
  getState: () => ConnectivityState;
  /** Add a listener. Returns an unsubscribe fn. */
  subscribe: (listener: (state: ConnectivityState) => void) => () => void;
  /** Fire a probe immediately (outside the regular cadence). */
  probeNow: () => Promise<void>;
  /** Tear down the internal interval. Call on unmount. */
  stop: () => void;
}

export interface ConnectivityOptions {
  /**
   * Function that performs one probe. Defaults to a `fetch(pingUrl)` with
   * an `AbortController` timeout. Override in tests.
   */
  probe?: () => Promise<Response>;
  /** How often to probe, in ms. Default 30 000. */
  intervalMs?: number;
  /** How long a single probe has before it's aborted, in ms. Default 8 000. */
  timeoutMs?: number;
  /** URL hit by the default probe implementation. Default `/api/proxy/kiosk/ping`. */
  pingUrl?: string;
  /** Clock override for deterministic tests. */
  now?: () => Date;
  /** Timer functions — override to `vi.useFakeTimers` shims in tests. */
  setInterval?: typeof globalThis.setInterval;
  clearInterval?: typeof globalThis.clearInterval;
}

/**
 * Compute the elapsed time between `offlineSince` and `now`, formatted
 * as a Danish string like `"4 min 12 s"` or `"27 s"`. Returns an empty
 * string when no offline timestamp is set (pure, so the UI can call
 * it every render without guarding).
 */
export function formatOfflineDuration(
  offlineSince: Date | null,
  now: Date = new Date(),
): string {
  if (!offlineSince) return "";
  const ms = now.getTime() - offlineSince.getTime();
  if (!Number.isFinite(ms) || ms < 0) return "";
  const totalSec = Math.floor(ms / 1000);
  const minutes = Math.floor(totalSec / 60);
  const seconds = totalSec % 60;
  if (minutes === 0) return `${seconds} s`;
  return `${minutes} min ${seconds.toString().padStart(2, "0")} s`;
}

/**
 * Compute the age of a cached kiosk payload as a Danish "Ældre data" phrase
 * rounded to the nearest minute — matches the SCR-111 stale-pill spec.
 *
 * Uses the Europe/Copenhagen clock via `Intl.DateTimeFormat` because the
 * kiosk's physical location is always in Denmark and stale-pills read
 * "Ældre data · 11:42", not a UTC timestamp.
 */
export function formatStalePillTime(
  generatedUtc: string,
  now: Date = new Date(),
): string {
  const generated = new Date(generatedUtc);
  if (!Number.isFinite(generated.getTime())) return "Ældre data";
  const diffMinutes = Math.max(
    0,
    Math.floor((now.getTime() - generated.getTime()) / 60_000),
  );
  if (diffMinutes === 0) return "Ældre data · netop nu";
  const hh = new Intl.DateTimeFormat("da-DK", {
    timeZone: "Europe/Copenhagen",
    hour: "2-digit",
    minute: "2-digit",
  }).format(generated);
  return `Ældre data · ${hh}`;
}

/** Default probe: `fetch(pingUrl)` with an abort-on-timeout. */
function defaultProbeFactory(
  pingUrl: string,
  timeoutMs: number,
): () => Promise<Response> {
  return async () => {
    const controller = new AbortController();
    const timer = setTimeout(() => controller.abort(), timeoutMs);
    try {
      return await fetch(pingUrl, {
        method: "GET",
        cache: "no-store",
        signal: controller.signal,
      });
    } finally {
      clearTimeout(timer);
    }
  };
}

/**
 * Create a connectivity detector. Starts probing immediately so the
 * first status update lands within ~100 ms of mount; subsequent probes
 * fire on the configured interval.
 *
 * Callers must call {@link ConnectivityDetector.stop} on teardown,
 * otherwise the interval leaks.
 */
export function createConnectivityDetector(
  opts: ConnectivityOptions = {},
): ConnectivityDetector {
  const intervalMs = opts.intervalMs ?? DEFAULT_PROBE_INTERVAL_MS;
  const timeoutMs = opts.timeoutMs ?? DEFAULT_PROBE_TIMEOUT_MS;
  const pingUrl = opts.pingUrl ?? "/api/proxy/kiosk/ping";
  const now = opts.now ?? (() => new Date());
  const setIntervalFn = opts.setInterval ?? globalThis.setInterval;
  const clearIntervalFn = opts.clearInterval ?? globalThis.clearInterval;
  const probe =
    opts.probe ?? defaultProbeFactory(pingUrl, timeoutMs);

  let state: ConnectivityState = {
    status: "unknown",
    offlineSince: null,
    lastOnline: null,
    lastProbe: null,
  };
  const listeners = new Set<(s: ConnectivityState) => void>();

  function emit(): void {
    for (const l of listeners) l(state);
  }

  function recordOnline(probeResult: ConnectivityProbe): void {
    state = {
      status: "online",
      offlineSince: null,
      lastOnline: now(),
      lastProbe: probeResult,
    };
    emit();
  }

  function recordOffline(probeResult: ConnectivityProbe): void {
    // Preserve the first-offline timestamp so the banner's "4 min 12 s"
    // clock keeps climbing even as follow-up probes miss.
    const offlineSince = state.offlineSince ?? now();
    state = {
      ...state,
      status: "offline",
      offlineSince,
      lastProbe: probeResult,
    };
    emit();
  }

  async function doProbe(): Promise<void> {
    const started = now();
    try {
      const res = await probe();
      const elapsed = now().getTime() - started.getTime();
      const probeResult: ConnectivityProbe = {
        firedUtc: started.toISOString(),
        online: res.ok,
        durationMs: elapsed,
      };
      if (res.ok) recordOnline(probeResult);
      else recordOffline(probeResult);
    } catch {
      const probeResult: ConnectivityProbe = {
        firedUtc: started.toISOString(),
        online: false,
        durationMs: -1,
      };
      recordOffline(probeResult);
    }
  }

  const timer = setIntervalFn(doProbe, intervalMs);
  // Kick off immediately — don't make the user wait `intervalMs` for
  // the first reading.
  void doProbe();

  return {
    getState: () => state,
    subscribe: (listener) => {
      listeners.add(listener);
      return () => listeners.delete(listener);
    },
    probeNow: doProbe,
    stop: () => clearIntervalFn(timer),
  };
}
