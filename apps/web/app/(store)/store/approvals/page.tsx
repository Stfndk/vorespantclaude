"use client";

import Link from "next/link";
import { useMemo } from "react";
import { useTokenClaims } from "@/lib/auth/use-auth";
import { storeRoleAtLeast } from "@/lib/auth/role-guards";
import { usePendingApprovals } from "@/hooks/use-approvals";
import { approvalVariance, formatApprovalAge } from "@/lib/approvals-format";
import type { ApprovalItem } from "@/types/approvals";

/**
 * SCR-060 — Approvals inbox (store context).
 *
 * Role-gated to Købmand or higher — the only roles who can decide an
 * approval. Butikspersonale and Butikschef can raise approvals (e.g. a
 * deposit variance outside ±10%) but cannot approve them, so we show a
 * friendly read-only state instead of a hard deny.
 *
 * The page reads directly from the pending cache. Drilling into a row goes
 * to `/store/approvals/[id]`, which pulls the same cached row — no second
 * request needed unless the cache is cold.
 */
export default function StoreApprovalsInboxPage() {
  const claims = useTokenClaims();
  const canDecide = storeRoleAtLeast(claims, "Købmand");

  const { data, isLoading, error } = usePendingApprovals(50);

  const { items, summary } = useMemo(() => {
    if (!data) return { items: [] as ApprovalItem[], summary: null };
    return { items: data.items, summary: data.summary };
  }, [data]);

  return (
    <main className="mx-auto max-w-4xl space-y-6 px-6 py-8 md:px-8">
      <header className="flex items-end justify-between">
        <div>
          <h1 className="font-display text-3xl font-bold text-drs-green-dark">Godkendelser</h1>
          <p className="mt-1 text-sm text-drs-gray-light">
            {summary && summary.pendingCount > 0
              ? `${summary.pendingCount} venter på godkendelse${
                  summary.oldestPendingUtc
                    ? ` — ældste venter siden ${formatApprovalAge(summary.oldestPendingUtc)}`
                    : ""
                }`
              : "Ingen godkendelser venter — alt er under kontrol."}
          </p>
        </div>
      </header>

      {!canDecide && (
        <p
          role="note"
          className="rounded-drs border border-drs-blue/30 bg-drs-blue/5 p-3 text-sm text-drs-gray"
        >
          Du kan se dine egne godkendelser, men det er købmanden eller
          butikschefen, der tager beslutningen. Dine anmodninger vises med
          status <strong>afventer</strong>.
        </p>
      )}

      {isLoading && (
        <div className="space-y-2" aria-busy="true">
          {[0, 1, 2].map((i) => (
            <div key={i} className="h-24 animate-pulse rounded-lg bg-drs-page" />
          ))}
        </div>
      )}

      {error && (
        <p
          role="alert"
          className="rounded-md border border-[#c0392b]/40 bg-[#fce4e0] p-3 text-sm text-[#c0392b]"
        >
          Kunne ikke indlæse godkendelser. Prøv igen om lidt.
        </p>
      )}

      {!isLoading && items.length === 0 && !error && (
        <p className="rounded-md border border-dashed border-drs-gray-light bg-white p-8 text-center text-drs-gray">
          Ingen godkendelser venter.
        </p>
      )}

      <ul className="space-y-2">
        {items.map((approval) => (
          <ApprovalRow key={approval.id} approval={approval} />
        ))}
      </ul>
    </main>
  );
}

/**
 * Inbox row. The GAP-001 variance banner (±10% deposit deviation) is
 * rendered as a pill on the right — helps the decider scan for the outlier
 * cases without opening every row.
 */
function ApprovalRow({ approval }: { approval: ApprovalItem }) {
  const variance = approvalVariance(approval);
  const tripped = variance?.exceedsThreshold ?? false;
  return (
    <li>
      <Link
        href={`/store/approvals/${approval.id}`}
        className="flex flex-wrap items-start gap-3 rounded-lg border border-drs-gray-light/30 bg-white p-4 transition-colors hover:border-drs-green focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-drs-green"
        style={{
          borderLeftWidth: 4,
          borderLeftColor: tripped ? "#f47e1f" : "#93c24c",
        }}
      >
        <div className="min-w-0 flex-1">
          <div className="flex items-baseline justify-between gap-2">
            <p className="truncate font-bold text-drs-gray">{approval.subject}</p>
            <span className="shrink-0 text-xs text-drs-gray-light">
              {formatApprovalAge(approval.createdUtc)}
            </span>
          </div>
          <p className="mt-1 line-clamp-2 text-sm text-drs-gray-light">{approval.reason}</p>
        </div>

        {tripped && variance && (
          <span
            aria-label={`Afviger ${variance.percent >= 0 ? "over" : "under"} 10 procent`}
            className="inline-flex items-center gap-1 rounded-full bg-drs-orange/15 px-3 py-1 text-xs font-semibold text-drs-orange"
          >
            ±10% overskredet
          </span>
        )}
      </Link>
    </li>
  );
}
