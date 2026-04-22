"use client";

import { useRouter } from "next/navigation";
import { useState } from "react";
import { toast } from "sonner";
import { z } from "zod";
import { WizardStepper } from "@/components/onboarding/WizardStepper";
import { useCvrLookup } from "@/hooks/use-onboarding";
import { useOnboardingStore } from "@/lib/onboarding/store";

/**
 * SCR-050 — step 1 of the onboarding wizard.
 *
 * The user types their 8-digit Danish CVR number; we look it up through the
 * DIS adapter stub and render a confirmation card with the resolved business
 * name, address, and Navision match state. On "Fortsæt" we advance to
 * SCR-051 (profile).
 *
 * The lookup result is persisted to the Zustand store (sessionStorage) so a
 * page refresh doesn't force the user to type again — important because the
 * stepper is visible on every subsequent page.
 */

const cvrSchema = z
  .string()
  .trim()
  .regex(/^\d{8}$/u, "CVR skal være præcis 8 cifre.");

export default function OnboardingCvrPage() {
  const router = useRouter();
  const cvrResult = useOnboardingStore((s) => s.cvrResult);
  const [cvrInput, setCvrInput] = useState<string>(cvrResult?.cvr ?? "");
  const [fieldError, setFieldError] = useState<string | null>(null);
  const lookup = useCvrLookup();

  const onSubmit = async (event: React.FormEvent) => {
    event.preventDefault();
    const parsed = cvrSchema.safeParse(cvrInput);
    if (!parsed.success) {
      setFieldError(parsed.error.errors[0]?.message ?? "Ugyldigt CVR-nummer.");
      return;
    }
    setFieldError(null);
    try {
      await lookup.mutateAsync(parsed.data);
    } catch (err) {
      const message = (err as Error).message;
      if (message.startsWith("request-failed-404")) {
        toast.error("Vi kunne ikke finde CVR-nummeret. Kontrollér cifrene og prøv igen.");
      } else {
        toast.error("Der opstod en fejl under CVR-opslag. Prøv igen om lidt.");
      }
    }
  };

  const onContinue = () => {
    if (!cvrResult) return;
    router.push("/onboarding/profile");
  };

  return (
    <section aria-labelledby="cvr-heading" className="space-y-6">
      <WizardStepper current="cvr" />

      <header className="space-y-1">
        <h2 id="cvr-heading" className="font-display text-2xl font-bold text-drs-green-dark">
          Identificér din butik
        </h2>
        <p className="text-sm text-drs-gray-light">
          Indtast dit CVR-nummer, så henter vi de oplysninger, vi allerede har
          registreret hos Dansk Retursystem.
        </p>
      </header>

      <form onSubmit={onSubmit} noValidate className="space-y-4">
        <div>
          <label htmlFor="cvr" className="block text-sm font-semibold text-drs-gray">
            CVR-nummer
          </label>
          <input
            id="cvr"
            type="text"
            inputMode="numeric"
            autoComplete="off"
            maxLength={10}
            value={cvrInput}
            onChange={(e) => {
              setCvrInput(e.target.value.replace(/[^\d]/g, ""));
              if (fieldError) setFieldError(null);
            }}
            aria-invalid={fieldError ? true : undefined}
            aria-describedby={fieldError ? "cvr-error" : undefined}
            className="mt-2 w-full rounded-drs border border-drs-gray-light bg-white px-4 py-3 text-lg tracking-widest text-drs-gray focus:border-drs-green focus:outline-none focus:ring-2 focus:ring-drs-green/30"
            placeholder="12345678"
          />
          {fieldError && (
            <p id="cvr-error" role="alert" className="mt-2 text-sm text-[#c0392b]">
              {fieldError}
            </p>
          )}
        </div>

        <button
          type="submit"
          disabled={lookup.isPending}
          className="inline-flex items-center justify-center rounded-drs bg-drs-green px-6 py-3 text-sm font-semibold text-white shadow-sm transition-colors hover:bg-drs-green-dark focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-drs-green focus-visible:ring-offset-2 disabled:cursor-not-allowed disabled:opacity-60"
        >
          {lookup.isPending ? "Slår op …" : "Slå op"}
        </button>
      </form>

      {cvrResult && !lookup.isPending && (
        <article
          aria-live="polite"
          className="rounded-drs border border-drs-green-dark/20 bg-drs-green/5 p-5"
        >
          <p className="text-xs font-semibold uppercase tracking-widest text-drs-green-dark">
            Fundet i CVR-registret
          </p>
          <h3 className="mt-1 font-display text-lg font-bold text-drs-green-dark">
            {cvrResult.name}
          </h3>
          <dl className="mt-3 grid grid-cols-1 gap-2 text-sm text-drs-gray md:grid-cols-2">
            <Row label="CVR">{cvrResult.cvr}</Row>
            <Row label="Adresse">{cvrResult.address}</Row>
            <Row label="Branche">{cvrResult.industry ?? "—"}</Row>
            <Row label="Aktiv siden">{cvrResult.activeSince ?? "—"}</Row>
            <Row label="Medarbejdere">
              {cvrResult.employeeCount !== null ? `${cvrResult.employeeCount}` : "—"}
            </Row>
            <Row label="DRS-kunde">
              {cvrResult.navisionCustomerId ? (
                <span className="inline-flex items-center gap-1 rounded-full bg-drs-green-dark px-2 py-0.5 text-xs font-semibold text-white">
                  Registreret · {cvrResult.navisionCustomerId}
                </span>
              ) : (
                <span className="inline-flex items-center gap-1 rounded-full bg-drs-orange/15 px-2 py-0.5 text-xs font-semibold text-drs-orange">
                  Ikke registreret endnu
                </span>
              )}
            </Row>
          </dl>

          {!cvrResult.navisionCustomerId && (
            <p className="mt-4 rounded-md border border-drs-orange/30 bg-drs-orange/5 p-3 text-sm text-drs-gray">
              Din butik er ikke oprettet i DRS-kundekartoteket endnu. Du kan
              godt fortsætte, men vi kan ikke synkronisere RVM-data, før Tomra
              Service Group har aktiveret tilknytningen.
            </p>
          )}

          <div className="mt-5 flex justify-end">
            <button
              type="button"
              onClick={onContinue}
              className="inline-flex items-center justify-center rounded-drs bg-drs-green-dark px-6 py-3 text-sm font-semibold text-white shadow-sm transition-colors hover:bg-drs-green focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-drs-green focus-visible:ring-offset-2"
            >
              Fortsæt til butiksprofil →
            </button>
          </div>
        </article>
      )}
    </section>
  );
}

function Row({ label, children }: { label: string; children: React.ReactNode }) {
  return (
    <div>
      <dt className="text-xs uppercase tracking-widest text-drs-gray-light">{label}</dt>
      <dd className="mt-0.5 font-semibold">{children}</dd>
    </div>
  );
}
