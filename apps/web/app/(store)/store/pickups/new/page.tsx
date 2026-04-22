"use client";

import Link from "next/link";
import { useRouter, useSearchParams } from "next/navigation";
import { useState } from "react";
import { toast } from "sonner";
import { useActiveContext } from "@/stores/active-context";
import { useCreateVisit, useVisitSlots } from "@/hooks/use-visits";
import { SlotPicker } from "@/components/store/slot-picker";
import { toCopenhagenISODate } from "@/lib/store/date-danish";
import { useTokenClaims } from "@/lib/auth/use-auth";
import type { VisitSlot } from "@/types/visits";

/**
 * SCR-031 — Choose slot / book pickup.
 *
 * Three-section flow: pick a date → pick a slot → write optional notes →
 * confirm. The date defaults to tomorrow; the calendar page can override
 * it via `?date=YYYY-MM-DD`.
 *
 * On submit, the server decides whether to auto-approve (GAP-002: >48h
 * + capacity ok + eligible) or queue for review; the response's
 * `autoApprovedAt` drives the confirmation toast copy.
 */
export default function NewPickupPage() {
  const router = useRouter();
  const params = useSearchParams();
  const storeId = useActiveContext((s) => s.activeStoreId);
  const claims = useTokenClaims();

  // Default: tomorrow, in Europe/Copenhagen.
  const defaultDate = (() => {
    const d = new Date();
    d.setDate(d.getDate() + 1);
    return toCopenhagenISODate(d);
  })();

  const [date, setDate] = useState<string>(params.get("date") ?? defaultDate);
  const [slot, setSlot] = useState<VisitSlot | null>(null);
  const [notes, setNotes] = useState<string>("");

  const { data: slots, isLoading: slotsLoading } = useVisitSlots(storeId, date);
  const createMutation = useCreateVisit();

  const canSubmit = slot != null && storeId != null && claims?.oid != null && !createMutation.isPending;

  const handleSubmit = async (e: React.FormEvent) => {
    e.preventDefault();
    if (!canSubmit || !storeId || !claims?.oid || !slot) return;

    try {
      const visit = await createMutation.mutateAsync({
        storeId,
        scheduledForUtc: slot.startUtc,
        requestedByUserId: claims.oid,
        notes: notes.trim() || null,
      });

      if (visit.autoApprovedAt) {
        toast.success("Afhentningen er auto-godkendt og planlagt.");
      } else {
        toast.success("Afhentningen er registreret — DRS godkender den snarest.");
      }
      router.push(`/store/pickups/${visit.id}`);
    } catch {
      toast.error("Kunne ikke booke afhentningen. Prøv igen.");
    }
  };

  if (!storeId) {
    return (
      <main className="mx-auto max-w-2xl px-8 py-10">
        <h1 className="font-display text-2xl text-drs-green-dark">Book afhentning</h1>
        <p className="mt-3 rounded-md border border-dashed border-drs-gray-light bg-drs-page p-6 text-drs-gray">
          Vælg en butik for at booke en afhentning.
        </p>
      </main>
    );
  }

  return (
    <main className="mx-auto max-w-2xl space-y-6 px-6 py-8 md:px-8">
      <nav className="text-sm">
        <Link
          href="/store/pickups"
          className="text-drs-gray-light hover:text-drs-green-dark"
        >
          ← Tilbage til afhentninger
        </Link>
      </nav>

      <header>
        <h1 className="font-display text-3xl font-bold text-drs-green-dark">
          Book afhentning
        </h1>
        <p className="mt-1 text-sm text-drs-gray-light">
          Vælg dato og tidsrum. Auto-godkendte tidsrum bekræftes med det samme.
        </p>
      </header>

      <form onSubmit={handleSubmit} className="space-y-5">
        <div>
          <label htmlFor="pickup-date" className="block text-sm font-semibold text-drs-gray">
            Dato
          </label>
          <input
            id="pickup-date"
            type="date"
            value={date}
            onChange={(e) => {
              setDate(e.target.value);
              setSlot(null); // slot belongs to the previous day; clear on change
            }}
            className="mt-1 rounded-md border border-drs-gray-light/40 bg-white px-3 py-2 text-drs-gray focus-visible:border-drs-green focus-visible:outline-none focus-visible:ring-1 focus-visible:ring-drs-green"
          />
        </div>

        <div>
          <h2 className="text-sm font-semibold text-drs-gray">Tidsrum</h2>
          <p className="mt-1 text-xs text-drs-gray-light">
            Grøn = auto-godkendt (mere end 48 timer ude). Orange = kræver DRS-godkendelse.
          </p>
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
          <label htmlFor="notes" className="block text-sm font-semibold text-drs-gray">
            Noter (valgfrit)
          </label>
          <textarea
            id="notes"
            rows={3}
            value={notes}
            onChange={(e) => setNotes(e.target.value)}
            className="mt-1 w-full rounded-md border border-drs-gray-light/40 bg-white px-3 py-2 text-drs-gray focus-visible:border-drs-green focus-visible:outline-none focus-visible:ring-1 focus-visible:ring-drs-green"
            placeholder="Fx: Brug indgangen ved rampen."
          />
        </div>

        <div className="flex gap-2 pt-2">
          <button
            type="submit"
            disabled={!canSubmit}
            className="rounded-md bg-drs-green px-4 py-2 text-sm font-semibold text-white shadow-sm hover:bg-drs-green-dark disabled:cursor-not-allowed disabled:opacity-50"
          >
            {createMutation.isPending ? "Booker…" : "Book afhentning"}
          </button>
          <Link
            href="/store/pickups"
            className="rounded-md border border-drs-gray-light/40 bg-white px-4 py-2 text-sm font-semibold text-drs-gray hover:border-drs-green"
          >
            Annullér
          </Link>
        </div>
      </form>
    </main>
  );
}
