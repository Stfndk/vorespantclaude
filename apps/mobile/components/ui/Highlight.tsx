import { View, Text, StyleSheet } from "react-native";
import { Colors, Radii, Spacing, Type } from "@/constants/theme";

export type HighlightTone =
  | "green"
  | "greenDark"
  | "blue"
  | "orange"
  | "yellow"
  | "purple"
  | "navy";

export type HighlightProps = {
  label: string;
  tone?: HighlightTone;
};

/**
 * DRS "Highlight" pill — a rounded coloured label box. Matches the brand-book
 * component used on wayfinding posters and the portal's action tiles.
 *
 * Unlike {@link Badge}, a Highlight uses larger padding and the full type
 * scale so it works as a standalone call-out (never inline with running text).
 */
export function Highlight({ label, tone = "green" }: HighlightProps) {
  const palette = TONE_PALETTE[tone];
  return (
    <View style={[styles.base, { backgroundColor: palette.bg }]}>
      <Text style={[styles.label, { color: palette.fg }]}>{label}</Text>
    </View>
  );
}

const TONE_PALETTE: Record<HighlightTone, { bg: string; fg: string }> = {
  green: { bg: Colors.drsGreen, fg: Colors.textOnBrand },
  greenDark: { bg: Colors.drsGreenDark, fg: Colors.textOnBrand },
  blue: { bg: Colors.drsBlue, fg: Colors.textOnBrand },
  orange: { bg: Colors.drsOrange, fg: "#1a1a1a" },
  yellow: { bg: Colors.drsYellow, fg: "#1a1a1a" },
  purple: { bg: Colors.drsPurple, fg: Colors.textOnBrand },
  navy: { bg: Colors.drsNavy, fg: Colors.textOnBrand },
};

const styles = StyleSheet.create({
  base: {
    paddingVertical: Spacing.sm,
    paddingHorizontal: Spacing.md,
    borderRadius: Radii.drs,
    alignSelf: "flex-start",
  },
  label: { ...Type.bodyBold },
});
