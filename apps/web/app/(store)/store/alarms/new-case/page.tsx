"use client";

import Link from "next/link";
import { useRouter, useSearchParams } from "next/navigation";
import { useMemo, useState } from "react";
import { toast } from "sonner";
import { useActiveContext } from "@/stores/active-context";
import { useCreateServiceCase, useRvmAlarms } from "@/hooks/use-rvm";
import { useTokenClaims } from "@/lib/auth/use-auth";

/**
 * SCR-014 — New service case.
 *
 * Also serves as the fallback when a reset attempt hits the daily quota
 * (GAP-003): the alarm-detail page redirects here with `?alarmId=<id>` and
 * we pre-fill the RVM serial + triggering alarm id so the user only has
 * to write a description.
 *
 * The backend automatically raises a Tomra ticket (real or stubbed via
 * the DIS adapter) when the case lands; the UI only cares about a
 * successful create — the ticket id surfaces on the detail view.
 */
export default function NewServiceCasePage() {
  const router = useRouter();
  const params = useSearchParams();
  const storeId = useActiveContext((s) => s.activeStoreId);
  const claims = useTokenClaims();

  const preselectAlarmId = params.get("alarmId") ?? null;

  // When we arrive from the alarm-detail fallback we already have the alarm
  // list cached — reuse it to pick a default RVM serial rather than opening
  // a second request for the alarm by id.
  const { data: alarms } = useRvmAlarms(storeId, 50);
  const triggeringAlarm = useMemo(
    () => (preselectAlarmId ? (alarms ?? []).find((a) => a.id === preselectAlarmId) : null),
    [alarms, preselectAlarmId],
  );

  const [rvmSerial, setRvmSerial] = useState<string>(triggeringAlarm?.rvmSerial ?? "");
  const [description, setDescription] = useState<string>("");
  const [reason, setReason] = useState<string>("");

  // Keep the RVM field synced if the alarms cache arrives after initial render.
  // Done with a useEffect-free pattern — if we already have a non-empty value
  // we don't overwrite it (user may have typed).
  if (triggeringAlarm && !rvmSerial) {
    setRvmSerial(triggeringAlarm.rvmSerial);
  }

  const mutation = useCreateServiceCase();

  const canSubmit =
    storeId != null &&
    rvmSerial.trim().length > 0 &&
    description.trim().length >= 10 &&
    claims?.oid != null &&
    !mutation.isPending;

  const handleSubmit = async (e: React.FormEvent) => {
    e.preventDefault();
    if (!canSubmit || !storeId || !claims?.oid) return;

    try {
      const created = await mutation.mutateAsync({
        storeId,
        rvmSerial: rvmSerial.trim(),
        description: description.trim(),
        openedByUserId: claims.oid,
        reason: reason.trim() || null,
        triggeringAlarmId: triggeringAlarm?.id ?? null,
      });
      toast.success("Servicesag oprettet. Tomra er underrettet.");
      router.push(`/store/alarms/new-case/success?id=${created.id}`);
    } catch {
      toast.error("Kunne ikke oprette servicesag. Prøv igen.");
    }
  };

  if (!storeId) {
    return (
      <main className="mx-auto max-w-2xl px-8 py-10">
        <p className="rounded-md border border-dashed border-drs-gray-light bg-drs-page p-6 text-drs-gray">
          Vælg en butik for at oprette en servicesag.
        </p>
      </main>
    );
  }

  return (
    <main className="mx-auto max-w-2xl space-y-6 px-6 py-8 md:px-8">
      <nav className="text-sm">
        <Link href="/store/alarms" className="text-drs-gray-light hover:text-drs-green-dark">
          ← Tilbage til alarmer
        </Link>
      </nav>

      <header>
        <h1 className="font-display text-3xl font-bold text-drs-green-dark">
          Ny servicesag
        </h1>
        <p className="mt-1 text-sm text-drs-gray-light">
          Opret en servicesag mod en RVM. Tomra bliver automatisk underrettet.
        </p>
      </header>

      {triggeringAlarm && (
        <div className="rounded-md border border-[#f47e1f]/40 bg-[#fdeddd]/60 p-3 text-sm text-[#9a5206]">
          Du opretter en sag for alarm <span className="font-bold">{triggeringAlarm.alarmCode}</span>{" "}
          på RVM <span className="font-bold">{triggeringAlarm.rvmSerial}</span>.
        </div>
      )}

      <form onSubmit={handleSubmit} className="space-y-4">
        <div>
          <label htmlFor="rvmSerial" className="block text-sm font-semibold text-drs-gray">
            RVM-serienummer
          </label>
          <input
            id="rvmSerial"
            type="text"
            required
            value={rvmSerial}
            onChange={(e) => setRvmSerial(e.target.value)}
            className="mt-1 w-full rounded-md border border-drs-gray-light/40 bg-white px-3 py-2 text-drs-gray focus-visible:border-drs-green focus-visible:outline-none focus-visible:ring-1 focus-visible:ring-drs-green"
            placeholder="fx T-1234"
          />
        </div>

        <div>
          <label htmlFor="description" className="block text-sm font-semibold text-drs-gray">
            Beskrivelse
          </label>
          <textarea
            id="description"
            required
            rows={4}
            value={description}
            onChange={(e) => setDescription(e.target.value)}
            className="mt-1 w-full rounded-md border border-drs-gray-light/40 bg-white px-3 py-2 text-drs-gray focus-visible:border-drs-green focus-visible:outline-none focus-visible:ring-1 focus-visible:ring-drs-green"
            placeholder="Beskriv problemet — mindst 10 tegn."
          />
          <p className="mt-1 text-xs text-drs-gray-light">
            {description.trim().length} tegn
          </p>
        </div>

        <div>
          <label htmlFor="reason" className="block text-sm font-semibold text-drs-gray">
            Årsagskode (valgfrit)
          </label>
          <select
            id="reason"
            value={reason}
            onChange={(e) => setReason(e.target.value)}
            className="mt-1 w-full rounded-md border border-drs-gray-light/40 bg-white px-3 py-2 text-drs-gray focus-visible:border-drs-green focus-visible:outline-none focus-visible:ring-1 focs-visible:ring-drs-green"
          >
            <option value="">Vælg årsag…</option>
            <option value="jammed">Fastklemt / blokeret</option>
            <option value="sensor_fault">Sensorfejl</option>
            <option value="printer">Printerfejl</option>
            <option value="network">Netværksproblemer</option>
            <option value="other">Andet</option>
          </select>
        </div>

        <div className="flex gap-2 pt-2">
          <button
            type="submit"
            disabled={!canSubmit}
            className="rounded-md bg-drs-green px-4 py-2 text-sm font-semibold text-white shadow-sm hover:bg-drs-green-dark disabled:cursor-not-allowed disabled:opacity-50"
          >
            {mutation.isPending ? "Opretter…" : "Opret sag"}
          </button>
          <Link
            href="/store/alarms"
            className="rounded-md border border-drs-gray-light/40 bg-white px-4 py-2 text-sm font-semibold text-drs-gray hover:border-drs-green"
          >
            Annullér
          </Link>
        </div>
      </form>
    </main>
  );
}
