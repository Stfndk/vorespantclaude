import { z } from "zod";
import { acquireTokenThroughBridge } from "@/lib/auth/token-bridge";
import type {
  ConfirmResetBody,
  CreateServiceCaseBody,
  RvmAlarm,
  RvmReset,
  RvmStatus,
  ServiceCase,
} from "@/types/rvm";

/**
 * RVM + cases API client — browser-side wrapper around
 * `/api/proxy/rvm/*` and `/api/proxy/cases/*`.
 *
 * Backs SCR-011 (alarm list), SCR-012 (alarm detail), SCR-013 (confirm reset,
 * GAP-003 daily quota), SCR-014 (new service case).
 *
 * Zod schemas mirror `RvmAlarmDto`, `RvmResetDto`, `RvmStatusDto`, and
 * `ServiceCaseDto` on the server side. Drift → thrown ZodError → surfaced
 * through the standard React Query error boundary.
 */

const rvmAlarmSchema = z.object({
  id: z.string().uuid(),
  storeId: z.string().uuid(),
  rvmSerial: z.string(),
  alarmCode: z.string(),
  severity: z.string(),
  occurredAt: z.string(),
  clearedAt: z.string().nullable(),
  description: z.string().nullable(),
});

const rvmAlarmListSchema = z.array(rvmAlarmSchema);

const rvmStatusSchema = z.object({
  rvmSerial: z.string(),
  storeId: z.string().uuid(),
  online: z.boolean(),
  fillPercent: z.number().min(0).max(100).nullable(),
  lastAlarmCode: z.string().nullable(),
  lastAlarmAt: z.string().nullable(),
  lastServiceAt: z.string().nullable(),
  firmwareVersion: z.string().nullable(),
});

const rvmResetSchema = z.object({
  id: z.string().uuid(),
  storeId: z.string().uuid(),
  rvmSerial: z.string(),
  triggeringAlarmId: z.string().uuid().nullable(),
  actorUserId: z.string().uuid(),
  actorRole: z.string(),
  requestedAt: z.string(),
  outcome: z.string(),
  completedAt: z.string().nullable(),
  failureReason: z.string().nullable(),
  usedResetsToday: z.number().int().nonnegative(),
  dailyCap: z.number().int().positive(),
});

const rvmResetListSchema = z.array(rvmResetSchema);

const serviceCaseSchema = z.object({
  id: z.string().uuid(),
  storeId: z.string().uuid(),
  rvmSerial: z.string(),
  status: z.string(),
  description: z.string(),
  openedByUserId: z.string().uuid(),
  assignedToUserId: z.string().uuid().nullable(),
  tomraTicketId: z.string().nullable(),
  reason: z.string().nullable(),
  openedAt: z.string(),
  closedAt: z.string().nullable(),
});

const serviceCaseListSchema = z.array(serviceCaseSchema);

const RVM_PROXY_BASE = "/api/proxy/rvm";
const CASES_PROXY_BASE = "/api/proxy/cases";

/**
 * Shared fetch wrapper — one implementation, two bases. Ergonomics match
 * `notifications-api.ts` and `visits-api.ts`. Every caller flows through
 * here so auth + 401 + error handling stay consistent.
 */
async function proxyFetch<T>(
  base: string,
  path: string,
  schema: z.ZodType<T>,
  init?: RequestInit,
): Promise<T> {
  let authHeader: Record<string, string> = {};
  try {
    const token = await acquireTokenThroughBridge();
    if (token) authHeader = { authorization: `Bearer ${token}` };
  } catch {
    // bridge redirects on InteractionRequired; swallow here.
  }

  const res = await fetch(`${base}${path}`, {
    ...init,
    headers: {
      accept: "application/json",
      ...authHeader,
      ...(init?.headers ?? {}),
      ...(init?.body ? { "content-type": "application/json" } : {}),
    },
    cache: "no-store",
  });

  if (res.status === 401) {
    if (typeof window !== "undefined") {
      const here = encodeURIComponent(window.location.pathname + window.location.search);
      window.location.assign(`/login?returnUrl=${here}`);
    }
    throw new Error("session-expired");
  }

  if (res.status === 429) {
    // Surface the error code verbatim so the caller can match on
    // `rvm_quota_exceeded` and route the user to the "new service case" UI
    // instead of offering another reset.
    const problem = (await res.json().catch(() => ({}))) as {
      title?: string;
      errorCode?: string;
      traceId?: string;
    };
    const msg = problem.errorCode ?? problem.title ?? "rvm_quota_exceeded";
    const err = new Error(msg) as Error & { status?: number; traceId?: string };
    err.status = 429;
    if (problem.traceId) err.traceId = problem.traceId;
    throw err;
  }

  if (!res.ok) {
    const problem = (await res.json().catch(() => ({}))) as {
      title?: string;
      status?: number;
      traceId?: string;
    };
    const msg = problem.title ?? `request-failed-${res.status}`;
    const traceSuffix = problem.traceId ? ` (trace=${problem.traceId})` : "";
    const err = new Error(`${msg}${traceSuffix}`) as Error & { status?: number };
    err.status = res.status;
    throw err;
  }

  if (res.status === 204) return schema.parse(undefined);
  return schema.parse(await res.json());
}

