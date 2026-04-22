"use client";

import { useRouter } from "next/navigation";
import { useEffect, useMemo, useState } from "react";
import { z } from "zod";
import { WizardStepper } from "@/components/onboarding/WizardStepper";
import { useOnboardingStore } from "@/lib/onboarding/store";
import type { StoreProfileDraft } from "@/types/onboarding";

/**
 * SCR-051 — step 2 of the onboarding wizard.
 *
 * Captures the store display name, which retail chain it belongs to, contact
 * details, opening-hours string, and which Tomra RVM models are installed
 * (affects COMP-006 alarm templates).
 *
 * On mount we redirect back to `/onboarding/cvr` if there's no confirmed
 * CVR lookup yet — skipping step 1 is the classic way to land here with an
 * empty state that would confuse the form defaults.
 */

// Keep chain list aligned with `references/drs-chains.md`. The backend stores
// `chainId` (short code) and resolves the label via the same table.
const CHAINS: { id: string; label: string }[] = [
  { id: "coop", label: "Coop" },
  { id: "salling", label: "Salling Group" },
  { id: "lidl", label: "Lidl" },
  { id: "aldi", label: "Aldi" },
  { id: "rema", label: "REMA 1000" },
  { id: "dsg", label: "Dagrofa" },
  { id: "other", label: "Andet" },
];

const RVM_MODELS = ["T9", "T63", "T70", "T90"] as const;

const profileSchema = z.object({
  displayName: z.string().trim().min(3, "Butiksnavn skal være mindst 3 tegn."),
  chainId: z.string().min(1, "Vælg en butikskæde."),
  chainLabel: z.string().min(1),
  phone: z
    .string()
    .trim()
    .refine((v) => v === "" || /^\d{8}$/.test(v.replace(/\s/g, "")), {
      message: "Telefonnummer skal være 8 cifre (eller tomt).",
    }),
  contactEmail: z.string().trim().email("Indtast en gyldig e-mail."),
  openingHours: z.string().trim().min(3, "Beskriv åbningstiderne kort."),
  rvmModels: z.array(z.string()).min(1, "Vælg mindst én RVM-model."),
});

