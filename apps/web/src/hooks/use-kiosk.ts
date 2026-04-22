"use client";

import { useQuery } from "@tanstack/react-query";
import { useEffect, useRef, useState, useSyncExternalStore } from "react";
import { fetchKioskDashboard } from "@/lib/kiosk/kiosk-api";
import {
  createConnectivityDetector,
  type ConnectivityDetector,
  type ConnectivityState,
} from "@/lib/kiosk/connectivity";
import { readKioskCache, writeKioskCache } from "@/lib/kiosk/kiosk-cache";
import { readKioskToken } from "@/lib/kiosk/kiosk-auth";
import type { KioskDashboard } from "@/types/kiosk";

/**
 * React hooks for the kiosk surface (SCR-110 + SCR-111).
 *
 * Three things live here:
 *   - {@link useKioskDashboard} — React Query hook that polls every 30s,
 *     falls back to last-known-state on error, and writes every fresh
 *     response to the local cache.
 *   - {@link useConnectivity} — subscribes to the module-level
 *     connectivity detector via `useSyncExternalStore`. Exposes the
 *     live `ConnectivityState` for banner rendering.
 *   - A tiny module cache so a remount (e.g. React Strict Mode double
 *     render in dev) doesn't spin up two detectors or two intervals.
 *
 * The kiosk page reads both and composes the UI: when
 * `connectivity.status === "offline"` it flips to the SCR-111 layout
 * using the last-good dashboard from the React Query cache plus a
 * banner showing the elapsed offline time.
 */

const STALE_TIME_MS = 30_000;

/**
 * React Query hook that drives the kiosk dashboard fetch.
 *
 * Defaults:
 *   - Refetch every 30 s (`refetchInterval`).
 *   - Refetch on window focus so a wake-from-sleep doesn't leave the
 *     tablet on a stale page.
 *   - Fall back to the `localStorage` last-known-state via
 *     `placeholderData` so a cold mount shows something immediately.
 *
 * The hook does not itself render the offline banner — that's the
 * connectivity detector's job. A failed fetch simply means React Query
 * keeps the previous data on screen; the orange SCR-111 banner appears
 * when the detector's probe misses, not when this hook errors.
 *
 * @param storeId the store slug from the route param.
 */
export function useKioskDashboard(storeId: string | undefined) {
  const query = useQuery<KioskDashboard>({
    queryKey: ["kiosk", "dashboard", storeId],
    enabled: Boolean(storeId),
    staleTime: STALE_TIME_MS,
    refetchInterval: STALE_TIME_MS,
    refetchOnWindowFocus: true,
    retry: 1,
    placeholderData: () => {
      if (!storeId) return undefined;
      return readKioskCache(storeId) ?? undefined;
    },
    queryFn: async () => {
      if (!storeId) throw new Error("kiosk-no-store-id");
      const token = readKioskToken();
      if (!token) throw new Error("kiosk-no-token");
      const dashboard = await fetchKioskDashboard(storeId, token.token);
      writeKioskCache(dashboard);
      return dashboard;
    },
  });

  return query;
}

/* ----- connectivity detector singleton ----------------------------------- */

let detectorRef: ConnectivityDetector | null = null;
let detectorRefCount = 0;

function acquireDetector(): ConnectivityDetector {
  if (!detectorRef) {
    detectorRef = createConnectivityDetector();
  }
  detectorRefCount += 1;
  return detectorRef;
}

function releaseDetector(): void {
  detectorRefCount = Math.max(0, detectorRefCount - 1);
  if (detectorRefCount === 0 && detectorRef) {
    detectorRef.stop();
    detectorRef = null;
  }
}

/**
 * Subscribe the calling component to the kiosk connectivity detector.
 * Uses `useSyncExternalStore` so the render is consistent with the
 * detector's latest state at the time the component reads.
 *
 * Multiple components calling this hook share a single detector (and
 * a single interval) via ref-counting; the detector is torn down only
 * when the last subscriber unmounts.
 */
export function useConnectivity(): ConnectivityState {
  const detectorHandleRef = useRef<ConnectivityDetector | null>(null);
  if (!detectorHandleRef.current) {
    detectorHandleRef.current = acquireDetector();
  }
  useEffect(() => () => releaseDetector(), []);

  const getSnapshot = (): ConnectivityState =>
    detectorHandleRef.current!.getState();

  const subscribe = (cb: () => void): (() => void) => {
    return detectorHandleRef.current!.subscribe(cb);
  };

  // useSyncExternalStore needs a stable snapshot; the detector's getState
  // returns the same object reference until something changes, so it's
  // safe to pass directly.
  return useSyncExternalStore(
    subscribe,
    getSnapshot,
    // SSR snapshot — `unknown` until the client mounts.
    () => ({
      status: "unknown",
      offlineSince: null,
      lastOnline: null,
      lastProbe: null,
    }),
  );
}

/**
 * Wall-clock hook that re-renders every second so the banner's
 * "Offline 4 min 12 s" counter updates. Scoped to the kiosk surface
 * — nothing else in the app ticks this often, so the component that
 * needs the counter opts in explicitly.
 */
export function useKioskClock(): Date {
  const [now, setNow] = useState(() => new Date());
  useEffect(() => {
    const id = setInterval(() => setNow(new Date()), 1000);
    return () => clearInterval(id);
  }, []);
  return now;
}
