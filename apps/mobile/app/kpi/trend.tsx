/**
 * KPI metric trend (SCR-041).
 *
 * Accessed from the KPI dashboard cards. Shows a daily-bar chart for the
 * selected metric plus a summary panel with the window total, window
 * average, best day, and worst day. We intentionally draw the chart with
 * plain `<View>`s instead of pulling in Victory / Skia — the chart is
 * small, the UX is simple, and the dep hit isn't worth it.
 */

import { useMemo } from "react";
import {
  ActivityIndicator,
  Pressable,
  ScrollView,
  StyleSheet,
  Text,
  View,
} from "react-native";
import { SafeAreaView } from "react-native-safe-area-context";
import { Stack, router, useLocalSearchParams } from "expo-router";
import { MaterialCommunityIcons } from "@expo/vector-icons";
import { Colors, Radii, Shadows, Spacing, Type } from "@/constants/theme";
import { useToday } from "@/lib/features/today/useToday";
import { useStoreKpis } from "@/lib/features/kpi/useKpi";
import {
  formatInt,
  formatKroner,
  formatPercentDelta,
  percentDelta,
  shortDate,
  windowFor,
  type KpiWindowPreset,
} from "@/lib/features/kpi/format";
import type {
  KpiDailyPoint,
  KpiMetricKey,
} from "@/lib/features/kpi/types";

const METRIC_LABELS: Record<KpiMetricKey, string> = {
  visitsCompleted: "Afhentninger",
  depositRefundedOre: "Pant udbetalt",
  rvmAlarmsOpened: "Alarmer",
  serviceCasesResolved: "Sager løst",
};

const METRIC_DESCRIPTIONS: Record<KpiMetricKey, string> = {
  visitsCompleted: "Antal gennemførte afhentninger pr. dag",
  depositRefundedOre: "Samlet pantudbetaling pr. dag",
  rvmAlarmsOpened: "Nye alarmer åbnet på RVM'er pr. dag",
  serviceCasesResolved: "Servicesager afsluttet pr. dag",
};

export default function KpiTrendScreen() {
  const params = useLocalSearchParams<{ metric?: string; preset?: string }>();
  const metric = parseMetric(params.metric);
  const preset = parsePreset(params.preset);

  const today = useToday();
  const storeId = today.data?.greeting.storeId;
  const { from, to } = useMemo(() => windowFor(preset), [preset]);
  const kpis = useStoreKpis(storeId, from, to);

  const series = useMemo(() => {
    if (!kpis.data) return [];
    return kpis.data.dailySeries.map((d) => ({
      date: d.date,
      value: d.metrics[metric],
    }));
  }, [kpis.data, metric]);

  const stats = useMemo(() => computeStats(series), [series]);
  const isMoney = metric === "depositRefundedOre";
  const formatValue = isMoney ? formatKroner : formatInt;

  return (
    <SafeAreaView style={styles.root} edges={["top"]}>
      <Stack.Screen options={{ headerShown: false }} />

      <View style={styles.header}>
        <Pressable
          onPress={() => router.back()}
          hitSlop={12}
          accessibilityLabel="Tilbage"
          style={styles.iconBtn}
        >
          <MaterialCommunityIcons
            name="chevron-left"
            size={24}
            color={Colors.drsGray}
          />
        </Pressable>
        <View style={{ flex: 1 }}>
          <Text style={styles.h1}>{METRIC_LABELS[metric]}</Text>
          <Text style={styles.sub}>{METRIC_DESCRIPTIONS[metric]}</Text>
        </View>
      </View>

      <ScrollView contentContainerStyle={styles.scroll}>
        {kpis.isPending && !kpis.data ? (
          <View style={styles.placeholder}>
            <ActivityIndicator color={Colors.drsGreenDark} />
          </View>
        ) : kpis.isError || !kpis.data ? (
          <View style={styles.placeholder}>
            <Text style={styles.err}>
              Kunne ikke hente data for perioden.
            </Text>
          </View>
        ) : (
          <>
            <View style={styles.summary}>
              <SummaryCell
                label="Sum"
                value={formatValue(stats.total)}
                tone="strong"
              />
              <SummaryCell
                label="Gennemsnit"
                value={formatValue(stats.average)}
                tone="normal"
              />
              <SummaryCell
                label="Bedste dag"
                value={formatValue(stats.best?.value ?? 0)}
                sub={stats.best ? shortDate(stats.best.date) : "—"}
                tone="positive"
              />
              <SummaryCell
                label="Værste dag"
                value={formatValue(stats.worst?.value ?? 0)}
                sub={stats.worst ? shortDate(stats.worst.date) : "—"}
                tone="negative"
              />
            </View>

            <View style={styles.chartCard}>
              <View style={styles.chartHeader}>
                <Text style={styles.chartTitle}>Daglig udvikling</Text>
                <DeltaChip value={stats.startToEndDelta} />
              </View>
              <BarChart
                series={series}
                max={stats.max}
                highlightDate={stats.best?.date}
              />
              <AxisLabels series={series} />
            </View>
          </>
        )}
      </ScrollView>
    </SafeAreaView>
  );
}

