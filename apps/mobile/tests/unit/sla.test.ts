import { formatRemaining, slaState } from "@/lib/features/sla";

const NOW = Date.parse("2026-04-21T10:00:00.000Z");

function iso(offsetMs: number): string {
  return new Date(NOW + offsetMs).toISOString();
}

describe("sla.slaState", () => {
  it("returns 'none' when the deadline is null", () => {
    expect(slaState(null, NOW)).toBe("none");
  });

  it("returns 'none' when the deadline is unparseable", () => {
    expect(slaState("not-a-date", NOW)).toBe("none");
  });

  it("returns 'breach' when the deadline has passed", () => {
    expect(slaState(iso(-60_000), NOW)).toBe("breach");
    expect(slaState(iso(-60 * 60 * 1000), NOW)).toBe("breach");
  });

  it("returns 'warning' for ≤ 15 minutes remaining", () => {
    expect(slaState(iso(15 * 60 * 1000), NOW)).toBe("warning");
    expect(slaState(iso(5 * 60 * 1000), NOW)).toBe("warning");
    expect(slaState(iso(1), NOW)).toBe("warning");
  });

  it("returns 'ok' for > 15 minutes remaining", () => {
    expect(slaState(iso(15 * 60 * 1000 + 1), NOW)).toBe("ok");
    expect(slaState(iso(3 * 60 * 60 * 1000), NOW)).toBe("ok");
  });
});

describe("sla.formatRemaining", () => {
  it("returns '' for a null deadline", () => {
    expect(formatRemaining(null, NOW)).toBe("");
  });

  it("returns '' for an unparseable deadline", () => {
    expect(formatRemaining("nope", NOW)).toBe("");
  });

  it("formats < 1 h as 'X min tilbage'", () => {
    expect(formatRemaining(iso(11 * 60 * 1000), NOW)).toBe("11 min tilbage");
    expect(formatRemaining(iso(59 * 60 * 1000), NOW)).toBe("59 min tilbage");
  });

  it("formats > 1 h as 'Xt Ymin tilbage'", () => {
    expect(formatRemaining(iso((3 * 60 + 40) * 60 * 1000), NOW)).toBe(
      "3t 40min tilbage",
    );
    expect(formatRemaining(iso(2 * 60 * 60 * 1000), NOW)).toBe(
      "2t 0min tilbage",
    );
  });

  it("formats a breach as 'X min overskredet'", () => {
    expect(formatRemaining(iso(-3 * 60 * 1000), NOW)).toBe(
      "3 min overskredet",
    );
  });

  it("formats a long breach as 'Xt Ymin overskredet'", () => {
    expect(formatRemaining(iso(-((1 * 60 + 20) * 60 * 1000)), NOW)).toBe(
      "1t 20min overskredet",
    );
  });
});
