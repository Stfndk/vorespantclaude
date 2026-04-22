"use client";

import Link from "next/link";
import { useParams, useRouter } from "next/navigation";
import { useMemo, useState } from "react";
import { toast } from "sonner";
import { useActiveContext } from "@/stores/active-context";
import { useConfirmReset, useResetHistory, useRvmAlarms } from "@/hooks/use-rvm";
import { AlarmSeverityPill } from "@/components/store/alarm-severity-pill";
import {
  formatDateMedium,
  formatDateTime,
  formatTime,
} from "@/lib/store/date-danish";
import { useTokenClaims } from "@/lib/auth/use-auth";
import { storeRoleAtLeast } from "@/lib/auth/role-guards";

/**
 * SCR-012 (alarm detail) + SCR-013 (confirm reset).
 *
 * Handled in a single route because the confirm step is a sub-panel on
 * the detail page rather than a separate URL — matches the mobile app's
 * flow exactly. The GAP-003 quota panel reads from `useResetHistory`
 * and surfaces "N af M brugt i dag". On 429 from the reset endpoint,
 * we route the user to `/store/alarms/new-case?alarmId=...` instead of
 * offering a second reset.
 *
 * The "Reset" button is only rendered for Købmand+ — junior staff see a
 * disabled explanation row pointing them at the service-case form.
 */
