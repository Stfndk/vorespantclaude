import { NextRequest, NextResponse } from "next/server";
import { forwardToApi } from "@/lib/api-proxy";

/**
 * Proxy for `/api/v1/rvm/**` — active alarms, remote reset (GAP-003 quota),
 * machine status, and reset history.
 *
 * Backs screens SCR-011 (alarm list), SCR-012 (alarm detail),
 * SCR-013 (confirm reset). Forwards to
 * `Vorespant.Api.Modules.Rvm.RvmEndpoints` (routed under `/api/v1/rvm/`).
 */

const API_PREFIX = "/api/v1/rvm";

export async function GET(req: NextRequest, ctx: { params: { path?: string[] } }): Promise<NextResponse> {
  return forwardToApi(req, API_PREFIX, ctx.params.path);
}
export async function POST(req: NextRequest, ctx: { params: { path?: string[] } }): Promise<NextResponse> {
  return forwardToApi(req, API_PREFIX, ctx.params.path);
}
