import { Colors, Radii, Spacing, Type, Theme } from "@/constants/theme";

describe("DRS theme tokens", () => {
  it("uses the DRS primary green as documented in the brand file", () => {
    expect(Colors.drsGreen).toBe("#93c24c");
    expect(Colors.drsGreenDark).toBe("#2b6b32");
  });

  it("exposes the DRS signature 11px radius", () => {
    expect(Radii.drs).toBe(11);
  });

  it("uses an 8 px spacing base scale", () => {
    expect(Spacing.xs).toBe(4);
    expect(Spacing.sm).toBe(8);
    expect(Spacing.md).toBe(16);
    expect(Spacing.lg).toBe(24);
    expect(Spacing.xl).toBe(32);
  });

  it("maps semantic colours back to DRS primitives", () => {
    expect(Colors.brandPrimary).toBe(Colors.drsGreen);
    expect(Colors.brandDark).toBe(Colors.drsGreenDark);
    expect(Colors.brandSecondary).toBe(Colors.drsBlue);
  });

  it("exposes a Theme aggregate carrying all token groups", () => {
    expect(Theme.colors).toBe(Colors);
    expect(Theme.radii).toBe(Radii);
    expect(Theme.spacing).toBe(Spacing);
    expect(Theme.type).toBe(Type);
  });
});
