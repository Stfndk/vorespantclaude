import { View, Text, StyleSheet } from "react-native";
import { Colors, Radii, Spacing, Type } from "@/constants/theme";

export type SlaProgressBarProps = {
  /** SLA percentage, 0–100. Values outside the range are clamped. */
  percent: number;
  /** Optional label — usually the SLA name (e.g. "Service-alarmer < 24t"). */
  label?: string;
  /** Threshold below which the bar turns amber. Defaults to 95. */
  warnAt?: number;
  /** Threshold below which the bar turns red. Defaults to 90. */
  failAt?: number;
};

/**
 * Horizontal SLA progress bar with DRS-style colour buckets.
 * Used on Today (SCR-003) and the KPI dashboard (SCR-040/041).
 *
 * Colour semantics:
 * - ≥ `warnAt`  → DRS green (target met)
 * - ≥ `failAt`  → DRS orange (at risk)
 * - <  `failAt` → red (SLA breach)
 */
export function SlaProgressBar({
  percent,
  label,
  warnAt = 95,
  failAt = 90,
}: SlaProgressBarProps) {
  const clamped = Math.max(0, Math.min(100, percent));
  const color =
    clamped >= warnAt
      ? Colors.drsGreenDark
      : clamped >= failAt
      ? Colors.drsOrange
      : Colors.error;

  return (
    <View
      accessible
      accessibilityRole="progressbar"
      accessibilityValue={{ min: 0, max: 100, now: Math.round(clamped) }}
      accessibilityLabel={label ?? `SLA ${Math.round(clamped)} procent`}
    >
      {label ? (
        <View style={styles.header}>
          <Text style={styles.label}>{label}</Text>
          <Text style={[styles.value, { color }]}>{Math.round(clamped)}%</Text>
        </View>
      ) : null}
      <View style={styles.track}>
        <View style={[styles.fill, { width: `${clamped}%`, backgroundColor: color }]} />
      </View>
    </View>
  );
}

const styles = StyleSheet.create({
  header: {
    flexDirection: "row",
    justifyContent: "space-between",
    marginBottom: Spacing.xs,
  },
  label: { ...Type.label, color: Colors.textPrimary },
  value: { ...Type.bodyBold },
  track: {
    height: 8,
    borderRadius: Radii.full,
    backgroundColor: Colors.surfacePage,
    overflow: "hidden",
  },
  fill: { height: "100%", borderRadius: Radii.full },
});
