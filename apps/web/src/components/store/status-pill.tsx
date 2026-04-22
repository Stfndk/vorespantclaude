import type { ServiceCaseStatus } from "@/types/rvm";
import type { VisitStatus } from "@/types/visits";

/**
 * Props for {@link StatusPill}.
 */
export interface StatusPillProps {
  /** The status string from either the visits API or the service-cases API. */
  status: VisitStatus | ServiceCaseStatus | string;
  /** Optional Danish label override. */
  label?: string;
}

/**
 * Colour/label mappings for every status that appears in the store surface.
 *
 * Both visit statuses and service-case statuses share this component so the
 * Today dashboard can render "Planlagt" / "I gang" consistently regardless
 * of the underlying DTO. The visit status vocabulary is defined in
 * `Vorespant.Domain.Visits.VisitStatus`; the case status vocabulary in
 * `Vorespant.Domain.ServiceCases.ServiceCaseStatus`. Both are lowercased
 * on the way out of the API.
 */
const STATUS_MAP: Record<
  string,
  { bg: string; fg: string; label: string }
> = {
  // Visit statuses
  requested: { bg: "bg-[#fdeddd]", fg: "text-[#f47e1f]", label: "Afventer" },
  approved: { bg: "bg-[#dff3fb]", fg: "text-drs-blue", label: "Godkendt" },
  autoapproved: { bg: "bg-[#eaf5d6]", fg: "text-drs-green-dark", label: "Auto-godkendt" },
  scheduled: { bg: "bg-[#eaf5d6]", fg: "text-drs-green-dark", label: "Planlagt" },
  cancelled: { bg: "bg-[#f1f1ef]", fg: "text-drs-gray", label: "Aflyst" },
  completed: { bg: "bg-[#e4e4e2]", fg: "text-drs-gray", label: "Afsluttet" },

  // Service-case statuses
  open: { bg: "bg-[#fce4e0]", fg: "text-[#c0392b]", label: "Åben" },
  "in-progress": { bg: "bg-[#fdeddd]", fg: "text-[#f47e1f]", label: "I gang" },
  escalated: { bg: "bg-[#c0392b]", fg: "text-white", label: "Eskaleret" },
  resolved: { bg: "bg-[#eaf5d6]", fg: "text-drs-green-dark", label: "Løst" },
  closed: { bg: "bg-[#f1f1ef]", fg: "text-drs-gray", label: "Lukket" },
};

/**
 * Inline status pill for the store surface. One component, two DTO
 * vocabularies — keeps visual treatment identical whether we're showing
 * a visit row or a service-case row.
 */
export function StatusPill({ status, label }: StatusPillProps) {
  const key = status?.toLowerCase() ?? "";
  const entry = STATUS_MAP[key] ?? {
    bg: "bg-drs-gray-light/30",
    fg: "text-drs-gray",
    label: status ?? "—",
  };

  return (
    <span
      className={`inline-flex items-center rounded-md px-2 py-0.5 text-xs font-semibold ${entry.bg} ${entry.fg}`}
    >
      {label ?? entry.label}
    </span>
  );
}
