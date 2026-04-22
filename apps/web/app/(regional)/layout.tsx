import type { ReactNode } from "react";
import { RequireAuth } from "@/lib/auth/RequireAuth";
import { AppShell } from "@/components/shell/AppShell";
import { canAccessRegional } from "@/lib/auth/role-guards";

/**
 * Layout for the `/regional/**` route group.
 *
 * Gates on Distriktchef or higher — Hovedkontor users inherit access, staff
 * users do not (they operate from `/hq` or `/drs`).
 */
export default function RegionalLayout({ children }: { children: ReactNode }) {
  return (
    <RequireAuth predicate={canAccessRegional}>
      <AppShell section="regional">{children}</AppShell>
    </RequireAuth>
  );
}
