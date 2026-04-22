"use client";

import Link from "next/link";
import { useRouter } from "next/navigation";
import { useMemo, useState } from "react";
import { toast } from "sonner";
import { useTokenClaims } from "@/lib/auth/use-auth";
import { storeRoleAtLeast } from "@/lib/auth/role-guards";
import {
  useApproveApproval,
  usePendingApprovals,
  useRejectApproval,
  useWithdrawApproval,
} from "@/hooks/use-approvals";
import {
  approvalVariance,
  formatApprovalAge,
  formatDkk,
  formatPercent,
} from "@/lib/approvals-format";
import type { ApprovalItem } from "@/types/approvals";

/**
 * SCR-061 — Approval detail + decision (JRN-007, GAP-001).
 *
 * Renders a single approval's subject, reason, raw detail, and — for GAP-001
 * deposit-variance cases — a side-by-side expected vs. actual card with the
 * signed ±10% banner.
 *
 * Købmand+ sees Godkend / Afvis buttons; the original raiser sees a
 * Tilbagetræk button. Others see read-only copy with the current status.
 *
 * Data flow: we read from the pending-list cache via `usePendingApprovals`
 * — drilling from SCR-060 is the common entry point, so the row is already
 * cached. The page still refetches in the background so a direct deep-link
 * works.
 */
