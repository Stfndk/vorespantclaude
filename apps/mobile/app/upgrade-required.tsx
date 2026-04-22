/**
 * Force-upgrade gate (SCR-102).
 *
 * Rendered by the root layout instead of the normal `<Stack>` when
 * {@link useForceUpgrade} returns `status: "required"`. The user can't
 * navigate past this screen — the only action is to open the platform
 * store listing. A Sentry breadcrumb is already dropped by the hook so we
 * can see how often this screen is presented.
 */

import { useCallback } from "react";
import {
  Image,
  Linking,
  Platform,
  Pressable,
  StyleSheet,
  Text,
  View,
} from "react-native";
import { SafeAreaView } from "react-native-safe-area-context";
import { MaterialCommunityIcons } from "@expo/vector-icons";
import { Colors, Radii, Spacing, Type } from "@/constants/theme";

interface UpgradeRequiredScreenProps {
  readonly currentVersion: string;
  readonly minimumVersion: string | null;
  readonly storeUrl: string | null;
}

export default function UpgradeRequiredScreen({
  currentVersion,
  minimumVersion,
  storeUrl,
}: UpgradeRequiredScreenProps) {
  const onOpenStore = useCallback(() => {
    const url = storeUrl ?? defaultStoreUrl();
    void Linking.openURL(url).catch(() => {
      /* no-op — Linking will raise in dev-client if no handler exists */
    });
  }, [storeUrl]);

  return (
    <SafeAreaView style={styles.root} edges={["top", "bottom"]}>
      <View style={styles.inner}>
        <View style={styles.iconBubble}>
          <MaterialCommunityIcons name="cellphone-arrow-down" size={48} color="#fff" />
        </View>
        <Text style={styles.title}>Opdatering påkrævet</Text>
        <Text style={styles.body}>
          Vores Pant skal opdateres, før du kan fortsætte. Den installerede version
          understøttes ikke længere af vores servere.
        </Text>
        <View style={styles.versionCard}>
          <Row label="Installeret" value={currentVersion} />
          <View style={styles.divider} />
          <Row
            label="Minimumsversion"
            value={minimumVersion ?? "—"}
            emphasis
          />
        </View>
        <Pressable
          onPress={onOpenStore}
          accessibilityRole="button"
          accessibilityLabel="Åbn App Store eller Play Store for at opdatere"
          style={({ pressed }) => [styles.cta, pressed && { opacity: 0.92 }]}
        >
          <MaterialCommunityIcons name="open-in-new" size={18} color="#fff" />
          <Text style={styles.ctaLabel}>Opdater nu</Text>
        </Pressable>
        <Text style={styles.hint}>
          Har du spørgsmål? Kontakt din områdechef eller DRS support.
        </Text>
      </View>
      <Image
        source={require("../assets/splash.png")}
        resizeMode="contain"
        style={styles.watermark}
      />
    </SafeAreaView>
  );
}

/** Two-column label / value row used inside the version card. */
function Row({
  label,
  value,
  emphasis = false,
}: {
  label: string;
  value: string;
  emphasis?: boolean;
}) {
  return (
    <View style={styles.row}>
      <Text style={styles.rowLabel}>{label}</Text>
      <Text style={[styles.rowValue, emphasis && styles.rowValueEmphasis]}>{value}</Text>
    </View>
  );
}

/**
 * Fallback store URL when the API didn't supply one. iOS points at the App
 * Store app-page search so any future bundle-id move still lands the user
 * on a DRS-signed page; Android uses the raw package name.
 */
function defaultStoreUrl(): string {
  return Platform.OS === "ios"
    ? "https://apps.apple.com/app/vores-pant/id0000000000"
    : "https://play.google.com/store/apps/details?id=dk.danskretursystem.vorespant";
}

const styles = StyleSheet.create({
  root: {
    flex: 1,
    backgroundColor: Colors.drsGreenDark,
  },
  inner: {
    flex: 1,
    paddingHorizontal: Spacing.lg,
    paddingTop: Spacing.xxl,
    gap: Spacing.md,
    alignItems: "stretch",
  },
  iconBubble: {
    alignSelf: "center",
    width: 88,
    height: 88,
    borderRadius: 44,
    backgroundColor: "rgba(255,255,255,0.18)",
    alignItems: "center",
    justifyContent: "center",
    marginTop: Spacing.lg,
    marginBottom: Spacing.md,
  },
  title: {
    ...Type.display,
    fontSize: 28,
    color: "#fff",
    textAlign: "center",
  },
  body: {
    ...Type.body,
    fontSize: 15,
    color: "rgba(255,255,255,0.85)",
    textAlign: "center",
    marginBottom: Spacing.md,
  },
  versionCard: {
    backgroundColor: "rgba(255,255,255,0.12)",
    borderRadius: Radii.drs,
    padding: Spacing.md,
    gap: Spacing.xs,
  },
  row: {
    flexDirection: "row",
    alignItems: "center",
    justifyContent: "space-between",
  },
  rowLabel: { ...Type.caption, fontSize: 13, color: "rgba(255,255,255,0.75)" },
  rowValue: { ...Type.body, fontSize: 15, color: "#fff" },
  rowValueEmphasis: { fontWeight: "700" },
  divider: {
    height: 1,
    backgroundColor: "rgba(255,255,255,0.18)",
    marginVertical: 4,
  },
  cta: {
    marginTop: Spacing.md,
    flexDirection: "row",
    alignItems: "center",
    justifyContent: "center",
    gap: 8,
    backgroundColor: Colors.drsGreen,
    borderRadius: Radii.drs,
    paddingVertical: 14,
  },
  ctaLabel: { ...Type.bodyBold, color: "#fff", fontSize: 15 },
  hint: {
    ...Type.caption,
    fontSize: 12,
    color: "rgba(255,255,255,0.7)",
    textAlign: "center",
    marginTop: Spacing.sm,
  },
  watermark: {
    position: "absolute",
    bottom: -40,
    right: -40,
    width: 200,
    height: 200,
    opacity: 0.08,
  },
});
