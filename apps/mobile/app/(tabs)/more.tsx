/**
 * "Mere" tab — parent screen for secondary flows.
 *
 * Groups lower-frequency destinations (notifications, store switcher,
 * preferences, profile) behind one tab so the bottom bar stays on the
 * four primary jobs (Today, Pickups, Alarms, KPIs). Logout lives here
 * because it's an infrequent destructive action — no accidental taps.
 */

import { Pressable, ScrollView, StyleSheet, Text, View } from "react-native";
import { SafeAreaView } from "react-native-safe-area-context";
import { router } from "expo-router";
import { MaterialCommunityIcons } from "@expo/vector-icons";
import { Colors, Radii, Shadows, Spacing, Type } from "@/constants/theme";
import { useAuth } from "@/stores/auth.store";

type IconName = React.ComponentProps<typeof MaterialCommunityIcons>["name"];

interface Row {
  readonly icon: IconName;
  readonly label: string;
  readonly sub?: string;
  readonly onPress: () => void;
  readonly tone?: "default" | "danger";
}

export default function MoreTab() {
  const clear = useAuth((s) => s.clear);

  const top: readonly Row[] = [
    {
      icon: "bell-outline",
      label: "Notifikationer",
      sub: "Push-indstillinger og historik",
      onPress: () => router.push("/notifications"),
    },
    {
      icon: "store-outline",
      label: "Skift butik",
      sub: "Vælg en anden butik eller region",
      onPress: () => router.push("/stores/switch"),
    },
    {
      icon: "qrcode-scan",
      label: "Scan",
      sub: "Scan en CS-boks eller RVM",
      onPress: () => router.push("/scan"),
    },
  ];

  const secondary: readonly Row[] = [
    {
      icon: "account-circle-outline",
      label: "Min profil",
      sub: "Navn, rolle, kontaktoplysninger",
      onPress: () => router.push("/profile"),
    },
    {
      icon: "shield-lock-outline",
      label: "Sikkerhed",
      sub: "Biometri og to-faktor",
      onPress: () => router.push("/security"),
    },
    {
      icon: "help-circle-outline",
      label: "Hjælp og support",
      sub: "Kontakt DRS eller åbn en sag",
      onPress: () => router.push("/support"),
    },
    {
      icon: "information-outline",
      label: "Om Vores Pant",
      sub: "Version, licenser, vilkår",
      onPress: () => router.push("/about"),
    },
  ];

  return (
    <SafeAreaView style={styles.root} edges={["top"]}>
      <View style={styles.header}>
        <Text style={styles.h1}>Mere</Text>
      </View>

      <ScrollView contentContainerStyle={styles.list}>
        <Section>
          {top.map((r) => (
            <RowItem key={r.label} row={r} />
          ))}
        </Section>

        <Section>
          {secondary.map((r) => (
            <RowItem key={r.label} row={r} />
          ))}
        </Section>

        <Section>
          <RowItem
            row={{
              icon: "logout",
              label: "Log ud",
              onPress: () => clear(),
              tone: "danger",
            }}
          />
        </Section>
      </ScrollView>
    </SafeAreaView>
  );
}

function Section({ children }: { children: React.ReactNode }) {
  return <View style={styles.section}>{children}</View>;
}

function RowItem({ row }: { row: Row }) {
  const isDanger = row.tone === "danger";
  const labelColor = isDanger ? Colors.error : Colors.drsGray;
  return (
    <Pressable
      onPress={row.onPress}
      style={({ pressed }) => [styles.row, pressed && { opacity: 0.85 }]}
    >
      <MaterialCommunityIcons
        name={row.icon}
        size={22}
        color={isDanger ? Colors.error : Colors.drsGreenDark}
      />
      <View style={{ flex: 1 }}>
        <Text style={[styles.rowLabel, { color: labelColor }]}>{row.label}</Text>
        {row.sub ? <Text style={styles.rowSub}>{row.sub}</Text> : null}
      </View>
      {!isDanger ? (
        <MaterialCommunityIcons
          name="chevron-right"
          size={22}
          color={Colors.drsGrayLight}
        />
      ) : null}
    </Pressable>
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
  list: {
    paddingHorizontal: Spacing.lg,
    paddingTop: Spacing.sm,
    paddingBottom: Spacing.xxl,
    gap: Spacing.md,
  },
  section: {
    backgroundColor: Colors.surfaceBase,
    borderRadius: Radii.drs,
    overflow: "hidden",
    ...Shadows.sm,
  },
  row: {
    flexDirection: "row",
    alignItems: "center",
    gap: Spacing.md,
    paddingHorizontal: Spacing.md,
    paddingVertical: 14,
    borderBottomWidth: 1,
    borderBottomColor: "#f0f0ee",
  },
  rowLabel: { ...Type.bodyBold, color: Colors.drsGray },
  rowSub: { ...Type.caption, color: Colors.textSecondary, marginTop: 2 },
});
