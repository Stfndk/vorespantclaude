"use client";

import { useRouter } from "next/navigation";
import { useEffect, useState } from "react";
import { toast } from "sonner";
import { z } from "zod";
import { WizardStepper } from "@/components/onboarding/WizardStepper";
import {
  useInviteStaff,
  useSubmitOnboarding,
} from "@/hooks/use-onboarding";
import { useOnboardingStore } from "@/lib/onboarding/store";
import type { StaffInviteDraft, StaffInviteRole } from "@/types/onboarding";

/**
 * SCR-052 — step 3 of the onboarding wizard.
 *
 * The user adds colleagues who should have access once the workspace is
 * created. Each invite becomes a Graph API guest-user invite once COMP-007
 * TASK-002 lands; until then, the backend returns 501 and we still collect
 * the list locally so the wizard is complete and the first store manager
 * can finish onboarding end-to-end.
 *
 * Users can skip staff invites entirely — a single-manager store can finish
 * with an empty invite list.
 */

const ROLES: StaffInviteRole[] = ["Butikspersonale", "Købmand", "Butikschef"];

const inviteSchema = z.object({
  name: z.string().trim().min(2, "Navn skal være mindst 2 tegn."),
  email: z.string().trim().email("Indtast en gyldig e-mail."),
  role: z.enum(["Butikspersonale", "Købmand", "Butikschef"]),
});

type InviteForm = z.infer<typeof inviteSchema>;

