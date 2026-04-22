import { View, Text, StyleSheet } from "react-native";
import { Colors, Spacing, Type } from "@/constants/theme";
import { Card } from "./Card";

export type KpiTrend = "up" | "down" | "flat";

export type KpiCardProps = {
  /** Short descriptive label, e.g. "Afhentninger i dag". */
  label: string;
  /** Primary metric, pre-formatted with locale separators. */
  value: string;
  /** Contextual detail beneath the value, e.g. "vs. i går". */
  subtitle?: string;
  /** Direction indicator; drives both the arrow icon and the colour. */
  trend?: KpiTrend;
  /** Change magnitude, e.g. "+12%". Pairs with `trend`. */
  trendValue?: string;
  /** Accessibility hint read by screen readers in place of the pure metric. */
  accessibilityLabel?: string;
};

/**
 * Compact dashboard tile. Mirrors SCR-003 / SCR-040 KPI cards from the
 * web portal — same colours and layout rhythm so the visual language stays
 * consistent across platforms.
 */
export function KpiCard({
  label,
  value,
  subtitle,
  trend,
  trendValue,
  accessibilityLabel,
}: KpiCardProps) {
  const trendColor = TREND_COLORS[trend ?? "flat"];
  return (
    <Card>
      <View accessible accessibilityLabel={accessibilityLabel ?? `${label}: ${value}`}>
        <Text style={styles.label}>{label}</Text>
        <Text style={styles.value}>{value}</Text>
        {(subtitle ?? trendValue) ? (
          <View style={styles.meta}>
            {trendValue ? (
              <Text style={[styles.trend, { color: trendColor }]}>{trendValue}</Text>
            ) : null}
            {subtitle ? <Text style={styles.subtitle}>{subtitle}</Text> : null}
          </View>
        ) : null}
      </View>
    </Card>
  );
}

const TREND_COLORS: Record<KpiTrend, string> = {
  up: Colors.success,
  down: Colors.error,
  flat: Colors.textSecondary,
};

const styles = StyleSheet.create({
  label: { ...Type.caption, color: Colors.textSecondary, textTransform: "uppercase", letterSpacing: 0.5 },
  value: { ...Type.display, color: Colors.drsGreenDark, marginTop: Spacing.xs },
  meta: { flexDirection: "row", alignItems: "center", marginTop: Spacing.sm, gap: Spacing.sm },
  trend: { ...Type.bodyBold },
  subtitle: { ...Type.caption, color: Colors.textSecondary },
});
