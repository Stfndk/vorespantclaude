"use client";

import Link from "next/link";
import { WizardStepper } from "@/components/onboarding/WizardStepper";
import { useOnboardingStore } from "@/lib/onboarding/store";

/**
 * SCR-053 — step 4 of the onboarding wizard.
 *
 * The backend onboarding endpoint returns 501 Not Implemented until
 * COMP-007 TASK-002 lands the Graph workforce-invite adapter. When the real
 * endpoint goes live, the wizard will land here with a confirmed "butik
 * oprettet" state; until then, we surface a friendly "under udvikling"
 * message and let the user navigate to the portal shell.
 *
 * This page is intentionally lightweight — no more data collection, just a
 * summary of what was captured + next steps. All state still lives in the
 * Zustand store in case the user refreshes.
 */
export default function OnboardingCompletePage() {
  const cvrResult = useOnboardingStore((s) => s.cvrResult);
  const profile = useOnboardingStore((s) => s.profile);
  const invites = useOnboardingStore((s) => s.invites);
  const reset = useOnboardingStore((s) => s.reset);

  return (
    <section aria-labelledby="complete-heading" className="space-y-6">
      <WizardStepper current="complete" />

      <header className="flex flex-col items-center gap-3 text-center">
        <div
          aria-hidden
          className="flex h-16 w-16 items-center justify-center rounded-full bg-drs-green-dark text-3xl text-white shadow-md"
        >
          ✓
        </div>
        <h2 id="complete-heading" className="font-display text-2xl font-bold text-drs-green-dark">
          Vi er i gang
        </h2>
        <p className="max-w-xl text-sm text-drs-gray">
          Dine oplysninger er registreret. Vi arbejder stadig på den endelige
          tilknytning til Dansk Retursystems brugerkatalog, så nogle funktioner
          kan først åbne, når DRS-backend har bekræftet din butik.
        </p>
      </header>

      <div
        role="status"
        className="rounded-drs border border-drs-orange/30 bg-drs-orange/5 p-4 text-sm text-drs-gray"
      >
        <strong className="text-drs-orange">Under udvikling</strong> — automatiske
        invitationer via Dansk Retursystems identitetstjeneste aktiveres i næste
        release. Dine medarbejdere modtager en notifikation på mail, så snart
        deres konto er klar.
      </div>

      <div className="rounded-drs border border-drs-gray-light/40 bg-drs-page p-5">
        <h3 className="font-display text-lg font-bold text-drs-green-dark">Resumé</h3>
        <dl className="mt-3 grid grid-cols-1 gap-3 text-sm text-drs-gray md:grid-cols-2">
          <Row label="CVR">{cvrResult?.cvr ?? "—"}</Row>
          <Row label="Butiksnavn">{profile?.displayName ?? cvrResult?.name ?? "—"}</Row>
          <Row label="Kæde">{profile?.chainLabel ?? "—"}</Row>
          <Row label="Kontakt-e-mail">{profile?.contactEmail ?? "—"}</Row>
          <Row label="Åbningstider">{profile?.openingHours ?? "—"}</Row>
          <Row label="RVM-modeller">
            {profile?.rvmModels.length ? profile.rvmModels.join(", ") : "—"}
          </Row>
          <Row label="Invitationer" className="md:col-span-2">
            {invites.length === 0
              ? "Ingen invitationer sendt."
              : `${invites.length} invitation${invites.length === 1 ? "" : "er"} registreret.`}
          </Row>
        </dl>
      </div>

      <div className="flex flex-col gap-3 sm:flex-row sm:justify-between">
        <button
          type="button"
          onClick={() => reset()}
          className="rounded-drs border border-drs-gray-light/60 bg-white px-5 py-3 text-sm font-semibold text-drs-gray transition-colors hover:border-drs-green"
        >
          Start forfra
        </button>
        <Link
          href="/store"
          className="inline-flex items-center justify-center rounded-drs bg-drs-green-dark px-6 py-3 text-sm font-semibold text-white shadow-sm transition-colors hover:bg-drs-green focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-drs-green focus-visible:ring-offset-2"
        >
          Gå til Vores Pant →
        </Link>
      </div>
    </section>
  );
}

function Row({
  label,
  className,
  children,
}: {
  label: string;
  className?: string;
  children: React.ReactNode;
}) {
  return (
    <div className={className}>
      <dt className="text-xs uppercase tracking-widest text-drs-gray-light">{label}</dt>
      <dd className="mt-0.5 font-semibold">{children}</dd>
    </div>
  );
}
