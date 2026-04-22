import type { ReactNode } from "react";
import { RequireAuth } from "@/lib/auth/RequireAuth";
import { AppShell } from "@/components/shell/AppShell";
import { canAccessStore } from "@/lib/auth/role-guards";

/**
 * Layout for the `/store/**` route group.
 *
 * Gates on any signed-in store-persona user — page-level guards (e.g. the
 * Personale/Godkendelser pages that need Butikschef+) add their own predicate
 * on top. The section itself is open to every store user so they can still
 * access "I dag", Alarmer, and Afhentninger regardless of role.
 */
export default function StoreLayout({ children }: { children: ReactNode }) {
  return (
    <RequireAuth predicate={canAccessStore}>
      <AppShell section="store">{children}</AppShell>
    </RequireAuth>
  );
}
