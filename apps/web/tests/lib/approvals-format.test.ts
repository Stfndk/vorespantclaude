import { describe, expect, it } from "vitest";
import type { ApprovalItem } from "@/types/approvals";
import {
  approvalVariance,
  formatApprovalAge,
  formatDkk,
  formatPercent,
  parseApprovalVariance,
} from "@/lib/approvals-format";

/**
 * approvals-format — pure helpers that render GAP-001 variance + Danish
 * relative time on SCR-060 + SCR-061. Any drift here changes the numbers
 * and copy the Købmand sees for every approval, so each scenario is named
 * after the rule it protects.
 */

describe("parseApprovalVariance", () => {
  it("returns null for null / empty detail", () => {
    expect(parseApprovalVariance(null)).toBeNull();
    expect(parseApprovalVariance("")).toBeNull();
  });

  it("returns null for malformed JSON", () => {
    expect(parseApprovalVariance("{not-json")).toBeNull();
  });

  it("returns null for non-variance kinds", () => {
    expect(
      parseApprovalVariance(
        JSON.stringify({ kind: "staff-invite", expectedDkk: 1, actualDkk: 1 }),
      ),
    ).toBeNull();
  });

  it("parses a fully-populated variance payload", () => {
    const detail = JSON.stringify({
      kind: "deposit-variance",
      expectedDkk: 1000,
      actualDkk: 1200,
      percent: 20,
    });
    const variance = parseApprovalVariance(detail);
    expect(variance).not.toBeNull();
    expect(variance!.expectedDkk).toBe(1000);
    expect(variance!.actualDkk).toBe(1200);
    expect(variance!.percent).toBe(20);
    expect(variance!.absoluteDkk).toBe(200);
    expect(variance!.exceedsThreshold).toBe(true);
  });

  it("accepts percent as a numeric string (backend has flipped between the two)", () => {
    const detail = JSON.stringify({
      kind: "deposit-variance",
      expectedDkk: 500,
      actualDkk: 460,
      percent: "-8",
    });
    const variance = parseApprovalVariance(detail);
    expect(variance).not.toBeNull();
    expect(variance!.percent).toBe(-8);
    expect(variance!.exceedsThreshold).toBe(false);
  });

  it("derives percent from expected+actual when missing", () => {
    const detail = JSON.stringify({
      kind: "deposit-variance",
      expectedDkk: 1000,
      actualDkk: 1150,
    });
    const variance = parseApprovalVariance(detail);
    expect(variance).not.toBeNull();
    expect(variance!.percent).toBeCloseTo(15, 5);
    expect(variance!.absoluteDkk).toBe(150);
    expect(variance!.exceedsThreshold).toBe(true);
  });

  it("returns null when expected is 0 and percent must be derived (divide-by-zero)", () => {
    const detail = JSON.stringify({
      kind: "deposit-variance",
      expectedDkk: 0,
      actualDkk: 120,
    });
    expect(parseApprovalVariance(detail)).toBeNull();
  });

  it("returns null when expectedDkk / actualDkk are missing", () => {
    expect(
      parseApprovalVariance(
        JSON.stringify({ kind: "deposit-variance", percent: 12 }),
      ),
    ).toBeNull();
  });

  it("treats exactly ±10% as within threshold (strict > 10 rule)", () => {
    const exactlyTen = parseApprovalVariance(
      JSON.stringify({
        kind: "deposit-variance",
        expectedDkk: 100,
        actualDkk: 110,
        percent: 10,
      }),
    );
    expect(exactlyTen!.exceedsThreshold).toBe(false);

    const justOver = parseApprovalVariance(
      JSON.stringify({
        kind: "deposit-variance",
        expectedDkk: 100,
        actualDkk: 110.5,
        percent: 10.5,
      }),
    );
    expect(justOver!.exceedsThreshold).toBe(true);
  });

  it("flags negative variance (underdeposit) the same way as positive", () => {
    const variance = parseApprovalVariance(
      JSON.stringify({
        kind: "deposit-variance",
        expectedDkk: 1000,
        actualDkk: 850,
        percent: -15,
      }),
    );
    expect(variance!.percent).toBe(-15);
    expect(variance!.absoluteDkk).toBe(150);
    expect(variance!.exceedsThreshold).toBe(true);
  });
});

