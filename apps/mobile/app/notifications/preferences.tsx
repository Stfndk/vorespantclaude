/**
 * Notifications preferences (SCR-101).
 *
 * Per-category toggle + channel selector + minimum-severity radio. Quiet
 * hours are shown as read-only for now with a "kommer snart" hint — the
 * back-end accepts the fields but the app doesn't expose the pickers until
 * the time-picker design is approved (documented in flows-store.md).
 */

import { useEffect, useState } from "react";
import {
  ActivityIndicator,
  Alert,
  Pressable,
  ScrollView,
  StyleSheet,
  Switch,
  Text,
  View,
} from "react-native";
import { SafeAreaView } from "react-native-safe-area-context";
import { router, Stack } from "expo-router";
import { MaterialCommunityIcons } from "@expo/vector-icons";
import { Colors, Radii, Shadows, Spacing, Type } from "@/constants/theme";
import {
  usePreferences,
  useSavePreferences,
} from "@/lib/features/notifications/useNotifications";
import type {
  CategoryPreference,
  NotificationCategory,
  NotificationChannel,
  NotificationSeverity,
  PreferencesPayload,
} from "@/lib/features/notifications/types";

const CATEGORY_LABELS: Record<NotificationCategory, string> = {
  alarmer: "Alarmer",
  godkendelser: "Godkendelser",
  afhentninger: "Afhentninger",
  service: "Service",
  personale: "Personale",
  rapporter: "Rapporter",
};

const CATEGORY_HINTS: Record<NotificationCategory, string> = {
  alarmer: "Kritiske RVM-alarmer og P1/P2-sager",
  godkendelser: "Områdeleder-godkendelser klar til dig",
  afhentninger: "Opdateringer om afhentninger og bokse",
  service: "Servicesager og reparationer",
  personale: "Vagtplan, onboarding og HR",
  rapporter: "Daglige og ugentlige rapporter",
};

const CHANNELS: ReadonlyArray<{ id: NotificationChannel; label: string }> = [
  { id: "inapp", label: "I app" },
  { id: "push", label: "Push" },
  { id: "email", label: "E-mail" },
  { id: "sms", label: "SMS" },
];

const SEVERITIES: ReadonlyArray<{ id: NotificationSeverity; label: string }> = [
  { id: "info", label: "Alle" },
  { id: "warning", label: "Advarsler og kritiske" },
  { id: "critical", label: "Kun kritiske" },
];

export default function NotificationsPreferences() {
  const { data, isPending, isError, refetch } = usePreferences();
  const save = useSavePreferences();
  const [draft, setDraft] = useState<PreferencesPayload | null>(null);

  useEffect(() => {
    if (data) setDraft(data);
  }, [data]);

  const dirty = useDirty(data, draft);

  const updateCategory = (
    category: NotificationCategory,
    patch: Partial<CategoryPreference>,
  ) => {
    setDraft((prev) =>
      prev === null
        ? prev
        : {
            preferences: prev.preferences.map((p) =>
              p.category === category ? { ...p, ...patch } : p,
            ),
          },
    );
  };

  const onSave = () => {
    if (!draft) return;
    save.mutate(draft, {
      onSuccess: () => {
        Alert.alert(
          "Gemt",
          "Dine indstillinger er opdateret.",
          [{ text: "OK", onPress: () => router.back() }],
          { cancelable: true },
        );
      },
      onError: () =>
        Alert.alert(
          "Kunne ikke gemme",
          "Tjek din forbindelse og prøv igen.",
        ),
    });
  };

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
        <Text style={styles.h1}>Indstillinger</Text>
        <View style={styles.iconBtn} />
      </View>

      {isPending && !data ? (
        <View style={styles.placeholder}>
          <ActivityIndicator color={Colors.drsGreenDark} />
        </View>
      ) : isError && !data ? (
        <View style={styles.placeholder}>
          <Text style={styles.err}>
            Kunne ikke indlæse dine indstillinger.
          </Text>
          <Pressable
            onPress={() => void refetch()}
            style={styles.retryBtn}
          >
            <Text style={styles.retryLabel}>Prøv igen</Text>
          </Pressable>
        </View>
      ) : draft === null ? null : (
        <>
          <ScrollView
            contentContainerStyle={styles.list}
            showsVerticalScrollIndicator={false}
          >
            <Text style={styles.intro}>
              Vælg hvilke beskeder du vil modtage — og hvordan.
            </Text>

            {draft.preferences.map((pref) => (
              <CategoryCard
                key={pref.category}
                pref={pref}
                onUpdate={(patch) => updateCategory(pref.category, patch)}
              />
            ))}

            <View style={styles.quietCard}>
              <View style={styles.rowBetween}>
                <View style={{ flex: 1 }}>
                  <Text style={styles.cardTitle}>Stilleperiode</Text>
                  <Text style={styles.cardHint}>
                    Modtag kun kritiske beskeder om natten. Kommer snart.
                  </Text>
                </View>
                <MaterialCommunityIcons
                  name="sleep"
                  size={22}
                  color={Colors.drsGrayLight}
                />
              </View>
            </View>
          </ScrollView>

          <View style={styles.footer}>
            <Pressable
              onPress={onSave}
              disabled={!dirty || save.isPending}
              style={({ pressed }) => [
                styles.saveBtn,
                (!dirty || save.isPending) && { backgroundColor: Colors.drsGrayLight },
                pressed && dirty && { opacity: 0.92 },
              ]}
            >
              {save.isPending ? (
                <ActivityIndicator color="#fff" />
              ) : (
                <Text style={styles.saveLabel}>Gem</Text>
              )}
            </Pressable>
          </View>
        </>
      )}
    </SafeAreaView>
  );
}

