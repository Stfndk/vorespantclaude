import type { ReactNode } from "react";
import { RequireAuth } from "@/lib/auth/RequireAuth";
import { AppShell } from "@/components/shell/AppShell";
import { canAccessHq } from "@/lib/auth/role-guards";

/**
 * Layout for the `/hq/**` route group.
 *
 * Accepts two user shapes:
 *   - Hovedkontor store-persona users (e.g. a retail chain's central staff).
 *   - DRS workforce users carrying any app role (KS/TSG/Finance/IT) — they
 *     see a read-adjacent slice of the same surface.
 *
 * Page-level guards (e.g. Sager only for KS/TSG) refine the access further.
 */
export default function HqLayout({ children }: { children: ReactNode }) {
  return (
    <RequireAuth predicate={canAccessHq}>
      <AppShell section="hq">{children}</AppShell>
    </RequireAuth>
  );
}
