/**
 * Approvals inbox (SCR-060).
 *
 * Area-manager surface showing visits awaiting manual approval. Items land
 * here when the driver's counted-vs-expected variance exceeds ±10 % (the
 * auto-approve window defined in `GAP-004`) or when the driver manually
 * flagged the visit for review.
 */

import { useMemo, useState } from "react";
import {
  ActivityIndicator,
  FlatList,
  Pressable,
  RefreshControl,
  StyleSheet,
  Text,
  View,
  type ListRenderItemInfo,
} from "react-native";
import { SafeAreaView } from "react-native-safe-area-context";
import { router, Stack } from "expo-router";
import { MaterialCommunityIcons } from "@expo/vector-icons";
import { Colors, Radii, Shadows, Spacing, Type } from "@/constants/theme";
import {
  formatVariance,
  useApprovals,
  type ApprovalFilter,
} from "@/lib/features/approvals/useApprovals";
import type {
  ApprovalListItem,
  ApprovalPriority,
} from "@/lib/features/approvals/types";
import { formatRemaining, slaState } from "@/lib/features/sla";

const FILTERS: ReadonlyArray<{ id: ApprovalFilter; label: string }> = [
  { id: "pending", label: "Venter" },
  { id: "decided", label: "Afgjort" },
  { id: "all", label: "Alle" },
];

export default function ApprovalsInbox() {
  const [filter, setFilter] = useState<ApprovalFilter>("pending");
  const { data, isPending, isError, refetch, isRefetching } = useApprovals(filter);

  const rows = useMemo<ApprovalListItem[]>(() => data?.items.slice() ?? [], [data]);

  return (
    <SafeAreaView style={styles.root} edges={["top"]}>
      <Stack.Screen options={{ headerShown: false }} />

      <View style={styles.header}>
        <View style={styles.headerRow}>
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
          <Text style={styles.h1}>Godkendelser</Text>
          <View style={styles.iconBtn} />
        </View>

        {data ? (
          <View style={styles.counts}>
            <CountPill
              label="Venter"
              value={data.counts.pending}
              tone="neutral"
            />
            <CountPill
              label="Under 2 t"
              value={data.counts.dueSoon}
              tone="warning"
            />
            <CountPill
              label="Overskredet"
              value={data.counts.overdue}
              tone="danger"
            />
          </View>
        ) : null}

        <FlatList
          horizontal
          showsHorizontalScrollIndicator={false}
          data={FILTERS}
          keyExtractor={(f) => f.id}
          contentContainerStyle={{ gap: Spacing.sm, paddingTop: Spacing.sm }}
          renderItem={({ item }) => (
            <FilterTab
              label={item.label}
              active={item.id === filter}
              onPress={() => setFilter(item.id)}
            />
          )}
        />
      </View>

      {isPending && !data ? (
        <View style={styles.placeholder}>
          <ActivityIndicator color={Colors.drsGreenDark} />
        </View>
      ) : isError && !data ? (
        <View style={styles.placeholder}>
          <Text style={styles.err}>
            Kunne ikke hente godkendelser. Træk ned for at prøve igen.
          </Text>
        </View>
      ) : (
        <FlatList
          data={rows}
          keyExtractor={(r) => r.id}
          contentContainerStyle={styles.list}
          renderItem={renderRow}
          refreshControl={
            <RefreshControl
              refreshing={isRefetching}
              onRefresh={() => void refetch()}
              colors={[Colors.drsGreenDark]}
              tintColor={Colors.drsGreenDark}
            />
          }
          ListEmptyComponent={<EmptyState filter={filter} />}
        />
      )}
    </SafeAreaView>
  );
}

function renderRow({ item }: ListRenderItemInfo<ApprovalListItem>) {
  return <ApprovalCard item={item} />;
}

function ApprovalCard({ item }: { item: ApprovalListItem }) {
  const sla = slaState(item.slaDeadlineUtc);
  const slaLabel = formatRemaining(item.slaDeadlineUtc);
  const varianceTone = varianceLevel(item.variancePercent);

  return (
    <Pressable
      onPress={() => router.push(`/approvals/${item.id}`)}
      style={({ pressed }) => [
        styles.card,
        {
          borderLeftColor:
            item.priority === "high" ? Colors.error : Colors.drsGreen,
        },
        pressed && { opacity: 0.92 },
      ]}
    >
      <View style={styles.cardTop}>
        <View style={{ flex: 1 }}>
          <Text style={styles.storeName}>{item.storeName}</Text>
          <Text style={styles.driver}>
            {item.driverName} · {shortDateTime(item.submittedUtc)}
          </Text>
        </View>
        <PriorityBadge priority={item.priority} />
      </View>

      <View style={styles.numbers}>
        <View style={styles.numberCell}>
          <Text style={styles.numberLabel}>Forventet</Text>
          <Text style={styles.numberValue}>{formatInt(item.totalExpected)}</Text>
        </View>
        <View style={styles.numberCell}>
          <Text style={styles.numberLabel}>Talt</Text>
          <Text style={styles.numberValue}>{formatInt(item.totalCounted)}</Text>
        </View>
        <View style={styles.numberCell}>
          <Text style={styles.numberLabel}>Afvigelse</Text>
          <Text style={[styles.numberValue, { color: varianceTone }]}>
            {formatVariance(item.variancePercent)}
          </Text>
        </View>
      </View>

      <View style={styles.chipRow}>
        <View style={[styles.chip, reasonChipStyle(item.reason)]}>
          <Text style={[styles.chipLabel, reasonChipText(item.reason)]}>
            {reasonLabel(item.reason)}
          </Text>
        </View>
        {sla !== "none" && slaLabel ? (
          <View style={[styles.chip, slaChipStyle(sla)]}>
            <Text style={[styles.chipLabel, slaChipText(sla)]}>
              SLA: {slaLabel}
            </Text>
          </View>
        ) : null}
      </View>
    </Pressable>
  );
}

