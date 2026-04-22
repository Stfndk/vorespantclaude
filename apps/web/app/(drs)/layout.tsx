"use client";

import type { ReactNode } from "react";
import { AppProviders } from "@/lib/providers";
import { RequireAuth } from "@/lib/auth/RequireAuth";
import { AppShell } from "@/components/shell/AppShell";
import { canAccessDrs } from "@/lib/auth/role-guards";

/**
 * Layout for the `/drs/**` route group (DRS-internal admin surfaces).
 *
 * Mounts an inner `<AppProviders persona="staff">` so the whole subtree runs
 * against the workforce tenant's MSAL instance — store-persona accounts in
 * the outer provider are inert here. The inner provider shadows the root
 * layout's store-persona providers for any component below this layer.
 *
 * Gate is `canAccessDrs`: TSG or IT app-role — Finance and KS use the
 * read-only views mounted under `/hq`.
 */
export default function DrsLayout({ children }: { children: ReactNode }) {
  return (
    <AppProviders persona="staff">
      <RequireAuth predicate={canAccessDrs}>
        <AppShell section="drs">{children}</AppShell>
      </RequireAuth>
    </AppProviders>
  );
}
