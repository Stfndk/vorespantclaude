import clsx from "clsx";

/**
 * The small rounded square icon tile on the left of every notification row.
 * Colour and pictogram are chosen from `category` + `severity`, using the DRS
 * palette tokens defined in `tailwind.config.ts`.
 *
 * Mapping mirrors the approved design `UI/designs/SCR-100-notifications-inbox.html`:
 *   - critical  → red
 *   - warning   → orange
 *   - info      → blue
 *   - rapporter → dark green (finished / success-y)
 *   - personale → gray
 *   - fallback  → gray
 */
export interface NotificationIconProps {
  category: string;
  severity: string;
}

type Tone = "critical" | "warning" | "info" | "ok" | "staff";

function pickTone(category: string, severity: string): Tone {
  const sev = severity.toLowerCase();
  if (sev === "critical") return "critical";
  if (sev === "warning") return "warning";
  if (category === "rapporter") return "ok";
  if (category === "personale") return "staff";
  return "info";
}

const tone: Record<Tone, string> = {
  critical: "bg-[#c0392b] text-white",
  warning: "bg-drs-orange text-white",
  info: "bg-drs-blue text-white",
  ok: "bg-drs-green-dark text-white",
  staff: "bg-drs-gray text-white",
};

function Pictogram({ variant }: { variant: Tone }) {
  // 18px stroked pictograms matching the approved design.
  const stroke = "currentColor";
  const w = 18;
  switch (variant) {
    case "critical":
      return (
        <svg width={w} height={w} viewBox="0 0 24 24" fill="none" stroke={stroke} strokeWidth={2} aria-hidden>
          <path d="M10.29 3.86 1.82 18a2 2 0 0 0 1.71 3h16.94a2 2 0 0 0 1.71-3L13.71 3.86a2 2 0 0 0-3.42 0z" />
          <line x1="12" y1="9" x2="12" y2="13" />
          <line x1="12" y1="17" x2="12.01" y2="17" />
        </svg>
      );
    case "warning":
      return (
        <svg width={w} height={w} viewBox="0 0 24 24" fill="none" stroke={stroke} strokeWidth={2} aria-hidden>
          <circle cx="12" cy="12" r="10" />
          <path d="M12 6v6l4 2" />
        </svg>
      );
    case "ok":
      return (
        <svg width={w} height={w} viewBox="0 0 24 24" fill="none" stroke={stroke} strokeWidth={2.5} aria-hidden>
          <polyline points="20 6 9 17 4 12" />
        </svg>
      );
    case "staff":
      return (
        <svg width={w} height={w} viewBox="0 0 24 24" fill="none" stroke={stroke} strokeWidth={2} aria-hidden>
          <path d="M20 21v-2a4 4 0 0 0-4-4H8a4 4 0 0 0-4 4v2" />
          <circle cx="12" cy="7" r="4" />
        </svg>
      );
    default:
      return (
        <svg width={w} height={w} viewBox="0 0 24 24" fill="none" stroke={stroke} strokeWidth={2} aria-hidden>
          <rect x="3" y="4" width="18" height="18" rx="2" />
          <line x1="16" y1="2" x2="16" y2="6" />
          <line x1="8" y1="2" x2="8" y2="6" />
        </svg>
      );
  }
}

/**
 * Round-cornered 38×38 icon tile rendered with DRS palette.
 * `flex-shrink-0` keeps the tile square even when the body column is long.
 */
export function NotificationIcon({ category, severity }: NotificationIconProps) {
  const variant = pickTone(category, severity);
  return (
    <div
      className={clsx(
        "flex h-[38px] w-[38px] flex-shrink-0 items-center justify-center rounded-[10px]",
        tone[variant],
      )}
      aria-hidden
    >
      <Pictogram variant={variant} />
    </div>
  );
}
