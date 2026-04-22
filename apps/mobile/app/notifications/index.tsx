/**
 * Notifications inbox (SCR-100).
 *
 * Paged infinite list grouped by day (Today / Yesterday / ISO date). Users
 * swipe/tap a row to mark-as-read and to deep-link into the underlying
 * alarm, pickup, approval, or case. "Markér alle som læst" and a category
 * chip filter live in the header.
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
  useInbox,
  useMarkAllRead,
  useMarkRead,
} from "@/lib/features/notifications/useNotifications";
import type {
  InboxItem,
  NotificationCategory,
  NotificationSeverity,
} from "@/lib/features/notifications/types";

type CategoryOrAll = NotificationCategory | "all";

const CATEGORY_TABS: ReadonlyArray<{ id: CategoryOrAll; label: string }> = [
  { id: "all", label: "Alle" },
  { id: "alarmer", label: "Alarmer" },
  { id: "godkendelser", label: "Godkendelser" },
  { id: "afhentninger", label: "Afhentninger" },
  { id: "service", label: "Service" },
  { id: "personale", label: "Personale" },
  { id: "rapporter", label: "Rapporter" },
];

type Row =
  | { kind: "group"; key: string; label: string }
  | { kind: "item"; key: string; item: InboxItem };

/** Group inbox items by calendar day in the user's local TZ. */
function buildRows(items: readonly InboxItem[], now: Date = new Date()): Row[] {
  if (items.length === 0) return [];
  const rows: Row[] = [];
  const today = toLocalDate(now);
  const yesterday = new Date(today);
  yesterday.setDate(yesterday.getDate() - 1);

  let currentKey = "";
  for (const item of items) {
    const d = toLocalDate(new Date(item.createdUtc));
    const key = d.toISOString().slice(0, 10);
    if (key !== currentKey) {
      currentKey = key;
      let label: string;
      if (sameDay(d, today)) label = "I dag";
      else if (sameDay(d, yesterday)) label = "I går";
      else label = formatDanishDate(d);
      rows.push({ kind: "group", key: `g:${key}`, label });
    }
    rows.push({ kind: "item", key: item.id, item });
  }
  return rows;
}

function toLocalDate(d: Date): Date {
  return new Date(d.getFullYear(), d.getMonth(), d.getDate());
}

function sameDay(a: Date, b: Date): boolean {
  return (
    a.getFullYear() === b.getFullYear() &&
    a.getMonth() === b.getMonth() &&
    a.getDate() === b.getDate()
  );
}

function formatDanishDate(d: Date): string {
  const months = ["jan", "feb", "mar", "apr", "maj", "jun", "jul", "aug", "sep", "okt", "nov", "dec"];
  const day = d.getDate();
  const month = months[d.getMonth()] ?? "";
  return `${day}. ${month}.`;
}

export default function NotificationsInbox() {
  const [category, setCategory] = useState<CategoryOrAll>("all");
  const opts = useMemo(
    () => (category === "all" ? {} : { category }),
    [category],
  );
  const {
    data,
    isPending,
    isError,
    refetch,
    isRefetching,
    fetchNextPage,
    hasNextPage,
    isFetchingNextPage,
  } = useInbox(opts);

  const markAllRead = useMarkAllRead();

  const items = useMemo(
    () => (data?.pages ?? []).flatMap((p) => p.items),
    [data],
  );
  const rows = useMemo(() => buildRows(items), [items]);
  const totalUnread = data?.pages[0]?.unreadCount ?? 0;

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
          <Text style={styles.h1}>Indbakke</Text>
          <Pressable
            onPress={() => router.push("/notifications/preferences")}
            accessibilityLabel="Indstillinger"
            style={styles.iconBtn}
          >
            <MaterialCommunityIcons
              name="cog-outline"
              size={22}
              color={Colors.drsGray}
            />
          </Pressable>
        </View>

        <View style={styles.subRow}>
          <Text style={styles.subHint}>
            {totalUnread > 0
              ? `${totalUnread} ulæste`
              : "Alle beskeder læst"}
          </Text>
          {totalUnread > 0 ? (
            <Pressable
              onPress={() => markAllRead.mutate()}
              disabled={markAllRead.isPending}
              hitSlop={8}
            >
              <Text
                style={[
                  styles.linkBtn,
                  markAllRead.isPending && { opacity: 0.5 },
                ]}
              >
                Markér alle som læst
              </Text>
            </Pressable>
          ) : null}
        </View>

        <FlatList
          horizontal
          showsHorizontalScrollIndicator={false}
          data={CATEGORY_TABS}
          keyExtractor={(t) => t.id}
          contentContainerStyle={{ gap: Spacing.sm, paddingTop: Spacing.sm }}
          renderItem={({ item }) => (
            <CategoryChip
              label={item.label}
              active={item.id === category}
              onPress={() => setCategory(item.id)}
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
            Kunne ikke hente indbakken. Træk ned for at prøve igen.
          </Text>
        </View>
      ) : (
        <FlatList
          data={rows}
          keyExtractor={(r) => r.key}
          renderItem={renderRow}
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
          onEndReachedThreshold={0.4}
          onEndReached={() => {
            if (hasNextPage && !isFetchingNextPage) void fetchNextPage();
          }}
          ListFooterComponent={
            isFetchingNextPage ? (
              <View style={styles.pageLoader}>
                <ActivityIndicator color={Colors.drsGrayLight} />
              </View>
            ) : null
          }
        />
      )}
    </SafeAreaView>
  );
}

