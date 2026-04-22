import type { RvmAlarmSeverity } from "@/types/rvm";

/**
 * Props for {@link AlarmSeverityPill}.
 */
export interface AlarmSeverityPillProps {
  /** Severity string emitted by the API (lowercased: "p1"|"p2"|"p3"). */
  severity: RvmAlarmSeverity | string;
  /** Optional override label (defaults to the severity code uppercased). */
  label?: string;
  /** When true, the pill uses a larger, more prominent treatment — useful in detail headers. */
  emphasis?: boolean;
}

/**
 * Coloured severity pill for the alarm list + detail pages.
 *
 * Mirrors the mobile app's colour convention exactly:
 *   - P1 → red     (#c0392b) — service-affecting, immediate attention
 *   - P2 → orange  (#f47e1f) — degraded, attend today
 *   - P3 → yellow  (#f4c83f, dark text) — informational / deferred
 *
 * Unknown severities fall through to a muted grey pill so we never render
 * a blank badge when the API adds a new severity we haven't taught the
 * UI about.
 */
export function AlarmSeverityPill({
  severity,
  label,
  emphasis = false,
}: AlarmSeverityPillProps) {
  const normalized = severity?.toLowerCase() as RvmAlarmSeverity;

  const { bg, fg, text } = (() => {
    switch (normalized) {
      case "p1":
        return { bg: "bg-[#c0392b]", fg: "text-white", text: "P1" };
      case "p2":
        return { bg: "bg-[#f47e1f]", fg: "text-white", text: "P2" };
      case "p3":
        return { bg: "bg-[#f4c83f]", fg: "text-[#4a3b00]", text: "P3" };
      default:
        return {
          bg: "bg-drs-gray-light",
          fg: "text-white",
          text: severity?.toUpperCase() ?? "—",
        };
    }
  })();

  const size = emphasis
    ? "h-8 min-w-[2.25rem] text-sm"
    : "h-6 min-w-[1.5rem] text-xs";

  return (
    <span
      className={`inline-flex items-center justify-center rounded-full px-2 font-bold ${size} ${bg} ${fg}`}
      aria-label={`Alvorsgrad ${text}`}
    >
      {label ?? text}
    </span>
  );
}