export default function OnboardingProfilePage() {
  const router = useRouter();
  const cvrResult = useOnboardingStore((s) => s.cvrResult);
  const storedProfile = useOnboardingStore((s) => s.profile);
  const setProfile = useOnboardingStore((s) => s.setProfile);

  useEffect(() => {
    if (!cvrResult) router.replace("/onboarding/cvr");
  }, [cvrResult, router]);

  const defaults: StoreProfileDraft = useMemo(
    () =>
      storedProfile ?? {
        displayName: cvrResult?.name ?? "",
        chainId: "",
        chainLabel: "",
        phone: "",
        contactEmail: "",
        openingHours: "Man-fre 08:00-20:00, lør-søn 08:00-18:00",
        rvmModels: [],
      },
    [storedProfile, cvrResult],
  );

  const [form, setForm] = useState<StoreProfileDraft>(defaults);
  const [errors, setErrors] = useState<Partial<Record<keyof StoreProfileDraft, string>>>({});

  const onSubmit = (event: React.FormEvent) => {
    event.preventDefault();
    const parsed = profileSchema.safeParse(form);
    if (!parsed.success) {
      const fieldErrors: Partial<Record<keyof StoreProfileDraft, string>> = {};
      for (const issue of parsed.error.errors) {
        const key = issue.path[0] as keyof StoreProfileDraft;
        if (!fieldErrors[key]) fieldErrors[key] = issue.message;
      }
      setErrors(fieldErrors);
      return;
    }
    setErrors({});
    setProfile(parsed.data);
    router.push("/onboarding/staff");
  };

  const onCancel = () => router.push("/onboarding/cvr");

  const toggleRvm = (model: string) =>
    setForm((f) => ({
      ...f,
      rvmModels: f.rvmModels.includes(model)
        ? f.rvmModels.filter((m) => m !== model)
        : [...f.rvmModels, model],
    }));

  return (
    <section aria-labelledby="profile-heading" className="space-y-6">
      <WizardStepper current="profile" />

      <header className="space-y-1">
        <h2 id="profile-heading" className="font-display text-2xl font-bold text-drs-green-dark">
          Butiksprofil
        </h2>
        <p className="text-sm text-drs-gray-light">
          Kontrollér og udfyld detaljerne for {cvrResult?.name ?? "din butik"}.
        </p>
      </header>

      <form onSubmit={onSubmit} noValidate className="grid grid-cols-1 gap-4 md:grid-cols-2">
        <Field label="Butiksnavn" error={errors.displayName} className="md:col-span-2">
          <input
            type="text"
            value={form.displayName}
            onChange={(e) => setForm({ ...form, displayName: e.target.value })}
            className={inputClass(!!errors.displayName)}
            placeholder="fx Føtex Aarhus C"
          />
        </Field>

        <Field label="Butikskæde" error={errors.chainId}>
          <select
            value={form.chainId}
            onChange={(e) => {
              const chain = CHAINS.find((c) => c.id === e.target.value);
              setForm({
                ...form,
                chainId: chain?.id ?? "",
                chainLabel: chain?.label ?? "",
              });
            }}
            className={inputClass(!!errors.chainId)}
          >
            <option value="">Vælg en kæde …</option>
            {CHAINS.map((chain) => (
              <option key={chain.id} value={chain.id}>
                {chain.label}
              </option>
            ))}
          </select>
        </Field>

        <Field label="Telefon" error={errors.phone}>
          <input
            type="tel"
            inputMode="numeric"
            autoComplete="tel"
            value={form.phone}
            onChange={(e) => setForm({ ...form, phone: e.target.value })}
            className={inputClass(!!errors.phone)}
            placeholder="12345678"
          />
        </Field>

        <Field label="Kontakt-e-mail" error={errors.contactEmail} className="md:col-span-2">
          <input
            type="email"
            autoComplete="email"
            value={form.contactEmail}
            onChange={(e) => setForm({ ...form, contactEmail: e.target.value })}
            className={inputClass(!!errors.contactEmail)}
            placeholder="butikschef@dinbutik.dk"
          />
        </Field>

        <Field label="Åbningstider" error={errors.openingHours} className="md:col-span-2">
          <input
            type="text"
            value={form.openingHours}
            onChange={(e) => setForm({ ...form, openingHours: e.target.value })}
            className={inputClass(!!errors.openingHours)}
          />
        </Field>

        <fieldset className="md:col-span-2">
          <legend className="text-sm font-semibold text-drs-gray">RVM-modeller i butikken</legend>
          <p className="mt-1 text-xs text-drs-gray-light">
            Vælg de Tomra-modeller I har installeret — vi bruger dem til at
            præsentere alarmskabeloner og servicecheck-planer.
          </p>
          <div className="mt-2 flex flex-wrap gap-2">
            {RVM_MODELS.map((model) => {
              const selected = form.rvmModels.includes(model);
              return (
                <button
                  key={model}
                  type="button"
                  onClick={() => toggleRvm(model)}
                  aria-pressed={selected}
                  className={[
                    "rounded-full border px-4 py-1.5 text-sm font-semibold transition-colors",
                    selected
                      ? "border-drs-green bg-drs-green text-white"
                      : "border-drs-gray-light/60 bg-white text-drs-gray hover:border-drs-green",
                  ].join(" ")}
                >
                  {model}
                </button>
              );
            })}
          </div>
          {errors.rvmModels && (
            <p role="alert" className="mt-2 text-sm text-[#c0392b]">
              {errors.rvmModels}
            </p>
          )}
        </fieldset>

        <div className="mt-2 flex justify-between md:col-span-2">
          <button
            type="button"
            onClick={onCancel}
            className="rounded-drs border border-drs-gray-light/60 bg-white px-5 py-3 text-sm font-semibold text-drs-gray transition-colors hover:border-drs-green"
          >
            ← Tilbage
          </button>
          <button
            type="submit"
            className="rounded-drs bg-drs-green-dark px-6 py-3 text-sm font-semibold text-white shadow-sm transition-colors hover:bg-drs-green focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-drs-green focus-visible:ring-offset-2"
          >
            Fortsæt til medarbejdere →
          </button>
        </div>
      </form>
    </section>
  );
}

function Field({
  label,
  error,
  className,
  children,
}: {
  label: string;
  error?: string;
  className?: string;
  children: React.ReactNode;
}) {
  return (
    <label className={`block ${className ?? ""}`}>
      <span className="block text-sm font-semibold text-drs-gray">{label}</span>
      <div className="mt-1">{children}</div>
      {error && (
        <span role="alert" className="mt-1 block text-sm text-[#c0392b]">
          {error}
        </span>
      )}
    </label>
  );
}

function inputClass(hasError: boolean): string {
  return [
    "block w-full rounded-drs border px-4 py-2.5 text-sm text-drs-gray focus:outline-none focus:ring-2",
    hasError
      ? "border-[#c0392b]/70 focus:border-[#c0392b] focus:ring-[#c0392b]/30"
      : "border-drs-gray-light focus:border-drs-green focus:ring-drs-green/30",
  ].join(" ");
}
