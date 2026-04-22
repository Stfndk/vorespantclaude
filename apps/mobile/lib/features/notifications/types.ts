/**
 * Wire types for the mobile notifications inbox + preferences (GAP-007).
 *
 * Mirrors the `/api/v1/notifications` endpoints documented at
 * `services/api/docs/api/notifications.md`.
 */

export type NotificationCategory =
  | "alarmer"
  | "godkendelser"
  | "afhentninger"
  | "service"
  | "personale"
  | "rapporter";

export type NotificationSeverity = "info" | "warning" | "critical";

export type NotificationChannel = "inapp" | "email" | "sms" | "push";

export interface InboxItem {
  readonly id: string;
  readonly category: NotificationCategory;
  readonly severity: NotificationSeverity;
  readonly title: string;
  readonly body: string;
  readonly deepLink: string | null;
  readonly storeId: string | null;
  readonly createdUtc: string; // ISO8601
  readonly readUtc: string | null;
}

export interface InboxPage {
  readonly items: readonly InboxItem[];
  readonly unreadCount: number;
  readonly nextCursor: string | null;
}

export interface CategoryPreference {
  readonly category: NotificationCategory;
  readonly enabled: boolean;
  readonly channels: readonly NotificationChannel[];
  readonly minimumSeverity: NotificationSeverity;
  readonly quietHoursStart: string | null; // "HH:MM"
  readonly quietHoursEnd: string | null;
}

export interface PreferencesPayload {
  readonly preferences: readonly CategoryPreference[];
}
