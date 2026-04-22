import { NextRequest, NextResponse } from "next/server";

/**
 * Shared Next.js API route helper — forwards a browser-origin request to the
 * backend API at {@link API_BASE} under the supplied `apiPrefix`. Every
 * resource-level proxy route under `app/api/proxy/<resource>/[...path]/route.ts`
 * can delegate to {@link forwardToApi} to avoid duplicating the forwarder.
 *
 * ### Contract
 * - Client calls `/api/proxy/<resource>/<path>?<query>`.
 * - This module forwards to `${API_BASE}${apiPrefix}/<path>?<query>`.
 * - `Authorization`, `traceparent`, `tracestate`, `x-correlation-id` headers
 *   are preserved.
 * - Upstream status, headers (except hop-by-hop), and body are passed through.
 * - Network failures land as ProblemDetails-shaped JSON with status 502 so
 *   the client can surface a retry UI without special-casing.
 *
 * ### Why a helper instead of copy-paste
 * Visits, RVM, cases, KPI, approvals, profile, content all need identical
 * forwarding logic. Keeping it in one module means hop-by-hop header rules,
 * trace-propagation, and 401 handling stay consistent as the portal grows.
 *
 * @remarks
 * The notifications proxy at `app/api/proxy/notifications/[...path]/route.ts`
 * pre-dates this helper and uses its own inline forwarder; it's left untouched
 * to avoid churning the working surface. New routes should use this helper.
 */

const API_BASE = process.env.VP_API_BASE_URL ?? "http://localhost:5080";

/**
 * Request headers we refuse to forward upstream. `host` comes from the
 * Next.js server, `content-length` is recomputed by fetch, and `cookie`
 * belongs to the web origin — not the backend API.
 */
const STRIP_REQUEST_HEADERS = new Set([
  "host",
  "connection",
  "content-length",
  "cookie",
]);

/**
 * Response headers that shouldn't be relayed to the browser — they confuse
 * the Next.js streaming layer or duplicate the edge.
 */
const STRIP_RESPONSE_HEADERS = new Set([
  "content-encoding",
  "content-length",
  "transfer-encoding",
  "connection",
]);

/**
 * Forward a Next.js request to the backend at `${API_BASE}${apiPrefix}`.
 *
 * @param req         the incoming Next.js request.
 * @param apiPrefix   the backend path prefix (e.g. `"/api/v1/visits"`).
 * @param pathSegments tail segments from the catch-all route (from
 *                    `ctx.params.path`), joined with `/` and appended to
 *                    `apiPrefix`. `undefined` or `[]` means "hit the
 *                    prefix directly".
 * @returns a NextResponse carrying the upstream body + status, or a 502
 *          ProblemDetails envelope if the upstream is unreachable.
 */
export async function forwardToApi(
  req: NextRequest,
  apiPrefix: string,
  pathSegments: string[] | undefined,
): Promise<NextResponse> {
  const suffix = (pathSegments ?? []).join("/");
  const search = req.nextUrl.search; // includes leading "?" when present
  const upstreamUrl = `${API_BASE}${apiPrefix}${suffix ? `/${suffix}` : ""}${search}`;

  const headers = new Headers();
  req.headers.forEach((value, key) => {
    if (!STRIP_REQUEST_HEADERS.has(key.toLowerCase())) {
      headers.set(key, value);
    }
  });

  // Preserve correlation + distributed-trace headers so App Insights stitches
  // the browser span to the API span.
  for (const name of ["traceparent", "tracestate", "x-correlation-id"]) {
    const v = req.headers.get(name);
    if (v) headers.set(name, v);
  }

  const method = req.method.toUpperCase();
  const hasBody = method !== "GET" && method !== "HEAD";
  const body = hasBody ? await req.arrayBuffer() : undefined;

  let upstream: Response;
  try {
    upstream = await fetch(upstreamUrl, {
      method,
      headers,
      body,
      // The backend owns freshness via ETag + Cache-Control; the proxy layer
      // must never cache.
      cache: "no-store",
      redirect: "manual",
    });
  } catch (err) {
    return NextResponse.json(
      {
        type: "about:blank",
        title: "Backend unreachable",
        status: 502,
        detail: (err as Error).message,
      },
      { status: 502 },
    );
  }

  const responseHeaders = new Headers();
  upstream.headers.forEach((value, key) => {
    if (!STRIP_RESPONSE_HEADERS.has(key.toLowerCase())) {
      responseHeaders.set(key, value);
    }
  });

  const bodyBuffer = await upstream.arrayBuffer();
  return new NextResponse(bodyBuffer, {
    status: upstream.status,
    statusText: upstream.statusText,
    headers: responseHeaders,
  });
}
