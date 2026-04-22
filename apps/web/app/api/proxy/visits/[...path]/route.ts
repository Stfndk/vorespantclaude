import { NextRequest, NextResponse } from "next/server";
import { forwardToApi } from "@/lib/api-proxy";

/**
 * Proxy for `/api/v1/visits/**` — pickup orders + wash-area visits.
 *
 * Backs screens SCR-020 (pickup detail), SCR-030 (pickup calendar),
 * SCR-031 (choose slot, GAP-002 auto-approve), SCR-032 (reschedule confirm).
 *
 * Forwards the request to the backend visits module (routed under
 * `/api/v1/visits/` in `Vorespant.Api.Modules.Visits.VisitsEndpoints`).
 * See `src/lib/api-proxy.ts` for the shared forwarder contract.
 */

const API_PREFIX = "/api/v1/visits";

export async function GET(req: NextRequest, ctx: { params: { path?: string[] } }): Promise<NextResponse> {
  return forwardToApi(req, API_PREFIX, ctx.params.path);
}
export async function POST(req: NextRequest, ctx: { params: { path?: string[] } }): Promise<NextResponse> {
  return forwardToApi(req, API_PREFIX, ctx.params.path);
}
export async function PATCH(req: NextRequest, ctx: { params: { path?: string[] } }): Promise<NextResponse> {
  return forwardToApi(req, API_PREFIX, ctx.params.path);
}
export async function DELETE(req: NextRequest, ctx: { params: { path?: string[] } }): Promise<NextResponse> {
  return forwardToApi(req, API_PREFIX, ctx.params.path);
}
