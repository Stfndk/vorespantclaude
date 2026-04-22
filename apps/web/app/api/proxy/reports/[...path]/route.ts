import { NextRequest, NextResponse } from "next/server";
import { forwardToApi } from "@/lib/api-proxy";

/**
 * Proxy for `/api/v1/reports/**` — saved reports, report definitions, preview,
 * run handles.
 *
 * Backs SCR-080 (Reports landing) and SCR-081 (Report builder). Forwards to
 * `Vorespant.Api.Modules.Reports.ReportsEndpoints`.
 *
 * The backend owns scope enforcement — the builder UI hides stores outside the
 * viewer's scope, but the API refuses them authoritatively on POST /run so a
 * tampered payload cannot escape scope.
 */

const API_PREFIX = "/api/v1/reports";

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
export async function PUT(
  req: NextRequest,
  ctx: { params: { path?: string[] } },
): Promise<NextResponse> {
  return forwardToApi(req, API_PREFIX, ctx.params.path);
}
export async function DELETE(
  req: NextRequest,
  ctx: { params: { path?: string[] } },
): Promise<NextResponse> {
  return forwardToApi(req, API_PREFIX, ctx.params.path);
}
