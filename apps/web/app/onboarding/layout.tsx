import type { ReactNode } from "react";
import { RequireAuth } from "@/lib/auth/RequireAuth";
import { isStorePersona } from "@/lib/auth/role-guards";

/**
 * Layout for the onboarding wizard (JRN-006, SCR-050..053).
 *
 * Gated by a signed-in store-persona user — onboarding is strictly for store
 * users setting up their own workspace. Staff accounts land on
 * `/onboarding-required` via the `RequireAuth` redirect instead.
 *
 * Intentionally outside the `(store)` / `(regional)` / `(hq)` route groups:
 * the user may not yet have any store assignment, so the section-level
 * AppShell (with a store switcher and nav rail) doesn't make sense. The
 * wizard renders on a plain DRS-green gradient canvas instead, matching
 * `UI/designs/SCR-050-onboard-cvr.html`.
 */
export default function OnboardingLayout({ children }: { children: ReactNode }) {
  return (
    <RequireAuth predicate={isStorePersona}>
      <div
        className="min-h-screen w-full bg-gradient-to-b from-drs-green to-drs-green-dark py-10"
        data-testid="onboarding-canvas"
      >
        <div className="mx-auto w-full max-w-3xl px-4">
          <header className="mb-6 text-center">
            <p className="font-display text-sm uppercase tracking-widest text-white/80">
              Vores Pant
            </p>
            <h1 className="font-display text-3xl font-bold text-white md:text-4xl">
              Velkommen til dit nye administrationsmodul
            </h1>
            <p className="mx-auto mt-2 max-w-xl text-sm text-white/90">
              Vi guider dig igennem de sidste trin, så din butik er klar til at
              håndtere alarmer, afhentninger og godkendelser.
            </p>
          </header>
          <div className="rounded-drs bg-white p-6 shadow-lg md:p-8">{children}</div>
        </div>
      </div>
    </RequireAuth>
  );
}

export const metadata = {
  title: "Kom i gang — Vores Pant",
};
