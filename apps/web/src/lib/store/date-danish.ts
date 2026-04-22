/**
 * Danish date/time formatters for the store portal.
 *
 * The Vores Pant product ships in a single locale (da-DK) for the
 * foreseeable future — there's no multi-locale build flag, so the
 * formatters lock the locale + time zone explicitly. Europe/Copenhagen
 * is the store timezone for all of Denmark year-round, so all UI
 * rendering pins to it regardless of where the browser is running
 * (support staff sometimes assist stores from outside DK, and we don't
 * want their clock skew to show up on the store dashboard).
 *
 * All helpers accept either a Date, an ISO string, or `null`/`undefined`.
 * A null input returns an empty string — the callers can decide whether
 * to render a dash or hide the element.
 */

const LOCALE = "da-DK";
const TIME_ZONE = "Europe/Copenhagen";

/**
 * Accept any of: Date | ISO string | null | undefined. Returns the Date
 * or `null`. Invalid strings return `null`, not NaN — so callers don't
 * have to guard against "Invalid Date" strings leaking into the DOM.
 */
function toDate(value: Date | string | null | undefined): Date | null {
  if (value == null) return null;
  if (value instanceof Date) return Number.isNaN(value.getTime()) ? null : value;
  const d = new Date(value);
  return Number.isNaN(d.getTime()) ? null : d;
}

const dateMediumFormatter = new Intl.DateTimeFormat(LOCALE, {
  timeZone: TIME_ZONE,
  day: "numeric",
  month: "long",
  year: "numeric",
});

const dateShortFormatter = new Intl.DateTimeFormat(LOCALE, {
  timeZone: TIME_ZONE,
  day: "2-digit",
  month: "2-digit",
  year: "numeric",
});

const weekdayFormatter = new Intl.DateTimeFormat(LOCALE, {
  timeZone: TIME_ZONE,
  weekday: "long",
});

const timeFormatter = new Intl.DateTimeFormat(LOCALE, {
  timeZone: TIME_ZONE,
  hour: "2-digit",
  minute: "2-digit",
  hour12: false,
});

const dateTimeFormatter = new Intl.DateTimeFormat(LOCALE, {
  timeZone: TIME_ZONE,
  day: "numeric",
  month: "long",
  hour: "2-digit",
  minute: "2-digit",
  hour12: false,
});

/** "21. april 2026" — for card headers and detail metadata. */
export function formatDateMedium(value: Date | string | null | undefined): string {
  const d = toDate(value);
  return d ? dateMediumFormatter.format(d) : "";
}

/** "21.04.2026" — for dense tables and calendar cell badges. */
export function formatDateShort(value: Date | string | null | undefined): string {
  const d = toDate(value);
  return d ? dateShortFormatter.format(d) : "";
}

/** "tirsdag" — for the slot-picker's day groupings. */
export function formatWeekday(value: Date | string | null | undefined): string {
  const d = toDate(value);
  return d ? weekdayFormatter.format(d) : "";
}

/** "14:30" — 24h clock, matches DK convention. */
export function formatTime(value: Date | string | null | undefined): string {
  const d = toDate(value);
  return d ? timeFormatter.format(d) : "";
}

/** "21. april, 14:30" — combined day + time for pickup cards. */
export function formatDateTime(value: Date | string | null | undefined): string {
  const d = toDate(value);
  return d ? dateTimeFormatter.format(d) : "";
}

/**
 * "i dag", "i morgen", "i går" when within 1 day, otherwise delegates
 * to {@link formatDateMedium}. Used by the Today hero card and the
 * upcoming-pickups list to de-emphasise dates that the user can infer
 * from context.
 */
export function formatRelativeDay(value: Date | string | null | undefined): string {
  const d = toDate(value);
  if (!d) return "";

  const today = new Date();
  const startOfDay = (x: Date) => {
    const copy = new Date(x);
    copy.setHours(0, 0, 0, 0);
    return copy;
  };
  const diffDays = Math.round(
    (startOfDay(d).getTime() - startOfDay(today).getTime()) / 86_400_000,
  );

  if (diffDays === 0) return "i dag";
  if (diffDays === 1) return "i morgen";
  if (diffDays === -1) return "i går";
  return formatDateMedium(d);
}

/**
 * Format a slot range like "14:30 – 15:00". Falls back to the single
 * start time when start + end are the same instant (shouldn't happen
 * but we defend against it rather than render "14:30 – 14:30").
 */
export function formatSlotRange(
  start: Date | string | null | undefined,
  end: Date | string | null | undefined,
): string {
  const s = formatTime(start);
  const e = formatTime(end);
  if (!s) return "";
  if (!e || s === e) return s;
  return `${s} – ${e}`;
}

/** `YYYY-MM-DD` in Europe/Copenhagen — used as a URL param for the slot API. */
export function toCopenhagenISODate(value: Date | string | null | undefined): string {
  const d = toDate(value);
  if (!d) return "";

  // Intl.DateTimeFormat with the DK time zone, formatted as numeric parts,
  // and re-assembled as YYYY-MM-DD. Keeps the conversion correct across DST.
  const parts = new Intl.DateTimeFormat("en-CA", {
    timeZone: TIME_ZONE,
    year: "numeric",
    month: "2-digit",
    day: "2-digit",
  }).format(d);
  // en-CA returns YYYY-MM-DD natively; no reshape needed.
  return parts;
}
