"use client";

import Link from "next/link";
import { useParams, useRouter } from "next/navigation";
import { useState } from "react";
import { toast } from "sonner";
import { useActiveContext } from "@/stores/active-context";
import { useCancelVisit, useVisit } from "@/hooks/use-visits";
import { StatusPill } from "@/components/store/status-pill";
import {
  formatDateMedium,
  formatDateTime,
  formatTime,
} from "@/lib/store/date-danish";

/**
 * SCR-020 — Pickup detail.
 *
 * Shows the full visit record plus the actions the user can take on it:
 *   - Rescheduling is a separate route (`/[id]/reschedule`) because it
 *     reuses the slot-picker and benefits from its own URL (so the user
 *     can bookmark / share the in-progress reschedule).
 *   - Cancelling is inline — a confirm panel slides in and submits to
 *     POST /api/v1/visits/{id}/cancel.
 *
 * The completed and cancelled states hide the action bar so the user
 * can't reschedule a pickup that already happened.
 */
export default function PickupDetailPage() {
  const params = useParams<{ id: string }>();
  const router = useRouter();
  const storeId = useActiveContext((s) => s.activeStoreId);

  const { data: visit, isLoading, error } = useVisit(params.id);
  const cancel = useCancelVisit();
  const [cancelling, setCancelling] = useState(false);
  const [reason, setReason] = useState("");

  if (isLoading) {
    return (
      <main className="mx-auto max-w-3xl px-8 py-10">
        <div className="h-64 animate-pulse rounded-lg bg-drs-page" />
      </main>
    );
  }

  if (error || !visit) {
    return (
      <main className="mx-auto max-w-3xl px-8 py-10">
        <h1 className="font-display text-2xl text-drs-green-dark">Afhentning ikke fundet</h1>
        <p className="mt-3 text-drs-gray">
          Afhentningen kan være blevet slettet eller tilhører en anden butik.
        </p>
        <Link
          href="/store/pickups"
          className="mt-4 inline-block text-sm font-semibold text-drs-green-dark underline"
        >
          Tilbage til listen
        </Link>
      </main>
    );
  }

  const isTerminal =
    visit.status === "cancelled" || visit.status === "completed";

  const handleCancel = async () => {
    try {
      await cancel.mutateAsync({
        id: visit.id,
        body: { reason: reason.trim() || null },
      });
      toast.success("Afhentningen blev aflyst.");
      router.push("/store/pickups");
    } catch {
      toast.error("Kunne ikke aflyse afhentningen. Prøv igen.");
    }
  };

  return (
    <main className="mx-auto max-w-3xl space-y-6 px-6 py-8 md:px-8">
      <nav className="text-sm">
        <Link
          href="/store/pickups"
          className="text-drs-gray-light hover:text-drs-green-dark"
        >
          ← Tilbage til afhentninger
        </Link>
      </nav>

      <header className="flex items-start justify-between gap-4">
        <div>
          <h1 className="font-display text-3xl font-bold text-drs-green-dark">
            Afhentning
          </h1>
          <p className="mt-1 text-sm text-drs-gray-light">
            {formatDateMedium(visit.scheduledFor)} kl. {formatTime(visit.scheduledFor)}
          </p>
        </div>
        <StatusPill status={visit.status} />
      </header>

      <section className="rounded-lg border border-drs-gray-light/30 bg-white p-4">
        <h2 className="text-xs font-bold uppercase tracking-wide text-drs-gray-light">
          Detaljer
        </h2>
        <dl className="mt-3 grid grid-cols-2 gap-3 text-sm">
          <dt className="text-drs-gray-light">Planlagt</dt>
          <dd className="text-drs-gray">{formatDateTime(visit.scheduledFor)}</dd>
          <dt className="text-drs-gray-light">Status</dt>
          <dd className="text-drs-gray capitalize">{visit.status}</dd>
          {visit.autoApprovedAt && (
            <>
              <dt className="text-drs-gray-light">Auto-godkendt</dt>
              <dd className="text-drs-gray">{formatDateTime(visit.autoApprovedAt)}</dd>
            </>
          )}
          <dt className="text-drs-gray-light">Afhentnings-ID</dt>
          <dd className="font-mono text-drs-gray">{visit.id}</dd>
        </dl>

        {visit.notes && (
          <>
            <h3 className="mt-4 text-xs font-bold uppercase tracking-wide text-drs-gray-light">
              Noter
            </h3>
            <p className="mt-2 whitespace-pre-wrap text-sm text-drs-gray">{visit.notes}</p>
          </>
        )}
      </section>

      {!isTerminal && (
        <section>
          {cancelling ? (
            <div className="space-y-3 rounded-lg border border-[#c0392b]/40 bg-[#fce4e0]/40 p-5">
              <h2 className="font-display text-lg font-bold text-[#c0392b]">
                Aflys afhentning
              </h2>
              <p className="text-sm text-drs-gray">
                Afhentningen {formatDateMedium(visit.scheduledFor)} aflyses. Du kan
                angive en årsag, men det er ikke påkrævet.
              </p>
              <textarea
                rows={3}
                value={reason}
                onChange={(e) => setReason(e.target.value)}
                className="w-full rounded-md border border-drs-gray-light/40 bg-white px-3 py-2 text-sm"
                placeholder="Årsag (valgfrit)"
              />
              <div className="flex gap-2">
                <button
                  type="button"
                  disabled={cancel.isPending}
                  onClick={handleCancel}
                  className="rounded-md bg-[#c0392b] px-4 py-2 text-sm font-semibold text-white shadow-sm hover:bg-[#9a2d22] disabled:opacity-60"
                >
                  {cancel.isPending ? "Aflyser…" : "Ja, aflys"}
                </button>
                <button
                  type="button"
                  onClick={() => setCancelling(false)}
                  className="rounded-md border border-drs-gray-light/40 bg-white px-4 py-2 text-sm font-semibold text-drs-gray hover:border-drs-green"
                >
                  Tilbage
                </button>
              </div>
            </div>
          ) : (
            <div className="flex flex-wrap gap-2">
              <Link
                href={`/store/pickups/${visit.id}/reschedule`}
                className="rounded-md bg-drs-green px-4 py-2 text-sm font-semibold text-white shadow-sm hover:bg-drs-green-dark"
              >
                Ombook
              </Link>
              <button
                type="button"
                onClick={() => setCancelling(true)}
                className="rounded-md border border-[#c0392b]/40 bg-white px-4 py-2 text-sm font-semibold text-[#c0392b] hover:bg-[#fce4e0]/40"
              >
                Aflys
              </button>
            </div>
          )}
        </section>
      )}

      {!storeId && (
        <p className="rounded-md border border-dashed border-drs-gray-light bg-drs-page p-3 text-xs text-drs-gray-light">
          Bemærk: ingen aktiv butik — listing og ombookning er deaktiveret.
        </p>
      )}
    </main>
  );
}