export default function OnboardingStaffPage() {
  const router = useRouter();
  const profile = useOnboardingStore((s) => s.profile);
  const cvrResult = useOnboardingStore((s) => s.cvrResult);
  const invites = useOnboardingStore((s) => s.invites);
  const addInvite = useOnboardingStore((s) => s.addInvite);
  const removeInvite = useOnboardingStore((s) => s.removeInvite);

  const inviteMutation = useInviteStaff();
  const submitMutation = useSubmitOnboarding();

  const [form, setForm] = useState<InviteForm>({
    name: "",
    email: "",
    role: "Butikspersonale",
  });
  const [errors, setErrors] = useState<Partial<Record<keyof InviteForm, string>>>({});

  useEffect(() => {
    if (!cvrResult) router.replace("/onboarding/cvr");
    else if (!profile) router.replace("/onboarding/profile");
  }, [cvrResult, profile, router]);

  const onAdd = async (event: React.FormEvent) => {
    event.preventDefault();
    const parsed = inviteSchema.safeParse(form);
    if (!parsed.success) {
      const fieldErrors: Partial<Record<keyof InviteForm, string>> = {};
      for (const issue of parsed.error.errors) {
        const key = issue.path[0] as keyof InviteForm;
        if (!fieldErrors[key]) fieldErrors[key] = issue.message;
      }
      setErrors(fieldErrors);
      return;
    }
    setErrors({});

    // Duplicate-email guard — harmless to flag client-side since the server
    // would also reject it, but it saves a round-trip.
    const exists = invites.some(
      (existing) => existing.email.toLowerCase() === parsed.data.email.toLowerCase(),
    );
    if (exists) {
      setErrors({ email: "Den e-mail er allerede tilføjet." });
      return;
    }

    const invite: StaffInviteDraft = {
      id: crypto.randomUUID(),
      name: parsed.data.name,
      email: parsed.data.email,
      role: parsed.data.role,
    };
    addInvite(invite);

    // Fire-and-forget the backend call — we still show the row locally even
    // if the 501 comes back. The toast is informational only.
    try {
      const receipt = await inviteMutation.mutateAsync(invite);
      if (receipt.notImplemented) {
        toast.message("Invitationen gemmes lokalt — backend er under udvikling.");
      } else if (receipt.accepted) {
        toast.success(`Invitation sendt til ${invite.email}`);
      }
    } catch {
      toast.error("Kunne ikke sende invitation. Forsøg igen senere.");
    }

    setForm({ name: "", email: "", role: "Butikspersonale" });
  };

  const onSubmit = async () => {
    if (!cvrResult || !profile) return;
    try {
      const result = await submitMutation.mutateAsync({
        cvr: cvrResult,
        profile,
        invites,
      });
      if (result.notImplemented) {
        toast.message(result.message ?? "Onboarding gemt lokalt.");
      } else if (result.accepted) {
        toast.success("Butik oprettet. Velkommen!");
      }
      router.push("/onboarding/complete");
    } catch {
      toast.error("Kunne ikke færdiggøre oprettelsen. Prøv igen.");
    }
  };

  return (
    <section aria-labelledby="staff-heading" className="space-y-6">
      <WizardStepper current="staff" />

      <header className="space-y-1">
        <h2 id="staff-heading" className="font-display text-2xl font-bold text-drs-green-dark">
          Inviter medarbejdere
        </h2>
        <p className="text-sm text-drs-gray-light">
          Tilføj de kolleger, der skal have adgang. Du kan altid tilføje flere
          senere fra personaleoversigten.
        </p>
      </header>

      <form onSubmit={onAdd} noValidate className="grid grid-cols-1 gap-3 md:grid-cols-[1fr_1fr_auto_auto]">
        <label className="block">
          <span className="block text-xs font-semibold text-drs-gray">Navn</span>
          <input
            type="text"
            value={form.name}
            onChange={(e) => setForm({ ...form, name: e.target.value })}
            aria-invalid={!!errors.name}
            className={inputClass(!!errors.name)}
            placeholder="fx Mette Hansen"
          />
          {errors.name && (
            <span role="alert" className="mt-1 block text-xs text-[#c0392b]">
              {errors.name}
            </span>
          )}
        </label>

        <label className="block">
          <span className="block text-xs font-semibold text-drs-gray">E-mail</span>
          <input
            type="email"
            value={form.email}
            onChange={(e) => setForm({ ...form, email: e.target.value })}
            aria-invalid={!!errors.email}
            className={inputClass(!!errors.email)}
            placeholder="mette@dinbutik.dk"
          />
          {errors.email && (
            <span role="alert" className="mt-1 block text-xs text-[#c0392b]">
              {errors.email}
            </span>
          )}
        </label>

        <label className="block">
          <span className="block text-xs font-semibold text-drs-gray">Rolle</span>
          <select
            value={form.role}
            onChange={(e) => setForm({ ...form, role: e.target.value as StaffInviteRole })}
            className={inputClass(false)}
          >
            {ROLES.map((role) => (
              <option key={role} value={role}>
                {role}
              </option>
            ))}
          </select>
        </label>

        <div className="flex items-end">
          <button
            type="submit"
            disabled={inviteMutation.isPending}
            className="inline-flex items-center justify-center rounded-drs bg-drs-green px-5 py-2.5 text-sm font-semibold text-white shadow-sm transition-colors hover:bg-drs-green-dark disabled:cursor-not-allowed disabled:opacity-60"
          >
            {inviteMutation.isPending ? "Tilføjer …" : "Tilføj"}
          </button>
        </div>
      </form>

      {invites.length > 0 && (
        <div className="overflow-hidden rounded-drs border border-drs-gray-light/40">
          <table className="w-full text-left text-sm">
            <thead className="bg-drs-page text-xs uppercase tracking-widest text-drs-gray-light">
              <tr>
                <th scope="col" className="px-4 py-2">
                  Navn
                </th>
                <th scope="col" className="px-4 py-2">
                  E-mail
                </th>
                <th scope="col" className="px-4 py-2">
                  Rolle
                </th>
                <th scope="col" className="px-4 py-2 text-right">
                  <span className="sr-only">Fjern</span>
                </th>
              </tr>
            </thead>
            <tbody>
              {invites.map((invite) => (
                <tr key={invite.id} className="border-t border-drs-gray-light/30">
                  <td className="px-4 py-2 font-semibold text-drs-gray">{invite.name}</td>
                  <td className="px-4 py-2 text-drs-gray">{invite.email}</td>
                  <td className="px-4 py-2 text-drs-gray">{invite.role}</td>
                  <td className="px-4 py-2 text-right">
                    <button
                      type="button"
                      onClick={() => removeInvite(invite.id)}
                      className="rounded-md px-2 py-1 text-xs font-semibold text-[#c0392b] hover:bg-[#c0392b]/10"
                    >
                      Fjern
                    </button>
                  </td>
                </tr>
              ))}
            </tbody>
          </table>
        </div>
      )}

      <div className="flex justify-between border-t border-drs-gray-light/40 pt-5">
        <button
          type="button"
          onClick={() => router.push("/onboarding/profile")}
          className="rounded-drs border border-drs-gray-light/60 bg-white px-5 py-3 text-sm font-semibold text-drs-gray transition-colors hover:border-drs-green"
        >
          ← Tilbage
        </button>
        <div className="flex items-center gap-3">
          <span className="text-xs text-drs-gray-light">
            {invites.length === 0
              ? "Du kan springe dette trin over."
              : `${invites.length} invitation${invites.length === 1 ? "" : "er"} klar`}
          </span>
          <button
            type="button"
            onClick={onSubmit}
            disabled={submitMutation.isPending}
            className="rounded-drs bg-drs-green-dark px-6 py-3 text-sm font-semibold text-white shadow-sm transition-colors hover:bg-drs-green focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-drs-green focus-visible:ring-offset-2 disabled:cursor-not-allowed disabled:opacity-60"
          >
            {submitMutation.isPending ? "Opretter …" : "Afslut og opret"}
          </button>
        </div>
      </div>
    </section>
  );
}

function inputClass(hasError: boolean): string {
  return [
    "mt-1 block w-full rounded-drs border px-3 py-2 text-sm text-drs-gray focus:outline-none focus:ring-2",
    hasError
      ? "border-[#c0392b]/70 focus:border-[#c0392b] focus:ring-[#c0392b]/30"
      : "border-drs-gray-light focus:border-drs-green focus:ring-drs-green/30",
  ].join(" ");
}
