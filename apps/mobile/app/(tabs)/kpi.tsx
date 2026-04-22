/**
 * KPI dashboard (SCR-040).
 *
 * Hero card + four metric cards for the currently-active store. Window
 * presets (7 / 30 / 90 days) live at the top — tapping one re-queries
 * `/api/v1/kpi/store/:storeId`. Tapping a metric card drills into the
 * trend detail screen (SCR-041).
 */

import { useMemo, useState } from "react";
import {
  ActivityIndicator,
  Pressable,
  RefreshControl,
  ScrollView,
  StyleSheet,
  Text,
  View,
} from "react-native";
import { SafeAreaView } from "react-native-safe-area-context";
import { router } from "expo-router";
import { MaterialCommunityIcons } from "@expo/vector-icons";
import { Colors, Radii, Shadows, Spacing, Type } from "@/constants/theme";
import { useToday } from "@/lib/features/today/useToday";
import { useStoreKpis } from "@/lib/features/kpi/useKpi";
import {
  formatInt,
  formatKroner,
  formatPercentDelta,
  percentDelta,
  windowFor,
  type KpiWindowPreset,
} from "@/lib/features/kpi/format";
import type { KpiMetricKey, KpiMetrics } from "@/lib/features/kpi/types";

const PRESETS: ReadonlyArray<{ id: KpiWindowPreset; label: string }> = [
  { id: "7d", label: "7 dage" },
  { id: "30d", label: "30 dage" },
  { id: "90d", label: "90 dage" },
];

export default function KpiTab() {
  const [preset, setPreset] = useState<KpiWindowPreset>("7d");
  const today = useToday();
  const storeId = today.data?.greeting.storeId;
  const { from, to } = useMemo(() => windowFor(preset), [preset]);
  const kpis = useStoreKpis(storeId, from, to);

  const refreshing = today.isRefetching || kpis.isRefetching;
  const refetch = () => {
    void today.refetch();
    void kpis.refetch();
  };

  return (
    <SafeAreaView style={styles.root} edges={["top"]}>
      <ScrollView
        contentContainerStyle={styles.scroll}
        showsVerticalScrollIndicator={false}
        refreshControl={
          <RefreshControl
            refreshing={refreshing}
            onRefresh={refetch}
            colors={[Colors.drsGreenDark]}
            tintColor={Colors.drsGreenDark}
          />
        }
      >
        <View style={styles.header}>
          <Text style={styles.h1}>KPI'er</Text>
          <Text style={styles.sub}>
            {today.data?.greeting.storeName ?? " "}
          </Text>
        </View>

        <View style={styles.presetRow}>
          {PRESETS.map((p) => (
            <Pressable
              key={p.id}
              onPress={() => setPreset(p.id)}
              style={[styles.preset, p.id === preset && styles.presetActive]}
            >
              <Text
                style={[
                  styles.presetLabel,
                  p.id === preset && styles.presetLabelActive,
                ]}
              >
                {p.label}
              </Text>
            </Pressable>
          ))}
        </View>

        {kpis.isPending && !kpis.data ? (
          <View style={styles.placeholder}>
            <ActivityIndicator color={Colors.drsGreenDark} />
          </View>
        ) : kpis.isError && !kpis.data ? (
          <View style={styles.placeholder}>
            <Text style={styles.err}>
              Kunne ikke hente KPI'er. Træk ned for at prøve igen.
            </Text>
          </View>
        ) : kpis.data ? (
          <>
            <HeroCard
              totals={kpis.data.totals}
              today={kpis.data.today}
              windowLabel={preset}
            />
            <View style={styles.grid}>
              <MetricCard
                metric="visitsCompleted"
                totals={kpis.data.totals}
                today={kpis.data.today}
                onPress={() =>
                  router.push(
                    `/kpi/trend?metric=visitsCompleted&preset=${preset}`,
                  )
                }
              />
              <MetricCard
                metric="depositRefundedOre"
                totals={kpis.data.totals}
                today={kpis.data.today}
                onPress={() =>
                  router.push(
                    `/kpi/trend?metric=depositRefundedOre&preset=${preset}`,
                  )
                }
              />
              <MetricCard
                metric="rvmAlarmsOpened"
                totals={kpis.data.totals}
                today={kpis.data.today}
                onPress={() =>
                  router.push(
                    `/kpi/trend?metric=rvmAlarmsOpened&preset=${preset}`,
                  )
                }
              />
              <MetricCard
                metric="serviceCasesResolved"
                totals={kpis.data.totals}
                today={kpis.data.today}
                onPress={() =>
                  router.push(
                    `/kpi/trend?metric=serviceCasesResolved&preset=${preset}`,
                  )
                }
              />
            </View>
          </>
        ) : null}
      </ScrollView>
    </SafeAreaView>
  );
}