function renderRow({ item }: ListRenderItemInfo<Row>) {
  if (item.kind === "group") {
    return <Text style={styles.group}>{item.label.toUpperCase()}</Text>;
  }
  return <InboxRow item={item.item} />;
}

function InboxRow({ item }: { item: InboxItem }) {
  const markRead = useMarkRead();
  const unread = item.readUtc === null;
  return (
    <Pressable
      onPress={() => {
        if (unread) markRead.mutate(item.id);
        if (item.deepLink) router.push(item.deepLink as never);
      }}
      style={({ pressed }) => [
        styles.row,
        pressed && { opacity: 0.92 },
        unread && { borderLeftColor: toneColor(item.severity) },
      ]}
    >
      <View style={[styles.iconCircle, { backgroundColor: toneBg(item.severity) }]}>
        <MaterialCommunityIcons
          name={iconFor(item.category)}
          size={18}
          color={toneColor(item.severity)}
        />
      </View>
      <View style={{ flex: 1, gap: 2 }}>
        <View style={styles.rowTop}>
          <Text
            style={[styles.rowTitle, unread && { fontWeight: "700" }]}
            numberOfLines={1}
          >
            {item.title}
          </Text>
          <Text style={styles.rowTime}>{shortTime(item.createdUtc)}</Text>
        </View>
        <Text style={styles.rowBody} numberOfLines={2}>
          {item.body}
        </Text>
      </View>
      {unread ? <View style={styles.dot} /> : null}
    </Pressable>
  );
}

function CategoryChip({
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
      style={[styles.chip, active && styles.chipActive]}
    >
      <Text style={[styles.chipLabel, active && styles.chipLabelActive]}>
        {label}
      </Text>
    </Pressable>
  );
}

function EmptyState() {
  return (
    <View style={styles.empty}>
      <MaterialCommunityIcons name="bell-check-outline" size={48} color={Colors.drsGreen} />
      <Text style={styles.emptyTitle}>Ingen beskeder</Text>
      <Text style={styles.emptyBody}>
        Når der sker noget, du skal handle på, vises det her.
      </Text>
    </View>
  );
}

function iconFor(category: NotificationCategory): React.ComponentProps<typeof MaterialCommunityIcons>["name"] {
  switch (category) {
    case "alarmer":
      return "alert-outline";
    case "godkendelser":
      return "check-decagram-outline";
    case "afhentninger":
      return "truck-outline";
    case "service":
      return "wrench-outline";
    case "personale":
      return "account-group-outline";
    case "rapporter":
      return "file-chart-outline";
  }
}

function toneColor(sev: NotificationSeverity): string {
  switch (sev) {
    case "info":
      return Colors.drsBlue;
    case "warning":
      return Colors.drsOrange;
    case "critical":
      return Colors.error;
  }
}

function toneBg(sev: NotificationSeverity): string {
  switch (sev) {
    case "info":
      return "#e3f4fb";
    case "warning":
      return "#fdeddd";
    case "critical":
      return "#fce4e0";
  }
}

function shortTime(iso: string): string {
  const d = new Date(iso);
  if (Number.isNaN(d.getTime())) return "";
  const hh = String(d.getHours()).padStart(2, "0");
  const mm = String(d.getMinutes()).padStart(2, "0");
  return `${hh}:${mm}`;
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
  subRow: {
    flexDirection: "row",
    justifyContent: "space-between",
    alignItems: "center",
    marginTop: Spacing.sm,
  },
  subHint: { ...Type.caption, fontSize: 13, color: Colors.textSecondary },
  linkBtn: {
    ...Type.caption,
    fontSize: 13,
    fontWeight: "600",
    color: Colors.drsGreenDark,
  },
  chip: {
    paddingHorizontal: 14,
    paddingVertical: 8,
    borderRadius: 20,
    borderWidth: 1,
    borderColor: "#e4e4e2",
    backgroundColor: Colors.surfacePage,
  },
  chipActive: { backgroundColor: Colors.drsGray, borderColor: Colors.drsGray },
  chipLabel: { ...Type.caption, fontSize: 13, fontWeight: "500", color: Colors.drsGray },
  chipLabelActive: { color: "#fff" },
  list: {
    paddingHorizontal: Spacing.md,
    paddingTop: Spacing.md,
    paddingBottom: 60,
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
  row: {
    flexDirection: "row",
    alignItems: "flex-start",
    gap: Spacing.sm,
    backgroundColor: Colors.surfaceBase,
    borderRadius: Radii.drs,
    padding: 12,
    marginBottom: Spacing.sm,
    borderLeftWidth: 3,
    borderLeftColor: "transparent",
    ...Shadows.sm,
  },
  iconCircle: {
    width: 32,
    height: 32,
    borderRadius: 16,
    alignItems: "center",
    justifyContent: "center",
  },
  rowTop: {
    flexDirection: "row",
    justifyContent: "space-between",
    alignItems: "baseline",
    gap: Spacing.sm,
  },
  rowTitle: { ...Type.body, color: Colors.drsGray, flex: 1 },
  rowTime: { ...Type.caption, color: Colors.drsGrayLight },
  rowBody: { ...Type.caption, fontSize: 13, color: Colors.textSecondary, lineHeight: 18 },
  dot: {
    width: 8,
    height: 8,
    borderRadius: 4,
    backgroundColor: Colors.drsGreen,
    marginTop: 12,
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
  pageLoader: {
    paddingVertical: Spacing.md,
    alignItems: "center",
  },
});
