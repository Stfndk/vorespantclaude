import { View, Text, StyleSheet } from "react-native";
import { Colors, Radii, Spacing, Type } from "@/constants/theme";

export type BadgeTone = "neutral" | "brand" | "info" | "success" | "warning" | "danger";

export type BadgeProps = {
  label: string;
  tone?: BadgeTone;
  /** When true, renders a filled chip; otherwise renders a subtle outline. */
  solid?: boolean;
};

/**
 * Small status marker. Used for severity on alarms, state tags on pickups,
 * and as the unread counter on the notifications tab.
 */
export function Badge({ label, tone = "neutral", solid = true }: BadgeProps) {
  const palette = TONE_PALETTE[tone];
  return (
    <View
      style={[
        styles.base,
        {
          backgroundColor: solid ? palette.bg : "transparent",
          borderColor: palette.border,
        },
      ]}
      accessibilityRole="text"
    >
      <Text style={[styles.label, { color: solid ? palette.fgSolid : palette.fgOutline }]}>
        {label}
      </Text>
    </View>
  );
}

const TONE_PALETTE: Record<
  BadgeTone,
  { bg: string; border: string; fgSolid: string; fgOutline: string }
> = {
  neutral: {
    bg: Colors.surfacePage,
    border: Colors.border,
    fgSolid: Colors.textPrimary,
    fgOutline: Colors.textPrimary,
  },
  brand: {
    bg: Colors.drsGreen,
    border: Colors.drsGreen,
    fgSolid: Colors.textOnBrand,
    fgOutline: Colors.drsGreenDark,
  },
  info: {
    bg: Colors.drsBlue,
    border: Colors.drsBlue,
    fgSolid: Colors.textOnBrand,
    fgOutline: Colors.drsBlue,
  },
  success: {
    bg: Colors.drsGreenDark,
    border: Colors.drsGreenDark,
    fgSolid: Colors.textOnBrand,
    fgOutline: Colors.drsGreenDark,
  },
  warning: {
    bg: Colors.drsOrange,
    border: Colors.drsOrange,
    fgSolid: "#1a1a1a",
    fgOutline: Colors.drsOrange,
  },
  danger: {
    bg: Colors.error,
    border: Colors.error,
    fgSolid: Colors.textOnBrand,
    fgOutline: Colors.error,
  },
};

const styles = StyleSheet.create({
  base: {
    paddingVertical: 2,
    paddingHorizontal: Spacing.sm,
    borderRadius: Radii.full,
    borderWidth: 1,
    alignSelf: "flex-start",
  },
  label: { ...Type.caption, fontWeight: "600" },
});
