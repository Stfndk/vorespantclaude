import { z } from "zod";

/**
 * Server-side API client — runs inside Next.js Server Components.
 * Talks to the backend API via VP_API_BASE_URL. Stub-backed upstreams are transparent to this layer.
 */
const BASE = process.env.VP_API_BASE_URL ?? "http://localhost:5080";

export async function apiGet<T>(path: string, schema: z.ZodType<T>): Promise<T> {
  const res = await fetch(`${BASE}${path}`, {
    headers: { accept: "application/json" },
    next: { revalidate: 30 },
  });
  if (!res.ok) throw new Error(`API ${path} → ${res.status}`);
  return schema.parse(await res.json());
}