describe("approvalVariance", () => {
  it("threads the approval.detail into parseApprovalVariance", () => {
    const approval: ApprovalItem = {
      id: "a1",
      storeId: "s1",
      subject: "Deposit variance",
      reason: "12% over forventet",
      detail: JSON.stringify({
        kind: "deposit-variance",
        expectedDkk: 500,
        actualDkk: 560,
        percent: 12,
      }),
      status: "pending",
      raisedByUserId: "u1",
      decidedByUserId: null,
      decisionNote: null,
      createdUtc: "2026-04-22T06:00:00Z",
      decidedUtc: null,
    };
    const variance = approvalVariance(approval);
    expect(variance!.percent).toBe(12);
    expect(variance!.exceedsThreshold).toBe(true);
  });

  it("returns null when the approval has no detail", () => {
    const approval: ApprovalItem = {
      id: "a1",
      storeId: "s1",
      subject: "",
      reason: "",
      detail: null,
      status: "pending",
      raisedByUserId: "u1",
      decidedByUserId: null,
      decisionNote: null,
      createdUtc: "2026-04-22T06:00:00Z",
      decidedUtc: null,
    };
    expect(approvalVariance(approval)).toBeNull();
  });
});

describe("formatDkk", () => {
  it("renders a Danish DKK amount with thousands separator and 2 decimals", () => {
    // Intl uses NBSPs inside currency strings — match by substring
    // rather than exact whitespace to stay tolerant across engines.
    const formatted = formatDkk(1240.5);
    expect(formatted).toMatch(/1\.240,50/);
    expect(formatted).toMatch(/kr\.?/);
  });

  it("renders negative amounts with a leading minus", () => {
    const formatted = formatDkk(-500);
    expect(formatted).toMatch(/[−-]/);
    expect(formatted).toMatch(/500,00/);
  });

  it("falls back to an em-dash for non-finite inputs", () => {
    expect(formatDkk(Number.NaN)).toBe("—");
    expect(formatDkk(Number.POSITIVE_INFINITY)).toBe("—");
  });
});

describe("formatPercent", () => {
  it("renders positive percents with '+' prefix and 1 decimal", () => {
    expect(formatPercent(12.1)).toBe("+12,1 %");
    expect(formatPercent(0.1)).toBe("+0,1 %");
  });

  it("renders negative percents with a U+2212 minus sign (not a hyphen)", () => {
    expect(formatPercent(-8.4)).toBe("\u22128,4 %");
  });

  it("renders zero without a sign prefix", () => {
    expect(formatPercent(0)).toBe("0,0 %");
  });

  it("rounds to one decimal", () => {
    expect(formatPercent(12.05)).toBe("+12,1 %");
    expect(formatPercent(12.04)).toBe("+12,0 %");
  });

  it("falls back to an em-dash for non-finite percent", () => {
    expect(formatPercent(Number.NaN)).toBe("—");
  });
});

describe("formatApprovalAge", () => {
  const now = new Date("2026-04-22T12:00:00Z");

  it("returns 'netop nu' for less than a minute ago", () => {
    expect(formatApprovalAge("2026-04-22T11:59:30Z", now)).toBe("netop nu");
    expect(formatApprovalAge("2026-04-22T12:00:00Z", now)).toBe("netop nu");
  });

  it("returns 'netop nu' for timestamps slightly in the future (clock skew)", () => {
    expect(formatApprovalAge("2026-04-22T12:00:30Z", now)).toBe("netop nu");
  });

  it("renders minutes in Danish abbreviation", () => {
    expect(formatApprovalAge("2026-04-22T11:45:00Z", now)).toBe(
      "for 15 min. siden",
    );
    expect(formatApprovalAge("2026-04-22T11:01:00Z", now)).toBe(
      "for 59 min. siden",
    );
  });

  it("renders singular 'time' vs plural 'timer' correctly", () => {
    expect(formatApprovalAge("2026-04-22T11:00:00Z", now)).toBe(
      "for 1 time siden",
    );
    expect(formatApprovalAge("2026-04-22T09:00:00Z", now)).toBe(
      "for 3 timer siden",
    );
  });

  it("renders 'i går' for exactly one day ago", () => {
    expect(formatApprovalAge("2026-04-21T12:00:00Z", now)).toBe("i går");
  });

  it("renders multi-day ages up to a week", () => {
    expect(formatApprovalAge("2026-04-19T12:00:00Z", now)).toBe(
      "for 3 dage siden",
    );
    expect(formatApprovalAge("2026-04-17T12:00:00Z", now)).toBe(
      "for 5 dage siden",
    );
  });

  it("renders weeks (singular + plural) past 7 days", () => {
    expect(formatApprovalAge("2026-04-15T12:00:00Z", now)).toBe(
      "for 1 uge siden",
    );
    expect(formatApprovalAge("2026-04-01T12:00:00Z", now)).toBe(
      "for 3 uger siden",
    );
  });

  it("returns 'ukendt' for invalid ISO inputs", () => {
    expect(formatApprovalAge("not-a-date", now)).toBe("ukendt");
  });
});
