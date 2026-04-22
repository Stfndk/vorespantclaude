"use client";

import Link from "next/link";
import { useParams, useRouter } from "next/navigation";
import { useState } from "react";
import { toast } from "sonner";
import { useActiveContext } from "@/stores/active-context";
import {
  useRescheduleVisit,
  useVisit,
  useVisitSlots,
} from "@/hooks/use-visits";
import { SlotPicker } from "@/components/store/slot-picker";
import {
  formatDateMedium,
  formatTime,
  toCopenhagenISODate,
} from "@/lib/store/date-danish";
import type { VisitSlot } from "@/types/visits";

/**
 * SCR-032 — Confirm reschedule.
 *
 * Reuses the slot picker from the new-pickup flow. The server rejects
 * with 409 if the new slot is no longer bookable (someone booked between
 * the fetch and the submit) — the mutation surfaces that as a toast
 * without losing the user's pick, so they can try a neighbouring slot.
 */
export default function ReschedulePickupPage() {
  const params = useParams<{ id: string }>();
  const router = useRouter();
  const storeId = useActiveContext((s) => s.activeStoreId);

  const { data: visit, isLoading } = useVisit(params.id);

  if (isLoading) {
    return (
      <main className="mx-auto max-w-2xl px-8 py-10">
        <div className="h-64 animate-pulse rounded-lg bg-drs-page" />
      </main>
    );
  }

  if (!visit) {
    return (
      <main className="mx-auto max-w-2xl px-8 py-10">
        <h1 className="font-display text-2xl text-drs-green-dark">Afhentning ikke fundet</h1>
        <Link
          href="/store/pickups"
          className="mt-4 inline-block text-sm font-semibold text-drs-green-dark underline"
        >
          Tilbage til listen
        </Link>
      </main>
    );
  }

  // Separate component below so `useState` can key its initial date off the
  // now-loaded visit — avoids the "state defaults to today, then the visit
  // arrives but the input doesn't update" trap.
  return <RescheduleForm visitId={visit.id} initialDate={visit.scheduledFor} current={visit.scheduledFor} storeId={storeId} router={router} />;
}

interface RescheduleFormProps {
  visitId: string;
  initialDate: string;
  current: string;
  storeId: string | null;
  router: ReturnType<typeof useRouter>;
}

/**
 * Inner form — mounted only after the visit has loaded so its `useState`
 * initialiser can seed the date input with the existing pickup's day.
 */
function RescheduleForm({ visitId, initialDate, current, storeId, router }: RescheduleFormProps) {
  const [date, setDate] = useState<string>(() => toCopenhagenISODate(initialDate));
  const [slot, setSlot] = useState<VisitSlot | null>(null);
  const [reason, setReason] = useState("");

  const { data: slots, isLoading: slotsLoading } = useVisitSlots(storeId, date);
  const reschedule = useRescheduleVisit();

  const canSubmit = slot != null && !reschedule.isPending;

  const handleSubmit = async (e: React.FormEvent) => {
    e.preventDefault();
    if (!canSubmit || !slot) return;

    try {
      const updated = await reschedule.mutateAsync({
        id: visitId,
        body: {
          newScheduledForUtc: slot.startUtc,
          reason: reason.trim() || null,
        },
      });
      toast.success("Afhentningen er flyttet.");
      router.push(`/store/pickups/${updated.id}`);
    } catch (err) {
      const msg = err instanceof Error ? err.message : "";
      if (msg.toLowerCase().includes("conflict")) {
        toast.error("Det valgte tidsrum blev lige booket. Vælg et andet.");
        // Keep the current slot on screen so the user can pick the next best one.
        return;
      }
      toast.error("Kunne ikke ombooke afhentningen. Prøv igen.");
    }
  };

  return (
    <main className="mx-auto max-w-2xl space-y-6 px-6 py-8 md:px-8">
      <nav className="text-sm">
        <Link
          href={`/store/pickups/${visitId}`}
          className="text-drs-gray-light hover:text-drs-green-dark"
        >
          ← Tilbage til afhentningen
        </Link>
      </nav>

      <header>
        <h1 className="font-display text-3xl font-bold text-drs-green-dark">
          Ombook afhentning
        </h1>
        <p className="mt-1 text-sm text-drs-gray-light">
          Nuværende tidspunkt: {formatDateMedium(current)} kl.{" "}
          {formatTime(current)}
        </p>
      </header>

      <form onSubmit={handleSubmit} className="space-y-5">
        <div>
          <label htmlFor="new-date" className="block text-sm font-semibold text-drs-gray">
            Ny dato
          </label>
          <input
            id="new-date"
            type="date"
            value={date}
            onChange={(e) => {
              setDate(e.target.value);
              setSlot(null);
            }}
            className="mt-1 rounded-md border border-drs-gray-light/40 bg-white px-3 py-2 text-drs-gray focus-visible:border-drs-green focus-visible:outline-none focus-visible:ring-1 focus-visible:ring-drs-green"
          />
        </div>

        <div>
          <h2 className="text-sm font-semibold text-drs-gray">Nyt tidsrum</h2>
          <div className="mt-3">
            <SlotPicker
              slots={slots ?? []}
              selectedStartUtc={slot?.startUtc ?? null}
              onSelect={setSlot}
              isLoading={slotsLoading}
            />
          </div>
        </div>

        <div>
          <label htmlFor="reason" className="block text-sm font-semibold text-drs-gray">
            Årsag (valgfrit)
          </label>
          <input
            id="reason"
            type="text"
            value={reason}
            onChange={(e) => setReason(e.target.value)}
            className="mt-1 w-full rounded-md border border-drs-gray-light/40 bg-white px-3 py-2 text-drs-gray focus-visible:border-drs-green focus-visible:outline-none focus-visible:ring-1 focus-visible:ring-drs-green"
            placeholder="Fx: Personale ikke tilgængeligt."
          />
        </div>

        <div className="flex gap-2 pt-2">
          <button
            type="submit"
            disabled={!canSubmit}
            className="rounded-md bg-drs-green px-4 py-2 text-sm font-semibold text-white shadow-sm hover:bg-drs-green-dark disabled:cursor-not-allowed disabled:opacity-50"
          >
            {reschedule.isPending ? "Ombooker…" : "Bekræft ombookning"}
          </button>
          <Link
            href={`/store/pickups/${visit.id}`}
            className="rounded-md border border-drs-gray-light/40 bg-white px-4 py-2 text-sm font-semibold text-drs-gray hover:border-drs-green"
          >
            Annullér
          </Link>
        </div>
      </form>
    </main>
  );
}