function PriorityBadge({ priority }: { priority: ApprovalPriority }) {
  if (priority !== "high") return null;
  return (
    <View style={styles.priorityPill}>
      <MaterialCommunityIcons name="flag" size={12} color="#fff" />
      <Text style={styles.priorityLabel}>HAST</Text>
    </View>
  );
}

function CountPill({
  label,
  value,
  tone,
}: {
  label: string;
  value: number;
  tone: "neutral" | "warning" | "danger";
}) {
  const bg =
    tone === "danger" ? "#fce4e0" : tone === "warning" ? "#fdeddd" : "#eaf5d6";
  const fg =
    tone === "danger"
      ? Colors.error
      : tone === "warning"
        ? Colors.drsOrange
        : Colors.drsGreenDark;
  return (
    <View style={[styles.countPill, { backgroundColor: bg }]}>
      <Text style={[styles.countValue, { color: fg }]}>{value}</Text>
      <Text style={[styles.countLabel, { color: fg }]}>{label}</Text>
    </View>
  );
}

function FilterTab({
  label,
  active,
  onPress,
}: {
  label: string;
  active: boolean;
  onPress: () => void;
}) {
  return (
    <Pressable
      onPress={onPress}
      style={[styles.tab, active && styles.tabActive]}
    >
      <Text style={[styles.tabLabel, active && styles.tabLabelActive]}>
        {label}
      </Text>
    </Pressable>
  );
}

function EmptyState({ filter }: { filter: ApprovalFilter }) {
  const messages: Record<ApprovalFilter, { title: string; body: string }> = {
    pending: {
      title: "Ingenting at godkende",
      body: "Afhentninger under ±10 % bliver godkendt automatisk.",
    },
    decided: {
      title: "Ingen afgjorte sager",
      body: "Dine afgørelser dukker op her.",
    },
    all: {
      title: "Ingen godkendelser",
      body: "Der er ingen godkendelser i historikken.",
    },
  };
  const msg = messages[filter];
  return (
    <View style={styles.empty}>
      <MaterialCommunityIcons
        name="clipboard-check-outline"
        size={48}
        color={Colors.drsGreen}
      />
      <Text style={styles.emptyTitle}>{msg.title}</Text>
      <Text style={styles.emptyBody}>{msg.body}</Text>
    </View>
  );
}

function reasonLabel(r: ApprovalListItem["reason"]): string {
  switch (r) {
    case "variance-exceeded":
      return "Afvigelse > 10 %";
    case "driver-flagged":
      return "Chauffør flag";
    case "signature-missing":
      return "Signatur mangler";
    case "late-submission":
      return "For sen aflevering";
  }
}

function reasonChipStyle(r: ApprovalListItem["reason"]): { backgroundColor: string } {
  switch (r) {
    case "variance-exceeded":
      return { backgroundColor: "#fdeddd" };
    case "driver-flagged":
      return { backgroundColor: "#fce4e0" };
    case "signature-missing":
      return { backgroundColor: "#e3f4fb" };
    case "late-submission":
      return { backgroundColor: "#f1f1ef" };
  }
}

function reasonChipText(r: ApprovalListItem["reason"]): { color: string } {
  switch (r) {
    case "variance-exceeded":
      return { color: Colors.drsOrange };
    case "driver-flagged":
      return { color: Colors.error };
    case "signature-missing":
      return { color: Colors.drsBlue };
    case "late-submission":
      return { color: Colors.drsGray };
  }
}

function slaChipStyle(state: "ok" | "warning" | "breach"): { backgroundColor: string } {
  switch (state) {
    case "breach":
      return { backgroundColor: "#fce4e0" };
    case "warning":
      return { backgroundColor: "#fdeddd" };
    case "ok":
      return { backgroundColor: "#eaf5d6" };
  }
}