function CategoryCard({
  pref,
  onUpdate,
}: {
  pref: CategoryPreference;
  onUpdate: (patch: Partial<CategoryPreference>) => void;
}) {
  const toggleChannel = (channel: NotificationChannel) => {
    const has = pref.channels.includes(channel);
    const next = has
      ? pref.channels.filter((c) => c !== channel)
      : [...pref.channels, channel];
    onUpdate({ channels: next });
  };

  return (
    <View style={styles.card}>
      <View style={styles.rowBetween}>
        <View style={{ flex: 1 }}>
          <Text style={styles.cardTitle}>{CATEGORY_LABELS[pref.category]}</Text>
          <Text style={styles.cardHint}>{CATEGORY_HINTS[pref.category]}</Text>
        </View>
        <Switch
          value={pref.enabled}
          onValueChange={(enabled) => onUpdate({ enabled })}
          trackColor={{ false: "#e4e4e2", true: Colors.drsGreen }}
          thumbColor="#fff"
        />
      </View>

      {pref.enabled ? (
        <>
          <Text style={styles.subLabel}>Kanaler</Text>
          <View style={styles.chipRow}>
            {CHANNELS.map((c) => {
              const on = pref.channels.includes(c.id);
              return (
                <Pressable
                  key={c.id}
                  onPress={() => toggleChannel(c.id)}
                  style={[styles.chip, on && styles.chipOn]}
                >
                  <MaterialCommunityIcons
                    name={on ? "check" : "plus"}
                    size={14}
                    color={on ? "#fff" : Colors.drsGray}
                  />
                  <Text style={[styles.chipLabel, on && styles.chipLabelOn]}>
                    {c.label}
                  </Text>
                </Pressable>
              );
            })}
          </View>

          <Text style={styles.subLabel}>Minimum-niveau</Text>
          <View style={styles.sevRow}>
            {SEVERITIES.map((s) => {
              const on = pref.minimumSeverity === s.id;
              return (
                <Pressable
                  key={s.id}
                  onPress={() => onUpdate({ minimumSeverity: s.id })}
                  style={[styles.sevBtn, on && styles.sevBtnOn]}
                >
                  <Text style={[styles.sevLabel, on && styles.sevLabelOn]}>
                    {s.label}
                  </Text>
                </Pressable>
              );
            })}
          </View>
        </>
      ) : null}
    </View>
  );
}