function HeroCard({
  totals,
  today,
  windowLabel,
}: {
  totals: KpiMetrics;
  today: KpiMetrics;
  windowLabel: KpiWindowPreset;
}) {
  const expectedDaily =
    windowLabel === "7d" ? totals.visitsCompleted / 7 : totals.visitsCompleted / 30;
  const delta = percentDelta(today.visitsCompleted, expectedDaily);
  return (
    <View style={styles.hero}>
      <Text style={styles.heroLabel}>I dag · Afhentninger</Text>
      <View style={styles.heroRow}>
        <Text style={styles.heroValue}>{formatInt(today.visitsCompleted)}</Text>
        <DeltaChip value={delta} />
      </View>
      <Text style={styles.heroSub}>
        {formatKroner(today.depositRefundedOre)} udbetalt · {formatInt(today.depositReceiptsCount)} kvitteringer
      </Text>
    </View>
  );
}

function MetricCard({
  metric,
  totals,
  today,
  onPress,
}: {
  metric: KpiMetricKey;
  totals: KpiMetrics;
  today: KpiMetrics;
  onPress: () => void;
}) {
  const cfg = METRIC_CONFIG[metric];
  const totalValue = totals[metric];
  const todayValue = today[metric];
  const windowDays = 30; // The card shows "vs. 30-dages-gennemsnit" always.
  const avg = totalValue / windowDays;
  const delta = percentDelta(todayValue, avg);
  return (
    <Pressable
      onPress={onPress}
      style={({ pressed }) => [styles.card, pressed && { opacity: 0.92 }]}
    >
      <View style={[styles.iconChip, { backgroundColor: cfg.bg }]}>
        <MaterialCommunityIcons
          name={cfg.icon}
          size={18}
          color={cfg.color}
        />
      </View>
      <Text style={styles.cardLabel}>{cfg.label}</Text>
      <Text style={styles.cardValue}>{cfg.format(totalValue)}</Text>
      <View style={styles.cardMeta}>
        <DeltaChip value={delta} compact />
        <Text style={styles.cardMetaLabel}>vs. snit</Text>
      </View>
    </Pressable>
  );
}

function DeltaChip({ value, compact = false }: { value: number; compact?: boolean }) {
  const tone = deltaTone(value);
  return (
    <View
      style={[
        styles.delta,
        compact && { paddingHorizontal: 6, paddingVertical: 1 },
        { backgroundColor: tone.bg },
      ]}
    >
      <Text style={[styles.deltaLabel, { color: tone.fg }]}>
        {formatPercentDelta(value)}
      </Text>
    </View>
  );
}

function deltaTone(pct: number): { fg: string; bg: string } {
  if (!Number.isFinite(pct) || pct === 0) {
    return { fg: Colors.drsGrayLight, bg: "#f1f1ef" };
  }
  if (pct > 0) return { fg: Colors.drsGreenDark, bg: "#eaf5d6" };
  return { fg: Colors.error, bg: "#fce4e0" };
}

interface MetricConfig {
  readonly label: string;
  readonly icon: React.ComponentProps<typeof MaterialCommunityIcons>["name"];
  readonly color: string;
  readonly bg: string;
  readonly format: (value: number) => string;
}

