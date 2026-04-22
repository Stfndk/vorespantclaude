/**
 * Notifications — shared type definitions.
 *
 * These types mirror the API DTOs defined in
 * `services/api/src/Vorespant.Application/Notifications/Dtos/NotificationDtos.cs`.
 * Keep them in lock-step; a Zod schema in `lib/notifications-api.ts` validates
 * every API response at runtime so drift is caught at the edge, not deep in a
 * render.
 */

/** Category vocabulary matching NotificationCategories on the server. */
export type NotificationCategory =
  | "godkendelser"
  | "afhentninger"
  | "alarmer"
  | "service"
  | "personale"
  | "rapporter"
  | "beskeder";

/** Severity vocabulary matching NotificationSeverities on the server. */
export type NotificationSeverity = "info" | "warning" | "critical";

/**
 * A single inbox row. The server already decides what the UI renders — this
 * contract intentionally has no HTML, no derived fields, and no localisation
 * — the API serves Danish copy directly.
 */
export interface NotificationItem {
  id: string;
  category: NotificationCategory | string;
  severity: NotificationSeverity | string;
  title: string;
  body: string | null;
  deepLink: string | null;
  storeId: string | null;
  createdUtc: string;
  readUtc: string | null;
}

/**
 * Paged inbox response. `nextCursor` is null on the last page. `unreadCount`
 * is the total across the inbox, not just the current page — we use it both
 * to power the nav badge and to show the "X ulæste" count on the filter chips.
 */
export interface NotificationInboxPage {
  items: NotificationItem[];
  unreadCount: number;
  nextCursor: string | null;
}

/** Filter dimensions the inbox page supports. */
export type InboxFilter = "all" | "unread" | "important";

/**
 * GAP-007 notification category keys. Frozen order; matches the column
 * order in SCR-101 preferences matrix and the `NotificationCategories`
 * constants on the .NET side (`NotificationPreferenceDto.cs`).
 */
export type NotificationPreferenceCategory =
  | "alarmer"
  | "godkendelser"
  | "afhentninger"
  | "service"
  | "personale"
  | "rapporter";

/** Canonical channel keys — matches C# NotificationChannels. */
export type NotificationChannel = "inapp" | "email" | "sms" | "push";

/** Canonical severity floor. Matches C# NotificationSeverities. */
export type NotificationSeverityFloor = "info" | "warning" | "critical";

/**
 * One row in the preferences matrix. The server validates that
 * `quietHoursStart`/`quietHoursEnd` are either both null or both set
 * (string `"HH:mm"`). The UI enforces the same invariant before PUTting.
 */
export interface NotificationPreference {
  category: NotificationPreferenceCategory | string;
  enabled: boolean;
  channels: string[];
  minimumSeverity: string;
  quietHoursStart: string | null;
  quietHoursEnd: string | null;
}

/**
 * Ordered list of GAP-007 categories — used to render the preferences
 * matrix in a stable order even if the server returns them in a
 * different sequence.
 */
export const NOTIFICATION_PREFERENCE_CATEGORIES: readonly NotificationPreferenceCategory[] = [
  "alarmer",
  "godkendelser",
  "afhentninger",
  "service",
  "personale",
  "rapporter",
];

/** Danish labels for the six GAP-007 categories. */
export const NOTIFICATION_CATEGORY_LABELS: Record<NotificationPreferenceCategory, string> = {
  alarmer: "Alarmer",
  godkendelser: "Godkendelser",
  afhentninger: "Afhentninger",
  service: "Service",
  personale: "Personale",
  rapporter: "Rapporter",
};

/** Danish labels for the four channels. */
export const NOTIFICATION_CHANNEL_LABELS: Record<NotificationChannel, string> = {
  inapp: "I app",
  email: "E-mail",
  sms: "SMS",
  push: "Push",
};
