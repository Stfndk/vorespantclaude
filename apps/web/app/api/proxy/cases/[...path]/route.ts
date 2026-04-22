import { NextRequest, NextResponse } from "next/server";
import { forwardToApi } from "@/lib/api-proxy";

/**
 * Proxy for `/api/v1/cases/**` — service cases opened against an RVM when
 * a remote reset has been exhausted or the user skips the reset path.
 *
 * Backs SCR-014 (new case) and the "open cases" list on SCR-003 (Today).
 * Forwards to `Vorespant.Api.Modules.Cases.CasesEndpoints`.
 */

const API_PREFIX = "/api/v1/cases";

export async function GET(req: NextRequest, ctx: { params: { path?: string[] } }): Promise<NextResponse> {
  return forwardToApi(req, API_PREFIX, ctx.params.path);
}
export async function POST(req: NextRequest, ctx: { params: { path?: string[] } }): Promise<NextResponse> {
  return forwardToApi(req, API_PREFIX, ctx.params.path);
}
export async function PATCH(req: NextRequest, ctx: { params: { path?: string[] } }): Promise<NextResponse> {
  return forwardToApi(req, API_PREFIX, ctx.params.path);
}
