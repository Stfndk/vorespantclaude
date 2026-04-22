/**
 * Pickup list tab.
 *
 * Extracts the "next pickup" summary from `/api/v1/today` so the tab can
 * render without a separate round-trip. A future paginated
 * `/api/v1/pickups?range=7d` endpoint can replace this once the backend
 * supports it; wiring uses the same react-query client so swapping the
 * query is a one-line change.
 */

import { useMemo } from "react";
import {
  ActivityIndicator,
  FlatList,
  Pressable,
  RefreshControl,
  StyleSheet,
  Text,
  View,
} from "react-native";
import { SafeAreaView } from "react-native-safe-area-context";
import { router } from "expo-router";
import { MaterialCommunityIcons } from "@expo/vector-icons";
import { Colors, Radii, Shadows, Spacing, Type } from "@/constants/theme";
import { useToday } from "@/lib/features/today/useToday";
import type { PickupSummary } from "@/lib/features/today/types";

/** Human-readable label for a pickup status — Danish. */
const STATUS_LABEL: Record<PickupSummary["status"], string> = {
  scheduled: "Planlagt",
  "en-route": "Chauffør på vej",
  arrived: "Ankommet",
  completed: "Afsluttet",
};

/** Chip colour palette keyed on pickup status. */
function statusTone(status: PickupSummary["status"]): {
  bg: string;
  fg: string;
} {
  switch (status) {
    case "en-route":
    case "arrived":
      return { bg: "#ecf6db", fg: Colors.drsGreenDark };
    case "completed":
      return { bg: "#e6ecf9", fg: Colors.drsNavy };
    case "scheduled":
    default:
      return { bg: "#f0f0ee", fg: Colors.drsGray };
  }
}

function fmtTime(iso: string): string {
  const d = new Date(iso);
  return `${pad(d.getHours())}.${pad(d.getMinutes())}`;
}

function fmtDate(iso: string): string {
  const d = new Date(iso);
  return d.toLocaleDateString("da-DK", {
    weekday: "long",
    day: "numeric",
    month: "short",
  });
}

function pad(n: number): string {
  return n.toString().padStart(2, "0");
}

export default function PickupsTab() {
  const { data, isPending, isError, refetch, isRefetching } = useToday();

  const items: PickupSummary[] = useMemo(
    () => (data?.nextPickup ? [data.nextPickup] : []),
    [data?.nextPickup],
  );

  return (
    <SafeAreaView style={styles.root} edges={["top"]}>
      <View style={styles.header}>
        <Text style={styles.h1}>Afhentninger</Text>
        <Text style={styles.sub}>Planlagte og igangværende hos din butik</Text>
      </View>

      {isPending && !data ? (
        <View style={styles.placeholder}>
          <ActivityIndicator color={Colors.drsGreenDark} />
        </View>
      ) : isError && !data ? (
        <View style={styles.placeholder}>
          <Text style={styles.err}>
            Kunne ikke hente afhentninger. Træk ned for at prøve igen.
          </Text>
        </View>
      ) : (
        <FlatList
          data={items}
          keyExtractor={(it) => it.id}
          contentContainerStyle={styles.list}
          refreshControl={
            <RefreshControl
              refreshing={isRefetching}
              onRefresh={() => void refetch()}
              colors={[Colors.drsGreenDark]}
              tintColor={Colors.drsGreenDark}
            />
          }
          ListEmptyComponent={<EmptyState />}
          renderItem={({ item }) => <PickupRow item={item} />}
          ItemSeparatorComponent={() => <View style={{ height: Spacing.sm }} />}
        />
      )}
    </SafeAreaView>
  );
}

function PickupRow({ item }: { item: PickupSummary }) {
  const tone = statusTone(item.status);
  const driverLabel = item.driver
    ? item.driver.etaLabel
      ? `${item.driver.name} · ${item.driver.etaLabel}`
      : item.driver.name
    : "Chauffør tildeles senere";
  return (
    <Pressable
      onPress={() => router.push(`/pickups/${item.id}`)}
      style={({ pressed }) => [styles.card, pressed && { opacity: 0.9 }]}
    >
      <View style={styles.rowTop}>
        <View style={{ flex: 1 }}>
          <Text style={styles.date}>{fmtDate(item.startsAt)}</Text>
          <Text style={styles.time}>
            {fmtTime(item.startsAt)} – {fmtTime(item.endsAt)}
          </Text>
        </View>
        <View style={[styles.chip, { backgroundColor: tone.bg }]}>
          <Text style={[styles.chipLabel, { color: tone.fg }]}>
            {STATUS_LABEL[item.status]}
          </Text>
        </View>
      </View>

      <View style={styles.rowMeta}>
        <MaterialCommunityIcons
          name="account-circle-outline"
          size={18}
          color={Colors.textSecondary}
        />
        <Text style={styles.meta}>{driverLabel}</Text>
      </View>

      <View style={styles.rowMeta}>
        <MaterialCommunityIcons
          name="cube-outline"
          size={18}
          color={Colors.textSecondary}
        />
        <Text style={styles.meta}>
          {item.boxCount} CS-bokse · rute {item.route}
        </Text>
      </View>
    </Pressable>
  );
}

function EmptyState() {
  return (
    <View style={styles.empty}>
      <MaterialCommunityIcons
        name="truck-check-outline"
        size={48}
        color={Colors.drsGrayLight}
      />
      <Text style={styles.emptyTitle}>Ingen afhentninger planlagt</Text>
      <Text style={styles.emptyBody}>
        Når Dansk Retursystem planlægger en afhentning, vises den her.
      </Text>
    </View>
  );
}

const styles = StyleSheet.create({
  root: { flex: 1, backgroundColor: Colors.surfacePage },
  header: {
    paddingHorizontal: Spacing.lg,
    paddingTop: Spacing.md,
    paddingBottom: Spacing.sm,
  },
  h1: { ...Type.display, color: Colors.drsGray },
  sub: { ...Type.body, color: Colors.textSecondary, marginTop: 2 },
  list: {
    paddingHorizontal: Spacing.lg,
    paddingTop: Spacing.sm,
    paddingBottom: Spacing.xxl,
  },
  placeholder: {
    flex: 1,
    alignItems: "center",
    justifyContent: "center",
    paddingHorizontal: Spacing.lg,
  },
  err: { ...Type.body, color: Colors.error, textAlign: "center" },
  card: {
    backgroundColor: Colors.surfaceRaised,
    borderRadius: Radii.drs,
    padding: Spacing.md,
    ...Shadows.sm,
  },
  rowTop: {
    flexDirection: "row",
    alignItems: "flex-start",
    marginBottom: Spacing.sm,
  },
  date: { ...Type.bodyBold, color: Colors.drsGray },
  time: { ...Type.body, color: Colors.textSecondary, marginTop: 2 },
  chip: {
    paddingHorizontal: Spacing.sm,
    paddingVertical: 4,
    borderRadius: Radii.full,
  },
  chipLabel: { ...Type.caption, fontWeight: "600" },
  rowMeta: {
    flexDirection: "row",
    alignItems: "center",
    gap: Spacing.xs,
    marginTop: 2,
  },
  meta: { ...Type.caption, color: Colors.textSecondary },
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
