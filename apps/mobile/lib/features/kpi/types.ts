/**
 * Wire types for the KPI dashboard and trend screens.
 *
 * Mirrors the server-side `StoreKpisDto` / `KpiMetrics` records in
 * `services/api/src/Vorespant.Application/Kpi/Dtos`. The server writes
 * kroner amounts in øre (1 DKK = 100 øre) — formatting for display is
 * the client's job.
 */

export interface KpiMetrics {
  readonly visitsCompleted: number;
  readonly visitsAutoApproved: number;
  readonly visitsEscalated: number;
  readonly visitsCancelled: number;
  readonly rvmAlarmsOpened: number;
  readonly rvmResetsSucceeded: number;
  readonly rvmResetsFailed: number;
  readonly serviceCasesOpened: number;
  readonly serviceCasesResolved: number;
  readonly depositReceiptsCount: number;
  /** Deposits refunded in øre (1/100 DKK). Divide by 100 to display kroner. */
  readonly depositRefundedOre: number;
  readonly activeStaffCount: number;
}

export interface KpiDailyPoint {
  readonly date: string; // YYYY-MM-DD
  readonly metrics: KpiMetrics;
}

export interface StoreKpisDto {
  readonly storeId: string;
  readonly storeName: string;
  readonly from: string; // YYYY-MM-DD
  readonly to: string;
  readonly totals: KpiMetrics;
  readonly today: KpiMetrics;
  readonly dailySeries: readonly KpiDailyPoint[];
}

/** A single metric the mobile dashboard surfaces as a card. */
export type KpiMetricKey =
  | "visitsCompleted"
  | "depositRefundedOre"
  | "rvmAlarmsOpened"
  | "serviceCasesResolved";

export interface KpiWindow {
  readonly from: string; // YYYY-MM-DD
  readonly to: string;
}