/** Whether `draft` differs from the server-loaded `data`. */
function useDirty(
  data: PreferencesPayload | undefined,
  draft: PreferencesPayload | null,
): boolean {
  if (!data || !draft) return false;
  if (data.preferences.length !== draft.preferences.length) return true;
  for (let i = 0; i < data.preferences.length; i++) {
    const a = data.preferences[i];
    const b = draft.preferences[i];
    if (!a || !b) return true;
    if (a.category !== b.category) return true;
    if (a.enabled !== b.enabled) return true;
    if (a.minimumSeverity !== b.minimumSeverity) return true;
    if (a.quietHoursStart !== b.quietHoursStart) return true;
    if (a.quietHoursEnd !== b.quietHoursEnd) return true;
    if (a.channels.length !== b.channels.length) return true;
    const aSet = new Set(a.channels);
    for (const c of b.channels) if (!aSet.has(c)) return true;
  }
  return false;
}

const styles = StyleSheet.create({
  root: { flex: 1, backgroundColor: Colors.surfacePage },
  header: {
    flexDirection: "row",
    alignItems: "center",
    justifyContent: "space-between",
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
  list: {
    padding: Spacing.md,
    paddingBottom: 120,
    gap: Spacing.md,
  },
  intro: { ...Type.body, color: Colors.textSecondary, marginBottom: 4 },
  card: {
    backgroundColor: Colors.surfaceBase,
    borderRadius: Radii.drs,
    padding: Spacing.md,
    gap: Spacing.sm,
    ...Shadows.sm,
  },
  quietCard: {
    backgroundColor: Colors.surfaceBase,
    borderRadius: Radii.drs,
    padding: Spacing.md,
    ...Shadows.sm,
  },
  rowBetween: {
    flexDirection: "row",
    alignItems: "center",
    justifyContent: "space-between",
    gap: Spacing.md,
  },
  cardTitle: { ...Type.bodyBold, color: Colors.drsGray },
  cardHint: { ...Type.caption, fontSize: 13, color: Colors.textSecondary, marginTop: 2 },
  subLabel: {
    ...Type.caption,
    fontSize: 12,
    fontWeight: "700",
    color: Colors.drsGrayLight,
    letterSpacing: 0.4,
    marginTop: Spacing.sm,
  },
  chipRow: { flexDirection: "row", flexWrap: "wrap", gap: Spacing.sm },
  chip: {
    flexDirection: "row",
    alignItems: "center",
    gap: 4,
    paddingHorizontal: 12,
    paddingVertical: 6,
    borderRadius: 16,
    borderWidth: 1,
    borderColor: "#e4e4e2",
    backgroundColor: Colors.surfacePage,
  },
  chipOn: { backgroundColor: Colors.drsGreenDark, borderColor: Colors.drsGreenDark },
  chipLabel: { ...Type.caption, fontSize: 13, fontWeight: "500", color: Colors.drsGray },
  chipLabelOn: { color: "#fff" },
  sevRow: { flexDirection: "row", gap: Spacing.sm, flexWrap: "wrap" },
  sevBtn: {
    flexGrow: 1,
    paddingVertical: 8,
    paddingHorizontal: 12,
    borderRadius: Radii.md,
    borderWidth: 1,
    borderColor: "#e4e4e2",
    backgroundColor: Colors.surfacePage,
    alignItems: "center",
  },
  sevBtnOn: { backgroundColor: Colors.drsGray, borderColor: Colors.drsGray },
  sevLabel: { ...Type.caption, fontSize: 12, fontWeight: "600", color: Colors.drsGray },
  sevLabelOn: { color: "#fff" },
  footer: {
    paddingHorizontal: Spacing.md,
    paddingVertical: Spacing.md,
    backgroundColor: Colors.surfaceBase,
    borderTopWidth: 1,
    borderTopColor: "#e4e4e2",
  },
  saveBtn: {
    backgroundColor: Colors.drsGreen,
    borderRadius: Radii.drs,
    paddingVertical: 14,
    alignItems: "center",
  },
  saveLabel: { ...Type.bodyBold, color: "#fff" },
  placeholder: {
    flex: 1,
    alignItems: "center",
    justifyContent: "center",
    paddingHorizontal: Spacing.lg,
    gap: Spacing.md,
  },
  err: { ...Type.body, color: Colors.error, textAlign: "center" },
  retryBtn: {
    paddingHorizontal: Spacing.md,
    paddingVertical: 10,
    borderRadius: Radii.drs,
    backgroundColor: Colors.drsGreenDark,
  },
  retryLabel: { ...Type.bodyBold, color: "#fff" },
});