const METRIC_CONFIG: Record<KpiMetricKey, MetricConfig> = {
  visitsCompleted: {
    label: "Afhentninger",
    icon: "truck-check-outline",
    color: Colors.drsGreenDark,
    bg: "#eaf5d6",
    format: formatInt,
  },
  depositRefundedOre: {
    label: "Pant udbetalt",
    icon: "cash-multiple",
    color: Colors.drsNavy,
    bg: "#e1e6f6",
    format: formatKroner,
  },
  rvmAlarmsOpened: {
    label: "Alarmer",
    icon: "alert-outline",
    color: Colors.drsOrange,
    bg: "#fdeddd",
    format: formatInt,
  },
  serviceCasesResolved: {
    label: "Sager løst",
    icon: "wrench-check-outline",
    color: Colors.drsBlue,
    bg: "#e3f4fb",
    format: formatInt,
  },
};

const styles = StyleSheet.create({
  root: { flex: 1, backgroundColor: Colors.surfacePage },
  scroll: { paddingBottom: 60 },
  header: {
    paddingHorizontal: Spacing.lg,
    paddingTop: Spacing.md,
    paddingBottom: Spacing.sm,
  },
  h1: { ...Type.display, color: Colors.drsGray },
  sub: { ...Type.body, color: Colors.textSecondary, marginTop: 2 },
  presetRow: {
    flexDirection: "row",
    gap: Spacing.sm,
    paddingHorizontal: Spacing.md,
    marginBottom: Spacing.md,
  },
  preset: {
    paddingHorizontal: 14,
    paddingVertical: 8,
    borderRadius: 20,
    borderWidth: 1,
    borderColor: "#e4e4e2",
    backgroundColor: Colors.surfaceBase,
  },
  presetActive: { backgroundColor: Colors.drsGray, borderColor: Colors.drsGray },
  presetLabel: { ...Type.caption, fontSize: 13, fontWeight: "500", color: Colors.drsGray },
  presetLabelActive: { color: "#fff" },
  hero: {
    marginHorizontal: Spacing.md,
    padding: Spacing.md,
    borderRadius: Radii.lg,
    backgroundColor: Colors.drsGreenDark,
    gap: Spacing.xs,
    ...Shadows.md,
  },
  heroLabel: { ...Type.caption, fontSize: 13, color: "rgba(255,255,255,0.8)" },
  heroRow: { flexDirection: "row", alignItems: "baseline", gap: Spacing.sm },
  heroValue: { ...Type.display, fontSize: 36, color: "#fff" },
  heroSub: { ...Type.caption, fontSize: 13, color: "rgba(255,255,255,0.9)" },
  grid: {
    flexDirection: "row",
    flexWrap: "wrap",
    gap: Spacing.sm,
    padding: Spacing.md,
  },
  card: {
    flexBasis: "48%",
    flexGrow: 1,
    backgroundColor: Colors.surfaceBase,
    borderRadius: Radii.drs,
    padding: Spacing.md,
    gap: Spacing.xs,
    ...Shadows.sm,
  },
  iconChip: {
    width: 32,
    height: 32,
    borderRadius: 16,
    alignItems: "center",
    justifyContent: "center",
    marginBottom: 2,
  },
  cardLabel: { ...Type.caption, fontSize: 12, color: Colors.textSecondary, fontWeight: "500" },
  cardValue: { ...Type.title, fontSize: 20, color: Colors.drsGray },
  cardMeta: { flexDirection: "row", alignItems: "center", gap: 6, marginTop: 4 },
  cardMetaLabel: { ...Type.caption, fontSize: 11, color: Colors.drsGrayLight },
  delta: {
    paddingHorizontal: 8,
    paddingVertical: 3,
    borderRadius: 12,
    alignSelf: "flex-start",
  },
  deltaLabel: { ...Type.caption, fontSize: 12, fontWeight: "600" },
  placeholder: {
    paddingHorizontal: Spacing.lg,
    paddingVertical: Spacing.xxl,
    alignItems: "center",
  },
  err: { ...Type.body, color: Colors.error, textAlign: "center" },
});
