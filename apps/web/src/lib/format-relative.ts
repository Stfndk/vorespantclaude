/**
 * Format a UTC timestamp into the short Danish relative label used on
 * notification rows. Matches the approved design's label vocabulary.
 *
 * Rules:
 *   < 60 sec   → "lige nu"
 *   < 60 min   → "X min"  (integer minutes since)
 *   same day   → "HH:mm"  (Europe/Copenhagen local wall clock)
 *   yesterday  → "i går HH:mm"
 *   this week  → "ma 14:08" — weekday short + time
 *   older      → "14. apr" — day + short month, Danish
 *
 * The `now` argument is injected so tests can pin the clock without monkey
 * patching Date.
 */
export function formatRelativeDa(iso: string, now: Date = new Date()): string {
  const then = new Date(iso);
  const diffMs = now.getTime() - then.getTime();
  const diffMin = Math.floor(diffMs / 60_000);

  if (diffMs < 60_000) return "lige nu";
  if (diffMin < 60) return `${diffMin} min`;

  const cphFmt = (d: Date, opts: Intl.DateTimeFormatOptions) =>
    new Intl.DateTimeFormat("da-DK", { timeZone: "Europe/Copenhagen", ...opts }).format(d);

  const sameDay = cphFmt(then, { year: "numeric", month: "2-digit", day: "2-digit" }) ===
    cphFmt(now, { year: "numeric", month: "2-digit", day: "2-digit" });
  if (sameDay) return cphFmt(then, { hour: "2-digit", minute: "2-digit", hour12: false });

  const yesterday = new Date(now);
  yesterday.setDate(yesterday.getDate() - 1);
  const isYesterday = cphFmt(then, { year: "numeric", month: "2-digit", day: "2-digit" }) ===
    cphFmt(yesterday, { year: "numeric", month: "2-digit", day: "2-digit" });
  if (isYesterday) return `i går ${cphFmt(then, { hour: "2-digit", minute: "2-digit", hour12: false })}`;

  const diffDays = (now.getTime() - then.getTime()) / 86_400_000;
  if (diffDays < 7) {
    return `${cphFmt(then, { weekday: "short" })} ${cphFmt(then, {
      hour: "2-digit",
      minute: "2-digit",
      hour12: false,
    })}`;
  }

  return cphFmt(then, { day: "numeric", month: "short" });
}

/**
 * Danish day-header formatter for the inbox list dividers.
 * Produces "I dag · 21. april", "I går · 20. april", "Onsdag · 16. april"
 * (weekday within the last 7 days), or "14. april 2026" (older).
 */
export function formatDayHeaderDa(iso: string, now: Date = new Date()): string {
  const then = new Date(iso);
  const cphFmt = (d: Date, opts: Intl.DateTimeFormatOptions) =>
    new Intl.DateTimeFormat("da-DK", { timeZone: "Europe/Copenhagen", ...opts }).format(d);

  const dayKey = (d: Date) =>
    cphFmt(d, { year: "numeric", month: "2-digit", day: "2-digit" });

  const longDay = cphFmt(then, { day: "numeric", month: "long" });

  if (dayKey(then) === dayKey(now)) return `I dag · ${longDay}`;
  const yesterday = new Date(now);
  yesterday.setDate(yesterday.getDate() - 1);
  if (dayKey(then) === dayKey(yesterday)) return `I går · ${longDay}`;

  const diffDays = (now.getTime() - then.getTime()) / 86_400_000;
  if (diffDays < 7) {
    const weekday = cphFmt(then, { weekday: "long" });
    return `${weekday[0]?.toUpperCase()}${weekday.slice(1)} · ${longDay}`;
  }

  return cphFmt(then, { day: "numeric", month: "long", year: "numeric" });
}