// ------------------------------ RVM alarms ------------------------------

/** List active alarms for a store (default take = 50, matching the mobile app). */
export async function listAlarms(opts: { storeId: string; take?: number }): Promise<RvmAlarm[]> {
  const params = new URLSearchParams({ storeId: opts.storeId });
  params.set("take", String(opts.take ?? 50));
  return proxyFetch<RvmAlarm[]>(RVM_PROXY_BASE, `/alarms?${params.toString()}`, rvmAlarmListSchema);
}

/** Point-in-time status of one RVM (by serial). */
export async function getRvmStatus(opts: { storeId: string; serial: string }): Promise<RvmStatus> {
  const params = new URLSearchParams({ storeId: opts.storeId });
  return proxyFetch<RvmStatus>(
    RVM_PROXY_BASE,
    `/${encodeURIComponent(opts.serial)}/status?${params.toString()}`,
    rvmStatusSchema,
  );
}

/**
 * Remote reset (GAP-003) — requires Købmand+ role on the server. On quota
 * exhaustion the server returns 429 + `errorCode: rvm_quota_exceeded`;
 * `proxyFetch` surfaces that as a thrown Error whose `.message` is the
 * error code, so a `catch` block can route the user to the service-case
 * form without parsing JSON.
 */
export async function confirmReset(opts: {
  serial: string;
  body: ConfirmResetBody;
}): Promise<RvmReset> {
  return proxyFetch<RvmReset>(
    RVM_PROXY_BASE,
    `/${encodeURIComponent(opts.serial)}/reset`,
    rvmResetSchema,
    {
      method: "POST",
      body: JSON.stringify(opts.body),
    },
  );
}

/** Reset history for a store over the supplied window (defaults to 7 days on the server). */
export async function listResetHistory(opts: {
  storeId: string;
  windowDays?: number;
}): Promise<RvmReset[]> {
  const params = new URLSearchParams({ storeId: opts.storeId });
  if (opts.windowDays) params.set("windowDays", String(opts.windowDays));
  return proxyFetch<RvmReset[]>(
    RVM_PROXY_BASE,
    `/resets?${params.toString()}`,
    rvmResetListSchema,
  );
}

// ------------------------------ Service cases ------------------------------

/** List open service cases for a store. */
export async function listOpenCases(opts: { storeId: string }): Promise<ServiceCase[]> {
  const params = new URLSearchParams({ storeId: opts.storeId, status: "open,in-progress,escalated" });
  return proxyFetch<ServiceCase[]>(
    CASES_PROXY_BASE,
    `/?${params.toString()}`,
    serviceCaseListSchema,
  );
}

/** Get one case by id. */
export async function getServiceCase(id: string): Promise<ServiceCase> {
  return proxyFetch<ServiceCase>(
    CASES_PROXY_BASE,
    `/${encodeURIComponent(id)}`,
    serviceCaseSchema,
  );
}

/**
 * Open a new service case against an RVM (SCR-014). The backend automatically
 * raises a Tomra ticket (or queues one via DIS adapter) when the case lands;
 * the returned DTO carries the `tomraTicketId` once it's been assigned.
 */
export async function createServiceCase(body: CreateServiceCaseBody): Promise<ServiceCase> {
  return proxyFetch<ServiceCase>(CASES_PROXY_BASE, "/", serviceCaseSchema, {
    method: "POST",
    body: JSON.stringify(body),
  });
}
