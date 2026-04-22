import { NextRequest, NextResponse } from "next/server";
import { forwardToApi } from "@/lib/api-proxy";

/**
 * Proxy for `/api/v1/kpi/**` — dashboard, trend, region overview, store compare.
 *
 * Backs SCR-040 (KPI dashboard), SCR-041 (trend drilldown), SCR-070 (region
 * overview), SCR-071 (store compare). Forwards to `Vorespant.Api.Modules.Kpi.KpiEndpoints`
 * (built in COMP-005 TASK-007).
 *
 * Uses the shared forwarder in `src/lib/api-proxy.ts` — see that module for
 * the hop-by-hop header rules and 502 envelope behaviour.
 */

const API_PREFIX = "/api/v1/kpi";

export async function GET(
  req: NextRequest,
  ctx: { params: { path?: string[] } },
): Promise<NextResponse> {
  return forwardToApi(req, API_PREFIX, ctx.params.path);
}
