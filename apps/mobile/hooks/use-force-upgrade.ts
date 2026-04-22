/**
 * Force-upgrade gate (COMP-001 TASK-006).
 *
 * On cold start the app asks the API whether the installed build is still
 * supported. The API returns three semver-ish version strings:
 *
 *   ```json
 *   {
 *     "minimum":    "0.3.0",
 *     "recommended":"0.4.2",
 *     "storeUrl":   "https://apps.apple.com/..."
 *   }
 *   ```
 *
 * * `current < minimum`    → hard block with SCR-102 "upgrade required".
 * * `minimum ≤ current <`
 *   `recommended`          → soft nudge (returned to the caller so the Today
 *                            screen can show a dismissible banner).
 * * `current ≥ recommended`→ all clear.
 *
 * Network failures are treated as **pass** — we never lock a user out because
 * the version-check endpoint is down. A Sentry breadcrumb is left behind so
 * we can spot reachability issues after the fact.
 *
 * The hook intentionally lives in `hooks/` rather than `lib/features/` so it
 * can be imported from the root layout without pulling in feature-level code.
 */

import Constants from "expo-constants";
import { Platform } from "react-native";
import { useEffect, useState } from "react";
import { api, ApiError } from "@/lib/api/client";
import { addBreadcrumb } from "@/lib/telemetry";

export type UpgradeStatus = "ok" | "recommended" | "required";

export interface UpgradeVerdict {
  readonly status: UpgradeStatus;
  readonly currentVersion: string;
  readonly minimumVersion: string | null;
  readonly recommendedVersion: string | null;
  readonly storeUrl: string | null;
}

interface VersionCheckResponse {
  readonly minimum: string;
  readonly recommended: string;
  readonly storeUrl: string;
}

/**
 * Read the installed app version from `expo-constants`. Falls back to
 * `0.0.0` so we never produce NaN when parsing — a 0.0.0 build will always
 * be flagged as `required` so the developer sees the gate immediately.
 */
export function currentAppVersion(): string {
  return (Constants.expoConfig?.version as string | undefined) ?? "0.0.0";
}

/**
 * Parse a dotted semver-ish string into an array of numeric segments.
 * Non-numeric parts (pre-release / build metadata) are stripped — we only
 * compare the `major.minor.patch` triple.
 *
 * `"1.2.3-rc.1"` → `[1, 2, 3]`
 * `"0.1"`        → `[0, 1, 0]`
 */
export function parseVersion(raw: string): [number, number, number] {
  const cleaned = raw.split("-")[0] ?? "0.0.0";
  const parts = cleaned.split(".").map((p) => {
    const n = Number.parseInt(p, 10);
    return Number.isFinite(n) ? n : 0;
  });
  return [parts[0] ?? 0, parts[1] ?? 0, parts[2] ?? 0];
}

/**
 * Returns negative / zero / positive when `a` is older / equal / newer than `b`.
 * Matches the signature of `Array.prototype.sort` comparators for easy reuse.
 */
export function compareVersions(a: string, b: string): number {
  const pa = parseVersion(a);
  const pb = parseVersion(b);
  for (let i = 0; i < 3; i++) {
    const av = pa[i] ?? 0;
    const bv = pb[i] ?? 0;
    if (av !== bv) return av - bv;
  }
  return 0;
}

/**
 * Derive an upgrade verdict from the installed version + the API response.
 *
 * Pulled out as a pure function so the unit tests don't need to mock `api`.
 */
export function verdictFromResponse(
  current: string,
  response: VersionCheckResponse | null,
): UpgradeVerdict {
  if (!response) {
    return {
      status: "ok",
      currentVersion: current,
      minimumVersion: null,
      recommendedVersion: null,
      storeUrl: null,
    };
  }
  const belowMin = compareVersions(current, response.minimum) < 0;
  const belowRec = compareVersions(current, response.recommended) < 0;
  const status: UpgradeStatus = belowMin ? "required" : belowRec ? "recommended" : "ok";
  return {
    status,
    currentVersion: current,
    minimumVersion: response.minimum,
    recommendedVersion: response.recommended,
    storeUrl: response.storeUrl,
  };
}

/**
 * React hook that performs the cold-start version check.
 *
 * Returns:
 * - `isChecking: true` until the first call resolves (or fails)
 * - `verdict: UpgradeVerdict | null` — `null` until the check completes
 *
 * @remarks
 * The hook fires exactly once per mount. It is meant to be consumed from
 * the root layout so the entire app can be gated behind the result. If a
 * future feature needs re-checks (e.g. on `AppState: active`) it should
 * live in its own hook rather than expanding this one.
 */
export function useForceUpgrade(): {
  readonly isChecking: boolean;
  readonly verdict: UpgradeVerdict | null;
} {
  const [state, setState] = useState<{
    isChecking: boolean;
    verdict: UpgradeVerdict | null;
  }>({ isChecking: true, verdict: null });

  useEffect(() => {
    let cancelled = false;
    const current = currentAppVersion();

    (async () => {
      try {
        const platform = Platform.OS === "ios" ? "ios" : "android";
        // skipAuth: the endpoint is intentionally public — cold-start runs
        // before the auth store hydrates, so we don't have a token yet.
        const res = await api<VersionCheckResponse>(
          `/api/v1/app/version-check?platform=${platform}&version=${encodeURIComponent(current)}`,
          { skipAuth: true },
        );
        if (cancelled) return;
        const verdict = verdictFromResponse(current, res);
        addBreadcrumb("upgrade", `verdict: ${verdict.status}`, {
          current,
          minimum: res.minimum,
          recommended: res.recommended,
        });
        setState({ isChecking: false, verdict });
      } catch (err) {
        if (cancelled) return;
        const reason = err instanceof ApiError ? `${err.status} ${err.title}` : String(err);
        addBreadcrumb("upgrade", "version-check failed — failing open", { reason });
        // Fail open: no verdict means the rest of the app proceeds normally.
        setState({
          isChecking: false,
          verdict: verdictFromResponse(current, null),
        });
      }
    })();

    return () => {
      cancelled = true;
    };
  }, []);

  return state;
}
