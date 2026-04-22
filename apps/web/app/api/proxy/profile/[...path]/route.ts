import { NextRequest, NextResponse } from "next/server";
import { forwardToApi } from "@/lib/api-proxy";

/**
 * Proxy for `/api/v1/profile/**` — `/me`, `/onboarding`, `/staff/invite`, etc.
 *
 * Backs the onboarding wizard (SCR-050..053) + the top-bar "who am I"
 * boot call + profile edits. The onboarding endpoints currently return
 * 501 Not Implemented on the backend; the wizard handles that by
 * presenting a friendly "under udvikling" completion screen rather than
 * an error.
 *
 * Also forwards the preferences endpoints at `/me/preferences` where
 * used. Top-level `/notifications/preferences` has its own proxy path
 * already wired through the notifications proxy.
 *
 * See `src/lib/api-proxy.ts` for forwarding semantics.
 */

const API_PREFIX = "/api/v1/profile";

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

export async function PATCH(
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
