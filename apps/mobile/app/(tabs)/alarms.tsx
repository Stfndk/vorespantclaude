/**
 * Alarms list tab (SCR-011).
 *
 * Renders the store's open / resolved / assigned alarms, grouped by the
 * server-supplied group label (Kritisk / Aktive / Løst). The list is
 * organised around filter chips at the top — Åbne, Løst i dag, Mine,
 * Alle — each hitting a different `useAlarms(filter)` query so the
 * react-query cache keeps a separate slice per view.
 *
 * A FAB in the bottom-right routes to `/alarms/new` (SCR-014) for
 * manually raising a service case from the floor.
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
import { router } from "expo-router";
import { MaterialCommunityIcons } from "@expo/vector-icons";
import { Colors, Radii, Shadows, Spacing, Type } from "@/constants/theme";
import { useAlarms } from "@/lib/features/alarms/useAlarms";
import type {
  AlarmFilter,
  AlarmListItem,
  AlarmSeverity,
} from "@/lib/features/alarms/types";
import { formatRemaining, slaState } from "@/lib/features/sla";

const FILTERS: ReadonlyArray<{ id: AlarmFilter; label: string }> = [
  { id: "open", label: "Åbne" },
  { id: "resolved-today", label: "Løst i dag" },
  { id: "mine", label: "Mine" },
  { id: "all", label: "Alle" },
];

type Row =
  | { kind: "group"; key: string; label: string }
  | { kind: "item"; key: string; item: AlarmListItem };

/** Flatten grouped payload into a FlatList-friendly alternating shape. */
function buildRows(
  groups: ReadonlyArray<{ label: string; items: readonly AlarmListItem[] }>,
): Row[] {
  const rows: Row[] = [];
  for (const g of groups) {
    rows.push({ kind: "group", key: `g:${g.label}`, label: g.label });
    for (const item of g.items) {
      rows.push({ kind: "item", key: item.id, item });
    }
  }
  return rows;
}

/** Pick the counter value for the given filter tab. */
function countFor(
  filter: AlarmFilter,
  counts: { open: number; resolvedToday: number; mine: number } | undefined,
): number | undefined {
  if (!counts) return undefined;
  switch (filter) {
    case "open":
      return counts.open;
    case "resolved-today":
      return counts.resolvedToday;
    case "mine":
      return counts.mine;
    case "all":
      return undefined;
  }
}

/** Format "openedAt" as a Danish relative time string — "4 min siden". */
function relativeAge(openedAt: string, now: number = Date.now()): string {
  const ts = Date.parse(openedAt);
  if (Number.isNaN(ts)) return "";
  const diffMs = Math.max(0, now - ts);
  const mins = Math.floor(diffMs / 60_000);
  if (mins < 1) return "Lige nu";
  if (mins < 60) return `${mins} min siden`;
  const hours = Math.floor(mins / 60);
  const rem = mins % 60;
  if (hours < 24) return rem > 0 ? `${hours} t ${rem} min siden` : `${hours} t siden`;
  const days = Math.floor(hours / 24);
  return `${days} dage siden`;
}