export default function ApprovalDetailPage({ params }: { params: { id: string } }) {
  const router = useRouter();
  const claims = useTokenClaims();
  const canDecide = storeRoleAtLeast(claims, "Købmand");

  const { data, isLoading, error } = usePendingApprovals(50);
  const approval = useMemo<ApprovalItem | undefined>(
    () => data?.items.find((item) => item.id === params.id),
    [data, params.id],
  );

  const approveMutation = useApproveApproval();
  const rejectMutation = useRejectApproval();
  const withdrawMutation = useWithdrawApproval();

  const [note, setNote] = useState<string>("");
  const [rejectionMode, setRejectionMode] = useState<boolean>(false);

  const variance = approval ? approvalVariance(approval) : null;

  const isRaiser = claims?.oid === approval?.raisedByUserId;

  const onApprove = async () => {
    if (!approval) return;
    try {
      await approveMutation.mutateAsync({ id: approval.id, note: note.trim() || undefined });
      toast.success("Godkendelsen er registreret.");
      router.push("/store/approvals");
    } catch {
      toast.error("Kunne ikke godkende. Prøv igen.");
    }
  };

  const onReject = async () => {
    if (!approval) return;
    if (!note.trim()) {
      toast.error("Skriv en kort begrundelse før afvisning.");
      return;
    }
    try {
      await rejectMutation.mutateAsync({ id: approval.id, note: note.trim() });
      toast.success("Godkendelsen er afvist.");
      router.push("/store/approvals");
    } catch {
      toast.error("Kunne ikke afvise. Prøv igen.");
    }
  };

  const onWithdraw = async () => {
    if (!approval) return;
    try {
      await withdrawMutation.mutateAsync({ id: approval.id, note: note.trim() || undefined });
      toast.success("Anmodningen er trukket tilbage.");
      router.push("/store/approvals");
    } catch {
      toast.error("Kunne ikke trække tilbage. Prøv igen.");
    }
  };

  if (isLoading) {
    return (
      <main className="mx-auto max-w-3xl space-y-4 px-6 py-8" aria-busy="true">
        <div className="h-8 w-48 animate-pulse rounded bg-drs-page" />
        <div className="h-48 animate-pulse rounded-drs bg-drs-page" />
      </main>
    );
  }

  if (error || !approval) {
    return (
      <main className="mx-auto max-w-3xl space-y-4 px-6 py-8">
        <Link href="/store/approvals" className="text-sm text-drs-green-dark hover:underline">
          ← Tilbage til godkendelser
        </Link>
        <p
          role="alert"
          className="rounded-md border border-[#c0392b]/40 bg-[#fce4e0] p-3 text-sm text-[#c0392b]"
        >
          Vi kunne ikke finde godkendelsen. Den er måske allerede behandlet.
        </p>
      </main>
    );
  }

  return (
    <main className="mx-auto max-w-3xl space-y-5 px-6 py-8 md:px-8">
      <Link href="/store/approvals" className="text-sm text-drs-green-dark hover:underline">
        ← Tilbage til godkendelser
      </Link>

      <header className="space-y-1">
        <h1 className="font-display text-3xl font-bold text-drs-green-dark">
          {approval.subject}
        </h1>
        <p className="text-sm text-drs-gray-light">
          Rejst {formatApprovalAge(approval.createdUtc)}
        </p>
      </header>

      {variance?.exceedsThreshold && (
        <section
          role="region"
          aria-label="Afvigelse over ±10%"
          className="rounded-drs border border-drs-orange bg-drs-orange/10 p-5"
        >
          <div className="flex flex-wrap items-center justify-between gap-2">
            <h2 className="font-display text-lg font-bold text-drs-orange">
              Pant afviger med {formatPercent(variance.percent)}
            </h2>
            <span className="inline-flex items-center rounded-full bg-drs-orange px-3 py-1 text-xs font-semibold text-white">
              Over ±10% tærskel (GAP-001)
            </span>
          </div>
          <dl className="mt-4 grid grid-cols-1 gap-3 text-sm text-drs-gray md:grid-cols-3">
            <VarianceCell label="Forventet">{formatDkk(variance.expectedDkk)}</VarianceCell>
            <VarianceCell label="Registreret">{formatDkk(variance.actualDkk)}</VarianceCell>
            <VarianceCell label="Difference">
              {variance.percent >= 0 ? "+" : "−"}
              {formatDkk(variance.absoluteDkk)}
            </VarianceCell>
          </dl>
        </section>
      )}

      <section className="rounded-drs border border-drs-gray-light/40 bg-white p-5">
        <h2 className="font-display text-lg font-bold text-drs-gray">Baggrund</h2>
        <p className="mt-2 whitespace-pre-wrap text-sm text-drs-gray">{approval.reason}</p>
        {!variance && approval.detail && (
          <pre className="mt-3 overflow-x-auto rounded-md bg-drs-page p-3 text-xs text-drs-gray-light">
            {approval.detail}
          </pre>
        )}
      </section>

      {approval.status !== "pending" && (
        <p className="rounded-md border border-drs-gray-light/40 bg-drs-page p-3 text-sm text-drs-gray">
          Status: <strong>{approval.status}</strong>
          {approval.decisionNote && (
            <>
              {" "}
              — <em>{approval.decisionNote}</em>
            </>
          )}
        </p>
      )}

      {approval.status === "pending" && (canDecide || isRaiser) && (
        <section className="rounded-drs border border-drs-gray-light/40 bg-white p-5">
          <h2 className="font-display text-lg font-bold text-drs-gray">
            {canDecide ? "Din beslutning" : "Træk din anmodning tilbage"}
          </h2>

          <label className="mt-3 block">
            <span className="block text-sm font-semibold text-drs-gray">
              Note {rejectionMode ? "(påkrævet)" : "(valgfri)"}
            </span>
            <textarea
              value={note}
              onChange={(e) => setNote(e.target.value)}
              rows={3}
              className="mt-1 block w-full rounded-drs border border-drs-gray-light px-3 py-2 text-sm text-drs-gray focus:border-drs-green focus:outline-none focus:ring-2 focus:ring-drs-green/30"
              placeholder={
                canDecide
                  ? "Kort begrundelse — synlig for den, der rejste anmodningen."
                  : "Kort forklaring — valgfri."
              }
            />
          </label>

          <div className="mt-4 flex flex-wrap items-center gap-3">
            {canDecide && !rejectionMode && (
              <>
                <button
                  type="button"
                  onClick={onApprove}
                  disabled={approveMutation.isPending}
                  className="rounded-drs bg-drs-green-dark px-5 py-2.5 text-sm font-semibold text-white shadow-sm transition-colors hover:bg-drs-green disabled:cursor-not-allowed disabled:opacity-60"
                >
                  {approveMutation.isPending ? "Godkender …" : "Godkend"}
                </button>
                <button
                  type="button"
                  onClick={() => setRejectionMode(true)}
                  className="rounded-drs border border-[#c0392b] bg-white px-5 py-2.5 text-sm font-semibold text-[#c0392b] transition-colors hover:bg-[#c0392b]/5"
                >
                  Afvis
                </button>
              </>
            )}
            {canDecide && rejectionMode && (
              <>
                <button
                  type="button"
                  onClick={onReject}
                  disabled={rejectMutation.isPending}
                  className="rounded-drs bg-[#c0392b] px-5 py-2.5 text-sm font-semibold text-white shadow-sm transition-colors hover:bg-[#a93127] disabled:cursor-not-allowed disabled:opacity-60"
                >
                  {rejectMutation.isPending ? "Afviser …" : "Bekræft afvisning"}
                </button>
                <button
                  type="button"
                  onClick={() => setRejectionMode(false)}
                  className="rounded-drs border border-drs-gray-light/60 bg-white px-4 py-2.5 text-sm font-semibold text-drs-gray transition-colors hover:border-drs-gray"
                >
                  Fortryd
                </button>
              </>
            )}
            {isRaiser && !canDecide && (
              <button
                type="button"
                onClick={onWithdraw}
                disabled={withdrawMutation.isPending}
                className="rounded-drs border border-drs-gray bg-white px-5 py-2.5 text-sm font-semibold text-drs-gray transition-colors hover:border-drs-green disabled:cursor-not-allowed disabled:opacity-60"
              >
                {withdrawMutation.isPending ? "Trækker tilbage …" : "Træk tilbage"}
              </button>
            )}
          </div>
        </section>
      )}
    </main>
  );
}

function VarianceCell({ label, children }: { label: string; children: React.ReactNode }) {
  return (
    <div className="rounded-md bg-white p-3">
      <dt className="text-xs uppercase tracking-widest text-drs-gray-light">{label}</dt>
      <dd className="mt-1 font-display text-xl font-bold text-drs-gray">{children}</dd>
    </div>
  );
}
