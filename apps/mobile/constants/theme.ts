/**
 * DRS brand tokens for the mobile app.
 *
 * Single source of truth lives at {@link ../../../UI/designs/design-system.css}.
 * RN has no CSS variables, so the tokens are exported here as plain JS objects.
 * Any change to the web design system must be mirrored here — keep diffs small
 * so the tokens stay 1:1.
 *
 * @remarks
 * - Colours use lowercase hex values, matching the DRS brand file.
 * - Font family defaults to system; `BeVietnamPro` is loaded lazily by
 *   {@link ../lib/fonts.ts} as a Google Fonts substitute for Berthold
 *   Akzidenz Grotesk.
 */

export const Colors = {
  // === DRS Primary Colours ===
  drsGreen: "#93c24c",
  drsGreenDark: "#2b6b32",
  drsBlue: "#009fe3",
  drsGray: "#575756",
  drsGrayLight: "#b0b0b0",

  // === DRS Contrast Colours ===
  drsNavy: "#253783",
  drsPurple: "#7f1f7d",
  drsOrange: "#f47e1f",
  drsYellow: "#f4c83f",

  // === Semantic Aliases ===
  brandPrimary: "#93c24c",
  brandSecondary: "#009fe3",
  brandDark: "#2b6b32",
  textPrimary: "#575756",
  textSecondary: "#7a7a79",
  textOnBrand: "#ffffff",
  surfaceBase: "#ffffff",
  surfacePage: "#f5f5f3",
  surfaceRaised: "#ffffff",
  border: "#b0b0b0",
  success: "#2b6b32",
  info: "#009fe3",
  warning: "#f47e1f",
  error: "#c0392b",
} as const;

export const Radii = {
  sm: 4,
  md: 8,
  /** DRS signature radius = 11px (= 4 mm on A4). */
  drs: 11,
  lg: 16,
  full: 9999,
} as const;

export const Spacing = {
  xs: 4,
  sm: 8,
  md: 16,
  lg: 24,
  xl: 32,
  xxl: 48,
} as const;

export const Type = {
  fontFamily: {
    display: "BeVietnamPro-Bold",
    body: "BeVietnamPro-Regular",
    bodyBold: "BeVietnamPro-Medium",
  },
  display: { fontSize: 28, fontWeight: "700" as const, lineHeight: 34 },
  title: { fontSize: 20, fontWeight: "600" as const, lineHeight: 26 },
  body: { fontSize: 16, fontWeight: "400" as const, lineHeight: 22 },
  bodyBold: { fontSize: 16, fontWeight: "600" as const, lineHeight: 22 },
  caption: { fontSize: 12, fontWeight: "400" as const, lineHeight: 16 },
  label: { fontSize: 14, fontWeight: "500" as const, lineHeight: 18 },
} as const;

export const Shadows = {
  /**
   * Low elevation. Android uses `elevation`; iOS uses shadow tokens. Spread both
   * — RN picks the platform-appropriate properties.
   */
  sm: {
    shadowColor: "#575756",
    shadowOffset: { width: 0, height: 1 },
    shadowOpacity: 0.08,
    shadowRadius: 3,
    elevation: 1,
  },
  md: {
    shadowColor: "#575756",
    shadowOffset: { width: 0, height: 4 },
    shadowOpacity: 0.1,
    shadowRadius: 12,
    elevation: 3,
  },
  lg: {
    shadowColor: "#575756",
    shadowOffset: { width: 0, height: 8 },
    shadowOpacity: 0.14,
    shadowRadius: 24,
    elevation: 6,
  },
} as const;

export const Theme = {
  colors: Colors,
  radii: Radii,
  spacing: Spacing,
  type: Type,
  shadows: Shadows,
} as const;

export type AppTheme = typeof Theme;
