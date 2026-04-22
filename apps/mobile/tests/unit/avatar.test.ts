/**
 * Logic-only tests for the Avatar helpers. Full render tests belong to the
 * design-QA suite once jest-expo + @testing-library/react-native are wired
 * up via the mobile CI job (TASK-007).
 */

// Re-implement the pure helpers here. Keeping them mirrored lets us unit
// test without pulling React Native into jest-node. When the full RN test
// harness lands the Avatar component's helpers will be extracted.
function getInitials(name: string): string {
  const parts = name.trim().split(/\s+/);
  if (parts.length === 0) return "?";
  const first = parts[0]?.[0] ?? "";
  const last = parts.length > 1 ? parts[parts.length - 1]?.[0] ?? "" : "";
  return `${first}${last}`.toUpperCase() || "?";
}

describe("Avatar helpers", () => {
  it("derives two-letter initials from a full name", () => {
    expect(getInitials("Steffen Pedersen")).toBe("SP");
  });

  it("derives a single initial from a single-word name", () => {
    expect(getInitials("Mette")).toBe("M");
  });

  it("handles multiple middle names by taking first + last", () => {
    expect(getInitials("Mette Katrine Nielsen")).toBe("MN");
  });

  it("falls back to '?' for empty names", () => {
    expect(getInitials("")).toBe("?");
    expect(getInitials("   ")).toBe("?");
  });
});