export default function AlarmsTab() {
  const [filter, setFilter] = useState<AlarmFilter>("open");
  const { data, isPending, isError, refetch, isRefetching } = useAlarms(filter);

  const rows = useMemo(() => buildRows(data?.groups ?? []), [data?.groups]);

  return (
    <SafeAreaView style={styles.root} edges={["top"]}>
      <View style={styles.header}>
        <View style={styles.headerRow}>
          <Text style={styles.h1}>Alarmer</Text>
          <Pressable style={styles.iconBtn} accessibilityLabel="Filter">
            <MaterialCommunityIcons
              name="filter-variant"
              size={20}
              color={Colors.drsGray}
            />
          </Pressable>
        </View>

        <FlatList
          horizontal
          showsHorizontalScrollIndicator={false}
          data={FILTERS}
          keyExtractor={(f) => f.id}
          contentContainerStyle={{ gap: Spacing.sm }}
          renderItem={({ item }) => (
            <FilterTab
              label={item.label}
              count={countFor(item.id, data?.counts)}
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
            Kunne ikke hente alarmer. Træk ned for at prøve igen.
          </Text>
        </View>
      ) : (
        <FlatList
          data={rows}
          keyExtractor={(r) => r.key}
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

      <Pressable
        accessibilityLabel="Ny servicesag"
        onPress={() => router.push("/alarms/new")}
        style={({ pressed }) => [styles.fab, pressed && { opacity: 0.9 }]}
      >
        <MaterialCommunityIcons name="plus" size={28} color="#fff" />
      </Pressable>
    </SafeAreaView>
  );
}

function renderRow({ item }: ListRenderItemInfo<Row>) {
  if (item.kind === "group") {
    return <Text style={styles.group}>{item.label.toUpperCase()}</Text>;
  }
  return <AlarmCard item={item.item} />;
}

function FilterTab({
  label,
  count,
  active,
  onPress,
}: {
  label: string;
  count: number | undefined;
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
      {typeof count === "number" ? (
        <View style={[styles.tabCount, active && styles.tabCountActive]}>
          <Text
            style={[
              styles.tabCountLabel,
              active ? { color: Colors.drsGray } : null,
            ]}
          >
            {count}
          </Text>
        </View>
      ) : null}
    </Pressable>
  );
}

function AlarmCard({ item }: { item: AlarmListItem }) {
  const sla = slaState(item.slaDeadline);
  const slaLabel = formatRemaining(item.slaDeadline);
  const assignedLabel =
    item.assignee == null ? "Ingen tildelt" : `Tildelt ${item.assignee.name}`;
  return (
    <Pressable
      onPress={() => router.push(`/alarms/${item.id}`)}
      style={({ pressed }) => [
        styles.card,
        { borderLeftColor: severityColor(item.severity) },
        pressed && { opacity: 0.92 },
      ]}
    >
      <SevBadge sev={item.severity} />
      <View style={{ flex: 1 }}>
        <View style={styles.cTop}>
          <Text style={styles.rvm}>{item.rvmId}</Text>
          <Text style={styles.time}>{relativeAge(item.openedAt)}</Text>
        </View>
        <Text style={styles.code}>
          {item.code} · {item.title}
        </Text>
        {item.description ? (
          <Text style={styles.desc} numberOfLines={1}>
            {item.description}
          </Text>
        ) : null}
        <View style={styles.meta}>
          {sla !== "none" && slaLabel ? (
            <View style={[styles.chip, slaChipStyle(sla)]}>
              <Text style={[styles.chipLabel, slaChipText(sla)]}>
                SLA: {slaLabel}
              </Text>
            </View>
          ) : null}
          <View style={[styles.chip, { backgroundColor: "#f1f1ef" }]}>
            <Text style={[styles.chipLabel, { color: Colors.drsGray }]}>
              {assignedLabel}
            </Text>
          </View>
        </View>
      </View>
    </Pressable>
  );
}

function SevBadge({ sev }: { sev: AlarmSeverity }) {
  const bg = severityColor(sev);
  const fg = sev === "p3" ? "#4a3b00" : "#fff";
  return (
    <View style={[styles.sev, { backgroundColor: bg }]}>
      <Text style={[styles.sevLabel, { color: fg }]}>{sev.toUpperCase()}</Text>
    </View>
  );
}

function severityColor(sev: AlarmSeverity): string {
  switch (sev) {
    case "p1":
      return Colors.error;
    case "p2":
      return Colors.drsOrange;
    case "p3":
      return Colors.drsYellow;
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

function EmptyState({ filter }: { filter: AlarmFilter }) {
  const messages: Record<AlarmFilter, { title: string; body: string }> = {
    open: {
      title: "Ingen åbne alarmer",
      body: "Alt kører — hold øje med nye alarmer her.",
    },
    "resolved-today": {
      title: "Ingen løste alarmer i dag",
      body: "Endnu ikke — løste alarmer vises her.",
    },
    mine: {
      title: "Ingen alarmer til dig",
      body: "Du har ingen tildelte alarmer lige nu.",
    },
    all: {
      title: "Ingen alarmer",
      body: "Der er ingen alarmer i historikken.",
    },
  };
  const msg = messages[filter];
  return (
    <View style={styles.empty}>
      <MaterialCommunityIcons
        name="check-circle-outline"
        size={48}
        color={Colors.drsGreen}
      />
      <Text style={styles.emptyTitle}>{msg.title}</Text>
      <Text style={styles.emptyBody}>{msg.body}</Text>
    </View>
  );
}

const styles = StyleSheet.create({
  root: { flex: 1, backgroundColor: Colors.surfacePage },
  header: {
    backgroundColor: Colors.surfaceBase,
    paddingHorizontal: Spacing.md,
    paddingTop: Spacing.md,
    paddingBottom: Spacing.sm,
    borderBottomWidth: 1,
    borderBottomColor: "#e4e4e2",
  },
  headerRow: {
    flexDirection: "row",
    alignItems: "center",
    justifyContent: "space-between",
    marginBottom: Spacing.md,
  },
  h1: { ...Type.title, fontSize: 22, color: Colors.drsGray },
  iconBtn: {
    width: 40,
    height: 40,
    borderRadius: Radii.drs,
    backgroundColor: Colors.surfacePage,
    alignItems: "center",
    justifyContent: "center",
  },
  tab: {
    flexDirection: "row",
    alignItems: "center",
    gap: 6,
    paddingHorizontal: 14,
    paddingVertical: 8,
    borderRadius: 20,
    borderWidth: 1,
    borderColor: "#e4e4e2",
    backgroundColor: Colors.surfacePage,
  },
  tabActive: {
    backgroundColor: Colors.drsGray,
    borderColor: Colors.drsGray,
  },
  tabLabel: { ...Type.caption, fontSize: 13, fontWeight: "500", color: Colors.drsGray },
  tabLabelActive: { color: "#fff" },
  tabCount: {
    backgroundColor: "#fff",
    paddingHorizontal: 6,
    paddingVertical: 1,
    borderRadius: 10,
  },
  tabCountActive: { backgroundColor: "rgba(255,255,255,0.9)" },
  tabCountLabel: { ...Type.caption, fontSize: 11, fontWeight: "700", color: Colors.drsGrayLight },
  list: {
    paddingHorizontal: Spacing.md,
    paddingTop: Spacing.md,
    paddingBottom: 140,
  },
  group: {
    ...Type.caption,
    fontSize: 12,
    fontWeight: "700",
    color: Colors.drsGrayLight,
    letterSpacing: 0.5,
    marginTop: Spacing.md,
    marginBottom: Spacing.sm,
    marginHorizontal: 4,
  },
  card: {
    flexDirection: "row",
    gap: Spacing.sm,
    backgroundColor: Colors.surfaceBase,
    borderRadius: Radii.drs,
    padding: 14,
    marginBottom: Spacing.sm,
    borderLeftWidth: 4,
    borderLeftColor: "transparent",
    ...Shadows.sm,
  },
  sev: {
    width: 32,
    height: 32,
    borderRadius: 16,
    alignItems: "center",
    justifyContent: "center",
  },
  sevLabel: { ...Type.caption, fontSize: 11, fontWeight: "700" },
  cTop: {
    flexDirection: "row",
    justifyContent: "space-between",
    alignItems: "baseline",
    gap: Spacing.sm,
  },
  rvm: { ...Type.bodyBold, fontSize: 15, color: Colors.drsGray },
  time: { ...Type.caption, color: Colors.drsGrayLight },
  code: {
    ...Type.caption,
    fontSize: 13,
    fontWeight: "500",
    color: Colors.drsGray,
    marginTop: 2,
  },
  desc: { ...Type.caption, fontSize: 13, color: Colors.textSecondary, marginTop: 4 },
  meta: {
    flexDirection: "row",
    gap: 6,
    marginTop: 8,
    flexWrap: "wrap",
  },
  chip: {
    paddingHorizontal: 8,
    paddingVertical: 3,
    borderRadius: 6,
  },
  chipLabel: { ...Type.caption, fontSize: 11, fontWeight: "600" },
  fab: {
    position: "absolute",
    right: 20,
    bottom: 24,
    width: 56,
    height: 56,
    borderRadius: 28,
    backgroundColor: Colors.drsGreen,
    alignItems: "center",
    justifyContent: "center",
    ...Shadows.md,
  },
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
