/**
 * Single-flight refresh manager.
 *
 * When a burst of requests all receive 401 at the same time we must NOT fire
 * one refresh per request — that both wastes tokens (each refresh rotates the
 * refresh_token on Entra) and creates a race where an older refresh_token
 * invalidates the newer one, logging the user out.
 *
 * The manager guarantees exactly one in-flight refresh at a time. Concurrent
 * callers await the same promise. If the refresh succeeds, every caller
 * receives the same new access token; if it fails with `REFRESH_INVALID`,
 * every caller signs out.
 */

import { refresh as refreshTokens, type AuthSessionTokens } from "./auth-client";
import { addBreadcrumb } from "@/lib/telemetry";

type RefreshResult =
  | { ok: true; tokens: AuthSessionTokens }
  | { ok: false; kind: "invalid" | "transient"; error: Error };

type RefreshFn = (refreshToken: string) => Promise<AuthSessionTokens>;

export class RefreshManager {
  private inFlight: Promise<RefreshResult> | null = null;
  private readonly doRefresh: RefreshFn;

  constructor(doRefresh: RefreshFn = refreshTokens) {
    this.doRefresh = doRefresh;
  }

  /**
   * Kick off (or join) a refresh. Resolves to the shared outcome for every
   * caller. The manager clears its in-flight handle once settled so the next
   * 401 after a stale token starts a new cycle.
   */
  async refresh(refreshToken: string): Promise<RefreshResult> {
    if (this.inFlight) {
      addBreadcrumb("auth", "refresh.join");
      return this.inFlight;
    }
    addBreadcrumb("auth", "refresh.start");
    this.inFlight = this.runOnce(refreshToken).finally(() => {
      this.inFlight = null;
    });
    return this.inFlight;
  }

  private async runOnce(refreshToken: string): Promise<RefreshResult> {
    try {
      const tokens = await this.doRefresh(refreshToken);
      addBreadcrumb("auth", "refresh.ok");
      return { ok: true, tokens };
    } catch (err) {
      const error = err instanceof Error ? err : new Error(String(err));
      if (error.message === "REFRESH_INVALID") {
        addBreadcrumb("auth", "refresh.invalid");
        return { ok: false, kind: "invalid", error };
      }
      addBreadcrumb("auth", "refresh.transient", { message: error.message });
      return { ok: false, kind: "transient", error };
    }
  }

  /** Test hook — surfaces whether a refresh is currently in flight. */
  isRefreshing(): boolean {
    return this.inFlight !== null;
  }
}

/** Process-wide instance used by the API client. */
export const refreshManager = new RefreshManager();