function slaChipText(state: "ok" | "warning" | "breach"): { color: string } {
  switch (state) {
    case "breach":
      return { color: Colors.error };
    case "warning":
      return { color: Colors.drsOrange };
    case "ok":
      return { color: Colors.drsGreenDark };
  }
}

/** Map signed variance to a text colour for at-a-glance triage. */
function varianceLevel(pct: number): string {
  const abs = Math.abs(pct);
  if (abs >= 25) return Colors.error;
  if (abs >= 10) return Colors.drsOrange;
  return Colors.drsGreenDark;
}

function shortDateTime(iso: string): string {
  const d = new Date(iso);
  if (Number.isNaN(d.getTime())) return iso;
  const day = String(d.getDate()).padStart(2, "0");
  const month = String(d.getMonth() + 1).padStart(2, "0");
  const hh = String(d.getHours()).padStart(2, "0");
  const mm = String(d.getMinutes()).padStart(2, "0");
  return `${day}.${month} · ${hh}:${mm}`;
}

function formatInt(n: number): string {
  return Math.max(0, Math.floor(n)).toLocaleString("da-DK").replace(/,/g, ".");
}

const styles = StyleSheet.create({
  root: { flex: 1, backgroundColor: Colors.surfacePage },
  header: {
    backgroundColor: Colors.surfaceBase,
    paddingHorizontal: Spacing.md,
    paddingTop: Spacing.sm,
    paddingBottom: Spacing.sm,
    borderBottomWidth: 1,
    borderBottomColor: "#e4e4e2",
  },
  headerRow: {
    flexDirection: "row",
    alignItems: "center",
    justifyContent: "space-between",
    marginBottom: Spacing.sm,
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
  counts: {
    flexDirection: "row",
    gap: Spacing.sm,
  },
  countPill: {
    flex: 1,
    borderRadius: Radii.md,
    paddingVertical: 8,
    paddingHorizontal: 12,
    alignItems: "center",
    gap: 2,
  },
  countValue: { ...Type.title, fontSize: 18 },
  countLabel: { ...Type.caption, fontSize: 11, fontWeight: "600" },
  tab: {
    paddingHorizontal: 14,
    paddingVertical: 8,
    borderRadius: 20,
    borderWidth: 1,
    borderColor: "#e4e4e2",
    backgroundColor: Colors.surfacePage,
  },
  tabActive: { backgroundColor: Colors.drsGray, borderColor: Colors.drsGray },
  tabLabel: { ...Type.caption, fontSize: 13, fontWeight: "500", color: Colors.drsGray },
  tabLabelActive: { color: "#fff" },
  list: {
    paddingHorizontal: Spacing.md,
    paddingTop: Spacing.md,
    paddingBottom: 60,
  },
  card: {
    backgroundColor: Colors.surfaceBase,
    borderRadius: Radii.drs,
    padding: 14,
    marginBottom: Spacing.sm,
    borderLeftWidth: 4,
    ...Shadows.sm,
    gap: Spacing.sm,
  },
  cardTop: {
    flexDirection: "row",
    alignItems: "flex-start",
    gap: Spacing.sm,
  },
  storeName: { ...Type.bodyBold, color: Colors.drsGray },
  driver: { ...Type.caption, fontSize: 12, color: Colors.textSecondary, marginTop: 2 },
  priorityPill: {
    flexDirection: "row",
    alignItems: "center",
    gap: 4,
    backgroundColor: Colors.error,
    paddingHorizontal: 8,
    paddingVertical: 3,
    borderRadius: 10,
  },
  priorityLabel: { ...Type.caption, fontSize: 10, fontWeight: "700", color: "#fff" },
  numbers: {
    flexDirection: "row",
    gap: Spacing.sm,
    paddingVertical: Spacing.xs,
    paddingHorizontal: 4,
    backgroundColor: Colors.surfacePage,
    borderRadius: Radii.md,
  },
  numberCell: { flex: 1, alignItems: "center", paddingVertical: 8 },
  numberLabel: { ...Type.caption, fontSize: 11, color: Colors.drsGrayLight },
  numberValue: { ...Type.bodyBold, fontSize: 15, color: Colors.drsGray, marginTop: 2 },
  chipRow: { flexDirection: "row", gap: 6, flexWrap: "wrap" },
  chip: { paddingHorizontal: 8, paddingVertical: 3, borderRadius: 6 },
  chipLabel: { ...Type.caption, fontSize: 11, fontWeight: "600" },
  placeholder: {
    flex: 1,
    alignItems: "center",
    justifyContent: "center",
    paddingHorizontal: Spacing.lg,
  },
  err: { ...Type.body, color: Colors.error, textAlign: "center" },
  empty: {
    alignItems: "center",
    paddingVertical: Spacing.xxl,
    gap: Spacing.sm,
  },
  emptyTitle: { ...Type.title, color: Colors.drsGray },
  emptyBody: {
    ...Type.body,
    color: Colors.textSecondary,
    textAlign: "center",
    paddingHorizontal: Spacing.lg,
  },
});
