/**
 * Wire types for the pickup (afhentning) flow — list + detail + count + sign-off.
 */

export type PickupStatus =
  | "scheduled"
  | "en-route"
  | "arrived"
  | "counting"
  | "signed-off"
  | "disputed";

export type RvmFraction = "plast" | "daaser" | "glas" | "mixed";

export interface CsBox {
  readonly id: string; // CS-F-NNNN
  readonly rvmId: string;
  readonly fraction: RvmFraction;
  readonly expectedUnits: number;
  readonly lastEmptyAt: string | null;
}

export interface PickupDetail {
  readonly id: string;
  readonly slot: {
    readonly startsAt: string;
    readonly endsAt: string;
    readonly weekday: string; // localised label
  };
  readonly status: PickupStatus;
  readonly route: string;
  readonly driver: {
    readonly initials: string;
    readonly name: string;
    readonly phone: string;
    readonly vehicle: string;
    readonly etaLabel: string | null;
  };
  readonly boxes: readonly CsBox[];
  readonly booking: {
    readonly prePayment: string; // "DKK 28.420 · ref. Navision 4008211"
    readonly routeProgress: string; // "3 af 5 stop udført"
    readonly contact: string;
    readonly mode: string; // "Auto-godkendt · 48 t varsel"
  };
}

export interface BoxCount {
  readonly boxId: string;
  readonly counted: number;
  readonly note?: string;
}

export interface CountsPayload {
  readonly pickupId: string;
  readonly counts: readonly BoxCount[];
}

export interface SignOffRequest {
  readonly pickupId: string;
  readonly signerName: string;
  readonly signaturePngBase64: string;
  readonly acceptanceRef: string;
}

export interface SignOffResponse {
  readonly receiptId: string;
  readonly signedAt: string;
  readonly totalUnits: number;
  readonly variancePercent: number;
}
