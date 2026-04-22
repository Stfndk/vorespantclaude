import { NextRequest, NextResponse } from "next/server";

/**
 * Server-side proxy for `/api/notifications/**` on the backend API.
 *
 * Why a proxy instead of calling the API directly from the browser:
 *   - Keeps the MSAL access token out of the browser URL / fetch headers in
 *     environments where we use httpOnly session cookies (staging/prod).
 *   - Lets us terminate CORS at the same origin the app is served from, which
 *     simplifies Front Door + APIM routing (the web origin never needs an
 *     ACAO header for the API).
 *   - Gives us a single choke point to stamp distributed-trace headers
 *     (traceparent / tracestate) before they hit APIM.
 *
 * Contract with the client:
 *   - Client calls `/api/proxy/notifications/<path>?<query>` with any HTTP
 *     method; this handler forwards to `${VP_API_BASE_URL}/api/notifications/<path>`.
 *   - On 401 Unauthorized from the API, this route returns 401 unchanged so
 *     `notifications-api.ts` can redirect the user to `/login?returnUrl=`.
 *   - On any other status, the upstream body, status, and key headers are
 *     passed through verbatim — including ProblemDetails error shapes, so the
 *     client can surface the `traceId` in retry toasts.
 *
 * Auth note: MSAL wiring (COMP-002 TASK-002) is in place — browser code calls
 * `acquireTokenSilent` via the token bridge in `src/lib/auth/token-bridge.ts`
 * and stamps `Authorization: Bearer <token>` before hitting this route. The
 * proxy therefore just forwards the header untouched. Per the XSS-hardening
 * decision in the task spec, MSAL is configured with `cacheLocation:
 * "sessionStorage"` — tokens are tab-scoped and don't survive browser
 * restarts, which limits the blast radius of a compromised script.
 */

const API_BASE = process.env.VP_API_BASE_URL ?? "http://localhost:5080";
const API_PREFIX = "/api/notifications";

// Headers we do NOT want to forward upstream. Host comes from the Next.js
// server; content-length is recomputed by fetch; cookie belongs to the web
// origin, not the API.
const STRIP_REQUEST_HEADERS = new Set([
  "host",
  "connection",
  "content-length",
  "cookie",
]);

// Upstream response headers that shouldn't be relayed to the browser (they
// confuse the Next.js streaming layer or duplicate the edge).
const STRIP_RESPONSE_HEADERS = new Set([
  "content-encoding",
  "content-length",
  "transfer-encoding",
  "connection",
]);

async function forward(req: NextRequest, pathSegments: string[]): Promise<NextResponse> {
  const suffix = pathSegments.join("/");
  const search = req.nextUrl.search; // includes leading "?" when present
  const upstreamUrl = `${API_BASE}${API_PREFIX}${suffix ? `/${suffix}` : ""}${search}`;

  const headers = new Headers();
  req.headers.forEach((value, key) => {
    if (!STRIP_REQUEST_HEADERS.has(key.toLowerCase())) {
      headers.set(key, value);
    }
  });

  // The browser sets `Authorization: Bearer <MSAL access token>` via the
  // token-bridge wrapper in `notifications-api.ts`. Forward it untouched;
  // APIM + the backend auth middleware do the signature + scope validation.
  if (!headers.has("authorization") && req.headers.has("authorization")) {
    headers.set("authorization", req.headers.get("authorization")!);
  }

  // Propagate correlation + trace context so the backend's middleware can
  // stitch the request into the same distributed trace the browser started.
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
      // Proxies should never cache at the Next.js layer — the backend decides
      // freshness via ETag/Cache-Control.
      cache: "no-store",
      redirect: "manual",
    });
  } catch (err) {
    // Backend unreachable — surface a ProblemDetails-ish shape so the client
    // can render the retry UI without special-casing network failures.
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

// One handler per method, all delegating to `forward`. Next.js requires named
// exports; it does not support a catch-all per route.
export async function GET(req: NextRequest, ctx: { params: { path?: string[] } }) {
  return forward(req, ctx.params.path ?? []);
}
export async function POST(req: NextRequest, ctx: { params: { path?: string[] } }) {
  return forward(req, ctx.params.path ?? []);
}
export async function PATCH(req: NextRequest, ctx: { params: { path?: string[] } }) {
  return forward(req, ctx.params.path ?? []);
}
export async function PUT(req: NextRequest, ctx: { params: { path?: string[] } }) {
  return forward(req, ctx.params.path ?? []);
}
export async function DELETE(req: NextRequest, ctx: { params: { path?: string[] } }) {
  return forward(req, ctx.params.path ?? []);
}