function SummaryCell({
  label,
  value,
  sub,
  tone,
}: {
  label: string;
  value: string;
  sub?: string;
  tone: "strong" | "normal" | "positive" | "negative";
}) {
  const color =
    tone === "positive"
      ? Colors.drsGreenDark
      : tone === "negative"
        ? Colors.error
        : Colors.drsGray;
  return (
    <View style={styles.summaryCell}>
      <Text style={styles.summaryLabel}>{label}</Text>
      <Text style={[styles.summaryValue, { color }]}>{value}</Text>
      {sub ? <Text style={styles.summarySub}>{sub}</Text> : null}
    </View>
  );
}

function BarChart({
  series,
  max,
  highlightDate,
}: {
  series: ReadonlyArray<{ date: string; value: number }>;
  max: number;
  highlightDate: string | undefined;
}) {
  // Safe floor — if everything's zero we still want the chart to render with
  // a uniform 2 px baseline bar per day rather than nothing at all.
  const safeMax = max > 0 ? max : 1;
  return (
    <View style={styles.bars}>
      {series.map((point) => {
        const ratio = point.value / safeMax;
        const height = Math.max(2, Math.round(ratio * 140));
        const highlighted = point.date === highlightDate;
        return (
          <View key={point.date} style={styles.barColumn}>
            <View
              style={[
                styles.bar,
                {
                  height,
                  backgroundColor: highlighted ? Colors.drsGreen : Colors.drsGrayLight,
                },
              ]}
            />
          </View>
        );
      })}
    </View>
  );
}

function AxisLabels({
  series,
}: {
  series: ReadonlyArray<{ date: string; value: number }>;
}) {
  if (series.length === 0) return null;
  const first = series[0];
  const last = series[series.length - 1];
  const mid = series[Math.floor(series.length / 2)];
  return (
    <View style={styles.axis}>
      <Text style={styles.axisLabel}>
        {first ? shortDate(first.date) : ""}
      </Text>
      <Text style={styles.axisLabel}>{mid ? shortDate(mid.date) : ""}</Text>
      <Text style={styles.axisLabel}>
        {last ? shortDate(last.date) : ""}
      </Text>
    </View>
  );
}

function DeltaChip({ value }: { value: number }) {
  const tone =
    !Number.isFinite(value) || value === 0
      ? { fg: Colors.drsGrayLight, bg: "#f1f1ef" }
      : value > 0
        ? { fg: Colors.drsGreenDark, bg: "#eaf5d6" }
        : { fg: Colors.error, bg: "#fce4e0" };
  return (
    <View style={[styles.delta, { backgroundColor: tone.bg }]}>
      <Text style={[styles.deltaLabel, { color: tone.fg }]}>
        {formatPercentDelta(value)}
      </Text>
    </View>
  );
}

