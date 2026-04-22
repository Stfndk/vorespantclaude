import { View, StyleSheet } from "react-native";
import type { ViewProps } from "react-native";
import { Colors, Radii, Spacing, Shadows } from "@/constants/theme";

export type CardProps = ViewProps & {
  /** Disables the default padding. Use when the card contains list rows. */
  flush?: boolean;
  /** Visual elevation. `flat` has no shadow; `raised` uses the md shadow token. */
  elevation?: "flat" | "raised";
};

/**
 * Base card component — 11 px DRS radius, white surface, optional elevation.
 * Used as the layout primitive for KpiCard, StatCard, ListItem groupings,
 * and any "panel" in the mobile UI.
 */
export function Card({ flush = false, elevation = "raised", style, children, ...rest }: CardProps) {
  return (
    <View
      style={[
        styles.base,
        elevation === "raised" ? Shadows.md : undefined,
        !flush && styles.padded,
        style,
      ]}
      {...rest}
    >
      {children}
    </View>
  );
}

const styles = StyleSheet.create({
  base: {
    backgroundColor: Colors.surfaceRaised,
    borderRadius: Radii.drs,
    borderWidth: 1,
    borderColor: Colors.border,
    overflow: "hidden",
  },
  padded: { padding: Spacing.md },
});