export default function AlarmDetailPage() {
  const params = useParams<{ id: string }>();
  const router = useRouter();
  const storeId = useActiveContext((s) => s.activeStoreId);

  const claims = useTokenClaims();
  const canReset = storeRoleAtLeast(claims, "Købmand");

  // The alarm list is the source of truth — we filter by id. Cheaper than a
  // second API call and keeps the data in sync with the list page.
  const { data: alarms, isLoading } = useRvmAlarms(storeId, 50);
  const alarm = useMemo(
    () => (alarms ?? []).find((a) => a.id === params.id),
    [alarms, params.id],
  );

  const { data: resets } = useResetHistory(storeId);
  const todayResets = useMemo(() => {
    if (!resets) return { used: 0, cap: 5 };
    const todayStr = new Date().toISOString().slice(0, 10);
    const todayRows = resets.filter((r) => r.requestedAt.startsWith(todayStr));
    const cap = resets[0]?.dailyCap ?? 5;
    return { used: todayRows.length, cap };
  }, [resets]);

  const resetMutation = useConfirmReset();
  const [confirming, setConfirming] = useState(false);

  if (!storeId) {
    return (
      <main className="mx-auto max-w-3xl px-8 py-10">
        <p className="rounded-md border border-dashed border-drs-gray-light bg-drs-page p-6 text-drs-gray">
          Vælg en butik for at se alarmdetaljer.
        </p>
      </main>
    );
  }

  if (isLoading) {
    return (
      <main className="mx-auto max-w-3xl px-8 py-10">
        <div className="h-64 animate-pulse rounded-lg bg-drs-page" />
      </main>
    );
  }

  if (!alarm) {
    return (
      <main className="mx-auto max-w-3xl px-8 py-10">
        <h1 className="font-display text-2xl text-drs-green-dark">Alarm ikke fundet</h1>
        <p className="mt-3 text-drs-gray">
          Alarmen er måske blevet nulstillet eller tilhører en anden butik.
        </p>
        <Link
          href="/store/alarms"
          className="mt-4 inline-block text-sm font-semibold text-drs-green-dark underline"
        >
          Tilbage til alarmlisten
        </Link>
      </main>
    );
  }

  const quotaExhausted = todayResets.used >= todayResets.cap;

  const handleReset = async () => {
    const userId = claims?.oid;
    if (!userId) {
      toast.error("Kunne ikke bestemme bruger-id.");
      return;
    }

    try {
      await resetMutation.mutateAsync({
        serial: alarm.rvmSerial,
        body: {
          storeId,
          triggeringAlarmId: alarm.id,
          actorUserId: userId,
          actorRole: claims?.storeRole ?? "Købmand", // The server verifies role via Entra claims; this is metadata for audit.
        },
      });
      toast.success("Reset sendt. RVM'en nulstilles nu.");
      setConfirming(false);
      router.push("/store/alarms");
    } catch (err) {
      const message = err instanceof Error ? err.message : "";
      if (message === "rvm_quota_exceeded") {
        toast.error("Du har opbrugt dagens resets. Opretter servicesag i stedet.");
        router.push(`/store/alarms/new-case?alarmId=${alarm.id}`);
        return;
      }
      toast.error("Kunne ikke sende reset. Prøv igen eller opret en servicesag.");
    }
  };

  return (
    <main className="mx-auto max-w-3xl space-y-6 px-6 py-8 md:px-8">
      <nav className="text-sm">
        <Link href="/store/alarms" className="text-drs-gray-light hover:text-drs-green-dark">
          ← Tilbage til alarmer
        </Link>
      </nav>

      <header className="flex items-start gap-4">
        <AlarmSeverityPill severity={alarm.severity} emphasis />
        <div className="min-w-0 flex-1">
          <h1 className="font-display text-2xl font-bold text-drs-gray">
            {alarm.alarmCode}
          </h1>
          <p className="mt-1 text-sm text-drs-gray-light">
            RVM {alarm.rvmSerial} · {formatDateTime(alarm.occurredAt)}
          </p>
        </div>
      </header>

      {alarm.description && (
        <section className="rounded-lg border border-drs-gray-light/30 bg-white p-4">
          <h2 className="text-xs font-bold uppercase tracking-wide text-drs-gray-light">
            Beskrivelse
          </h2>
          <p className="mt-2 text-drs-gray">{alarm.description}</p>
        </section>
      )}

      <section className="rounded-lg border border-drs-gray-light/30 bg-white p-4">
        <h2 className="text-xs font-bold uppercase tracking-wide text-drs-gray-light">
          Daglige resets
        </h2>
        <p className="mt-2 text-drs-gray">
          <span className="font-bold text-drs-gray">{todayResets.used}</span> af{" "}
          <span className="font-bold">{todayResets.cap}</span> brugt i dag
        </p>
        {quotaExhausted && (
          <p className="mt-2 text-sm text-[#c0392b]">
            Kvoten er opbrugt — opret en servicesag i stedet.
          </p>
        )}
      </section>

      <section>
        {!canReset ? (
          <div className="rounded-md border border-drs-gray-light/40 bg-drs-page p-4 text-sm text-drs-gray">
            Kun Købmand eller højere kan nulstille en RVM. Du kan i stedet{" "}
            <Link
              href={`/store/alarms/new-case?alarmId=${alarm.id}`}
              className="font-semibold text-drs-green-dark underline"
            >
              oprette en servicesag
            </Link>
            .
          </div>
        ) : confirming ? (
          <div className="space-y-3 rounded-lg border border-drs-green/40 bg-[#eaf5d6]/50 p-5">
            <h2 className="font-display text-lg font-bold text-drs-green-dark">
              Bekræft reset
            </h2>
            <p className="text-sm text-drs-gray">
              Dette sender en fjernnulstilling til RVM {alarm.rvmSerial}. Automaten
              er ude af drift i ca. 30 sekunder. Fortsæt?
            </p>
            <div className="flex gap-2">
              <button
                type="button"
                disabled={resetMutation.isPending}
                onClick={handleReset}
                className="rounded-md bg-drs-green px-4 py-2 text-sm font-semibold text-white shadow-sm hover:bg-drs-green-dark disabled:opacity-60"
              >
                {resetMutation.isPending ? "Sender…" : "Ja, send reset"}
              </button>
              <button
                type="button"
                onClick={() => setConfirming(false)}
                className="rounded-md border border-drs-gray-light/40 bg-white px-4 py-2 text-sm font-semibold text-drs-gray hover:border-drs-green"
              >
                Annullér
              </button>
            </div>
          </div>
        ) : (
          <div className="flex flex-wrap gap-2">
            <button
              type="button"
              disabled={quotaExhausted}
              onClick={() => setConfirming(true)}
              className="rounded-md bg-drs-green px-4 py-2 text-sm font-semibold text-white shadow-sm hover:bg-drs-green-dark disabled:cursor-not-allowed disabled:opacity-50"
            >
              Nulstil RVM
            </button>
            <Link
              href={`/store/alarms/new-case?alarmId=${alarm.id}`}
              className="rounded-md border border-drs-gray-light/40 bg-white px-4 py-2 text-sm font-semibold text-drs-gray hover:border-drs-green"
            >
              Opret servicesag
            </Link>
          </div>
        )}
      </section>

      <section className="rounded-lg border border-drs-gray-light/30 bg-white p-4">
        <h2 className="text-xs font-bold uppercase tracking-wide text-drs-gray-light">
          Metadata
        </h2>
        <dl className="mt-3 grid grid-cols-2 gap-3 text-sm">
          <dt className="text-drs-gray-light">Alarm-ID</dt>
          <dd className="font-mono text-drs-gray">{alarm.id}</dd>
          <dt className="text-drs-gray-light">Opstået</dt>
          <dd className="text-drs-gray">{formatDateMedium(alarm.occurredAt)} kl. {formatTime(alarm.occurredAt)}</dd>
          {alarm.clearedAt && (
            <>
              <dt className="text-drs-gray-light">Lukket</dt>
              <dd className="text-drs-gray">{formatDateMedium(alarm.clearedAt)} kl. {formatTime(alarm.clearedAt)}</dd>
            </>
          )}
        </dl>
      </section>
    </main>
  );
}
