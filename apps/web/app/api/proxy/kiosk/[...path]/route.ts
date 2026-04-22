import { NextRequest, NextResponse } from "next/server";
import { forwardToApi } from "@/lib/api-proxy";

/**
 * Proxy for `/api/v1/kiosk/**` — the device-auth kiosk surface.
 *
 * Forwards to `Vorespant.Api.Modules.Kiosk.KioskEndpoints`. The kiosk
 * tablet calls these endpoints directly from the browser with an
 * `Authorization: KioskDevice <token>` header; the forwarder passes the
 * header through verbatim so the API can authenticate the device.
 *
 * Routes served by this proxy:
 *   - `GET /{storeId}/dashboard`  — bundled RVM / alerts / summary payload
 *   - `GET /ping`                 — liveness probe used by connectivity detector
 *   - `POST /bootstrap`           — exchange activation code for device token
 *   - `POST /refresh`             — rotate a near-expiry device token
 *
 * See `src/lib/api-proxy.ts` for forwarding semantics (trace context
 * propagation, hop-by-hop stripping, ProblemDetails envelope).
 */

const API_PREFIX = "/api/v1/kiosk";

export async function GET(
  req: NextRequest,
  ctx: { params: { path?: string[] } },
): Promise<NextResponse> {
  return forwardToApi(req, API_PREFIX, ctx.params.path);
}

export async function POST(
  req: NextRequest,
  ctx: { params: { path?: string[] } },
): Promise<NextResponse> {
  return forwardToApi(req, API_PREFIX, ctx.params.path);
}