function computeStats(series: ReadonlyArray<{ date: string; value: number }>): {
  total: number;
  average: number;
  max: number;
  best: { date: string; value: number } | null;
  worst: { date: string; value: number } | null;
  startToEndDelta: number;
} {
  if (series.length === 0) {
    return {
      total: 0,
      average: 0,
      max: 0,
      best: null,
      worst: null,
      startToEndDelta: 0,
    };
  }
  let total = 0;
  let max = 0;
  let best: { date: string; value: number } | null = null;
  let worst: { date: string; value: number } | null = null;
  for (const point of series) {
    total += point.value;
    if (point.value > max) max = point.value;
    if (!best || point.value > best.value) best = point;
    if (!worst || point.value < worst.value) worst = point;
  }
  const average = Math.round(total / series.length);
  const first = series[0];
  const last = series[series.length - 1];
  const startToEndDelta =
    first && last ? percentDelta(last.value, first.value) : 0;
  return { total, average, max, best, worst, startToEndDelta };
}

function parseMetric(raw: string | undefined): KpiMetricKey {
  const allowed: readonly KpiMetricKey[] = [
    "visitsCompleted",
    "depositRefundedOre",
    "rvmAlarmsOpened",
    "serviceCasesResolved",
  ];
  if (raw && allowed.includes(raw as KpiMetricKey)) return raw as KpiMetricKey;
  return "visitsCompleted";
}

function parsePreset(raw: string | undefined): KpiWindowPreset {
  if (raw === "30d" || raw === "90d") return raw;
  return "7d";
}

// We pull `KpiDailyPoint` purely for the type signature clarity in callers
// — it's safe to keep even though we don't construct it here.
export type { KpiDailyPoint };

const styles = StyleSheet.create({
  root: { flex: 1, backgroundColor: Colors.surfacePage },
  header: {
    flexDirection: "row",
    alignItems: "center",
    gap: Spacing.sm,
    backgroundColor: Colors.surfaceBase,
    paddingHorizontal: Spacing.md,
    paddingTop: Spacing.sm,
    paddingBottom: Spacing.sm,
    borderBottomWidth: 1,
    borderBottomColor: "#e4e4e2",
  },
  iconBtn: {
    width: 40,
    height: 40,
    borderRadius: Radii.drs,
    backgroundColor: Colors.surfacePage,
    alignItems: "center",
    justifyContent: "center",
  },
  h1: { ...Type.title, fontSize: 20, color: Colors.drsGray },
  sub: { ...Type.caption, fontSize: 13, color: Colors.textSecondary, marginTop: 2 },
  scroll: { padding: Spacing.md, gap: Spacing.md, paddingBottom: 60 },
  summary: {
    flexDirection: "row",
    flexWrap: "wrap",
    gap: Spacing.sm,
  },
  summaryCell: {
    flexBasis: "48%",
    flexGrow: 1,
    backgroundColor: Colors.surfaceBase,
    borderRadius: Radii.drs,
    padding: Spacing.md,
    ...Shadows.sm,
  },
  summaryLabel: { ...Type.caption, fontSize: 12, color: Colors.drsGrayLight },
  summaryValue: { ...Type.title, fontSize: 20, marginTop: 4 },
  summarySub: { ...Type.caption, fontSize: 12, color: Colors.textSecondary, marginTop: 2 },
  chartCard: {
    backgroundColor: Colors.surfaceBase,
    borderRadius: Radii.drs,
    padding: Spacing.md,
    ...Shadows.sm,
    gap: Spacing.sm,
  },
  chartHeader: {
    flexDirection: "row",
    alignItems: "center",
    justifyContent: "space-between",
  },
  chartTitle: { ...Type.bodyBold, color: Colors.drsGray },
  bars: {
    flexDirection: "row",
    alignItems: "flex-end",
    gap: 3,
    height: 150,
    paddingVertical: Spacing.xs,
  },
  barColumn: { flex: 1, justifyContent: "flex-end" },
  bar: { width: "100%", borderRadius: 3 },
  axis: {
    flexDirection: "row",
    justifyContent: "space-between",
  },
  axisLabel: { ...Type.caption, fontSize: 11, color: Colors.drsGrayLight },
  delta: {
    paddingHorizontal: 8,
    paddingVertical: 3,
    borderRadius: 12,
  },
  deltaLabel: { ...Type.caption, fontSize: 12, fontWeight: "600" },
  placeholder: {
    paddingVertical: Spacing.xxl,
    alignItems: "center",
  },
  err: { ...Type.body, color: Colors.error, textAlign: "center" },
});
