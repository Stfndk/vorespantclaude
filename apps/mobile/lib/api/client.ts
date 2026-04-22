import Constants from "expo-constants";
import * as Crypto from "expo-crypto";
import {
  getCurrentAccessToken,
  getCurrentRefreshToken,
  useAuth,
} from "@/stores/auth.store";
import { addBreadcrumb } from "@/lib/telemetry";
import { refreshManager } from "@/lib/auth/refresh-manager";

const BASE: string =
  (Constants.expoConfig?.extra?.["apiBaseUrl"] as string | undefined) ??
  "http://localhost:5080";

export type ApiRequestInit = RequestInit & {
  /** If true, skip the `Authorization` header (used by the token exchange). */
  skipAuth?: boolean;
  /**
   * If true, the response body is returned raw (as `Blob`). Used for large
   * binary assets like signatures and kiosk receipt images.
   */
  raw?: boolean;
  /**
   * Internal flag set by the refresh retry path to avoid infinite loops.
   * Do not set this directly from feature code.
   */
  __isRetry?: boolean;
};

/**
 * Problem-details error thrown by {@link api} when a request comes back
 * with a non-2xx status. Captures the status code, title, and correlation ID
 * so callers can map to user-facing errors without re-parsing the body.
 *
 * @see https://www.rfc-editor.org/rfc/rfc7807
 */
export class ApiError extends Error {
  readonly status: number;
  readonly title: string;
  readonly correlationId: string;
  readonly detail?: string;
  readonly errors?: Record<string, string[]>;

  constructor(init: {
    status: number;
    title: string;
    correlationId: string;
    detail?: string;
    errors?: Record<string, string[]>;
  }) {
    super(`${init.status} ${init.title}`);
    this.name = "ApiError";
    this.status = init.status;
    this.title = init.title;
    this.correlationId = init.correlationId;
    if (init.detail !== undefined) this.detail = init.detail;
    if (init.errors !== undefined) this.errors = init.errors;
  }
}

/**
 * Fetch wrapper for the Vores Pant API.
 *
 * - Attaches the current bearer token (from the Zustand auth store) unless
 *   `skipAuth` is set. Access tokens live in memory only — never SecureStore.
 * - Generates a W3C-traceparent-ish correlation ID and sends it as
 *   `x-correlation-id` so server logs can be joined with client Sentry events.
 * - Parses RFC 7807 problem responses on failure and throws {@link ApiError}.
 * - On `401 Unauthorized`, transparently refreshes the access token via
 *   {@link refreshManager} (single-flight) and retries the request exactly
 *   once. If the refresh token has been revoked, the store is cleared and
 *   the original 401 is thrown so the navigation guard redirects to login.
 *
 * @param path    Path relative to the API base URL (e.g. `/api/v1/today`).
 * @param init    Standard `RequestInit` extended with `skipAuth` / `raw`.
 * @returns       Parsed JSON body as `T` — or a `Blob` if `raw` is true.
 * @throws        {@link ApiError} for non-2xx responses.
 */
export async function api<T = unknown>(
  path: string,
  init: ApiRequestInit = {},
): Promise<T> {
  const headers = new Headers(init.headers ?? {});
  const correlationId = Crypto.randomUUID();
  headers.set("accept", init.raw ? "*/*" : "application/json");
  headers.set("x-correlation-id", correlationId);

  if (!init.skipAuth) {
    const token = getCurrentAccessToken();
    if (token) headers.set("authorization", `Bearer ${token}`);
  }

  addBreadcrumb("network", `→ ${init.method ?? "GET"} ${path}`, { correlationId });

  let res: Response;
  try {
    res = await fetch(`${BASE}${path}`, { ...init, headers });
  } catch (err) {
    addBreadcrumb("network", `× ${init.method ?? "GET"} ${path}`, {
      correlationId,
      error: String(err),
    });
    throw err;
  }

  // 401 handler — attempt a single-flight refresh, then replay once.
  if (res.status === 401 && !init.skipAuth && !init.__isRetry) {
    const refreshToken = getCurrentRefreshToken();
    if (refreshToken) {
      const outcome = await refreshManager.refresh(refreshToken);
      if (outcome.ok) {
        await useAuth.getState().setSession({
          token: outcome.tokens.accessToken,
          refreshToken: outcome.tokens.refreshToken,
          userId: outcome.tokens.userId,
          expiresAt: outcome.tokens.expiresAt,
        });
        addBreadcrumb("auth", `retry after refresh ${path}`);
        return api<T>(path, { ...init, __isRetry: true });
      }
      if (outcome.kind === "invalid") {
        // Refresh token revoked → sign out. Navigation guard sees the cleared
        // store and pushes the user back to /(auth)/login.
        await useAuth.getState().clear();
      }
      // For transient refresh failures we fall through and throw the original 401.
    }
  }

  if (!res.ok) {
    const problem = await parseProblem(res);
    addBreadcrumb("network", `← ${res.status} ${path}`, { correlationId, problem });
    throw new ApiError({ ...problem, correlationId });
  }

  addBreadcrumb("network", `← ${res.status} ${path}`, { correlationId });
  if (init.raw) return (await res.blob()) as unknown as T;
  return (await res.json()) as T;
}

async function parseProblem(
  res: Response,
): Promise<{ status: number; title: string; detail?: string; errors?: Record<string, string[]> }> {
  try {
    const body = (await res.json()) as {
      title?: string;
      detail?: string;
      errors?: Record<string, string[]>;
    };
    const out: {
      status: number;
      title: string;
      detail?: string;
      errors?: Record<string, string[]>;
    } = {
      status: res.status,
      title: body.title ?? res.statusText ?? `HTTP ${res.status}`,
    };
    if (body.detail !== undefined) out.detail = body.detail;
    if (body.errors !== undefined) out.errors = body.errors;
    return out;
  } catch {
    return { status: res.status, title: res.statusText || `HTTP ${res.status}` };
  }
}
