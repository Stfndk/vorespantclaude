import { NextResponse } from "next/server";

/** Container App readiness probe. */
export function GET() {
  return NextResponse.json({ status: "ok", service: "web", now: new Date().toISOString() });
}
