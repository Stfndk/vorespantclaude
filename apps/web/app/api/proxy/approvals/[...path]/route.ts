import { NextRequest, NextResponse } from "next/server";
import { forwardToApi } from "@/lib/api-proxy";

/**
 * Proxy for `/api/v1/approvals/**` — pending list + decision endpoints.
 *
 * Backs SCR-060 (approvals inbox) and SCR-061 (approval detail + decision).
 * Forwards to `Vorespant.Api.Modules.Approvals.ApprovalsEndpoints` (built
 * in COMP-005 TASK-008).
 *
 * GET for `/pending`, POST for `/{id}/approve`, `/{id}/reject`,
 * `/{id}/withdraw`. PUT/DELETE are not yet in use; we keep the handler
 * wiring narrow so an accidental verb isn't silently routed.
 *
 * See `src/lib/api-proxy.ts` for forwarding semantics (trace-context
 * propagation, ProblemDetails 502 envelope, hop-by-hop header rules).
 */

const API_PREFIX = "/api/v1/approvals";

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
