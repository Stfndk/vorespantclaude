/**
 * Pickup detail — SCR-020.
 *
 * Shown when the user taps a pickup row. Green hero gradient with the
 * slot time, status chip, and driver card; below: a CS-box list and a
 * booking/KV card with pre-payment + routing info.
 *
 * The two CTAs route to:
 *   - "Flyt afhentning" → `/pickups/[id]/reschedule` (placeholder —
 *     the reschedule flow is out of scope for this task)
 *   - "Tæl CS-bokse"    → `/pickups/[id]/count` (SCR-021)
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
import { LinearGradient } from "expo-linear-gradient";
import { router, useLocalSearchParams } from "expo-router";
import { MaterialCommunityIcons } from "@expo/vector-icons";
import { Colors, Radii, Shadows, Spacing, Type } from "@/constants/theme";
import { usePickup } from "@/lib/features/pickups/usePickups";
import type { PickupStatus, CsBox } from "@/lib/features/pickups/types";
import { formatInt } from "@/lib/features/pickups/counter";

const STATUS_LABEL: Record<PickupStatus, string> = {
  scheduled: "PLANLAGT",
  "en-route": "PÅ VEJ",
  arrived: "ANKOMMET",
  counting: "OPTÆLLING",
  "signed-off": "GODKENDT",
  disputed: "BESTRIDT",
};

export default function PickupDetailScreen() {
  const { id } = useLocalSearchParams<{ id: string }>();
  const { data, isPending, isError } = usePickup(id);

  const total = useMemo(() => {
    if (!data) return 0;
    return data.boxes.reduce((sum, b) => sum + b.expectedUnits, 0);
  }, [data]);

  if (isPending) {
    return (
      <View style={styles.centered}>
        <ActivityIndicator color={Colors.drsGreenDark} />
      </View>
    );
  }
  if (isError || !data) {
    return (
      <View style={styles.centered}>
        <Text style={styles.err}>Kunne ikke hente afhentning.</Text>
      </View>
    );
  }

  return (
    <View style={{ flex: 1, backgroundColor: Colors.surfacePage }}>
      <LinearGradient
        colors={[Colors.drsGreen, Colors.drsGreenDark]}
        style={styles.hero}
      >
        <SafeAreaView edges={["top"]}>
          <View style={styles.heroNav}>
            <Pressable
              onPress={() => router.back()}
              style={styles.navBtn}
              accessibilityLabel="Tilbage"
            >
              <MaterialCommunityIcons name="chevron-left" size={22} color="#fff" />
            </Pressable>
            <View style={styles.statusChip}>
              <Text style={styles.statusChipLabel}>
                {STATUS_LABEL[data.status]}
              </Text>
            </View>
            <Pressable style={styles.navBtn} accessibilityLabel="Menu">
              <MaterialCommunityIcons name="dots-vertical" size={20} color="#fff" />
            </Pressable>
          </View>

          <View style={styles.titleBlock}>
            <Text style={styles.lbl}>
              Afhentning · {data.slot.weekday}
            </Text>
            <Text style={styles.h1}>
              {formatSlotTime(data.slot.startsAt)} – {formatSlotTime(data.slot.endsAt)}
            </Text>
            <Text style={styles.sub}>
              {data.boxes.length} CS-bokse · Rute {data.route}
            </Text>
          </View>

          <View style={styles.driverCard}>
            <View style={styles.avatar}>
              <Text style={styles.avatarLabel}>{data.driver.initials}</Text>
            </View>
            <View style={{ flex: 1 }}>
              <Text style={styles.driverName}>{data.driver.name}</Text>
              <Text style={styles.driverSub}>
                {data.driver.vehicle} · tlf. {data.driver.phone}
              </Text>
            </View>
            {data.driver.etaLabel ? (
              <View style={styles.etaPill}>
                <Text style={styles.etaPillLabel}>{data.driver.etaLabel}</Text>
              </View>
            ) : null}
          </View>
        </SafeAreaView>
      </LinearGradient>

      <ScrollView contentContainerStyle={styles.body}>
        <Text style={styles.sectionH}>CS-bokse i denne afhentning</Text>
        <View style={styles.card}>
          {data.boxes.slice(0, 4).map((b, idx) => (
            <BoxRow
              key={b.id}
              box={b}
              showDivider={idx < Math.min(data.boxes.length, 4) - 1}
            />
          ))}
          {data.boxes.length > 4 ? (
            <View style={[styles.boxRow, { borderTopWidth: 1, borderTopColor: "#f0f0ee" }]}>
              <View style={styles.boxIcon}>
                <MaterialCommunityIcons
                  name="dots-horizontal"
                  size={18}
                  color={Colors.drsGray}
                />
              </View>
              <View style={{ flex: 1 }}>
                <Text style={styles.boxId}>
                  + {data.boxes.length - 4} bokse mere
                </Text>
                <Text style={styles.boxSub}>Vis alle</Text>
              </View>
              <Text style={styles.boxCount}>
                {formatInt(total)}
                <Text style={styles.boxUnit}> enheder</Text>
              </Text>
            </View>
          ) : null}
        </View>

        <Text style={styles.sectionH}>Detaljer</Text>
        <View style={styles.card}>
          <KV label="Forudbetaling" value={data.booking.prePayment} />
          <KV label="Kørsel" value={`Rute ${data.route} · ${data.booking.routeProgress}`} />
          <KV label="Kontakt" value={data.booking.contact} />
          <KV label="Booking" value={data.booking.mode} />
        </View>
      </ScrollView>

      <View style={styles.foot}>
        <Pressable
          onPress={() => router.push(`/pickups/${id}/reschedule`)}
          style={({ pressed }) => [
            styles.btn,
            styles.btnSecondary,
            pressed && { opacity: 0.9 },
          ]}
        >
          <Text style={styles.btnSecondaryLabel}>Flyt afhentning</Text>
        </Pressable>
        <Pressable
          onPress={() => router.push(`/pickups/${id}/count`)}
          style={({ pressed }) => [
            styles.btn,
            styles.btnPrimary,
            pressed && { opacity: 0.9 },
          ]}
        >
          <Text style={styles.btnPrimaryLabel}>Tæl CS-bokse</Text>
        </Pressable>
      </View>
    </View>
  );
}

function BoxRow({ box, showDivider }: { box: CsBox; showDivider: boolean }) {
  return (
    <View
      style={[
        styles.boxRow,
        showDivider && { borderBottomWidth: 1, borderBottomColor: "#f0f0ee" },
      ]}
    >
      <View style={styles.boxIcon}>
        <MaterialCommunityIcons name="package-variant-closed" size={18} color={Colors.drsGray} />
      </View>
      <View style={{ flex: 1 }}>
        <Text style={styles.boxId}>{box.id}</Text>
        <Text style={styles.boxSub}>
          {box.rvmId} · {box.fraction}
        </Text>
      </View>
      <Text style={styles.boxCount}>
        {formatInt(box.expectedUnits)}
        <Text style={styles.boxUnit}> enheder</Text>
      </Text>
    </View>
  );
}

function KV({ label, value }: { label: string; value: string }) {
  return (
    <View style={styles.kvRow}>
      <Text style={styles.kvLabel}>{label}</Text>
      <Text style={styles.kvValue}>{value}</Text>
    </View>
  );
}

function formatSlotTime(iso: string): string {
  const d = new Date(iso);
  return d.toLocaleTimeString("da-DK", {
    hour: "2-digit",
    minute: "2-digit",
  });
}

const styles = StyleSheet.create({
  centered: {
    flex: 1,
    alignItems: "center",
    justifyContent: "center",
    backgroundColor: Colors.surfacePage,
  },
  err: { ...Type.body, color: Colors.error },
  hero: {
    paddingHorizontal: 20,
    paddingBottom: 24,
  },
  heroNav: {
    flexDirection: "row",
    alignItems: "center",
    justifyContent: "space-between",
    marginTop: Spacing.sm,
    marginBottom: 22,
  },
  navBtn: {
    width: 36,
    height: 36,
    borderRadius: 18,
    backgroundColor: "rgba(255,255,255,0.22)",
    alignItems: "center",
    justifyContent: "center",
  },
  statusChip: {
    paddingHorizontal: 10,
    paddingVertical: 4,
    borderRadius: 6,
    backgroundColor: "rgba(255,255,255,0.22)",
  },
  statusChipLabel: {
    ...Type.caption,
    fontSize: 11,
    letterSpacing: 0.5,
    fontWeight: "700",
    color: "#fff",
  },
  titleBlock: { paddingHorizontal: 4, marginBottom: 16 },
  lbl: { ...Type.caption, color: "rgba(255,255,255,0.9)" },
  h1: {
    fontSize: 28,
    fontWeight: "700",
    color: "#fff",
    marginTop: 4,
    letterSpacing: -0.3,
  },
  sub: { ...Type.body, color: "rgba(255,255,255,0.9)", marginTop: 4 },
  driverCard: {
    flexDirection: "row",
    alignItems: "center",
    gap: 12,
    backgroundColor: "rgba(255,255,255,0.95)",
    borderRadius: Radii.drs,
    padding: 12,
  },
  avatar: {
    width: 44,
    height: 44,
    borderRadius: 22,
    backgroundColor: Colors.drsGreenDark,
    alignItems: "center",
    justifyContent: "center",
  },
  avatarLabel: { ...Type.bodyBold, color: "#fff" },
  driverName: { ...Type.bodyBold, color: Colors.drsGray },
  driverSub: { ...Type.caption, color: Colors.textSecondary, marginTop: 2 },
  etaPill: {
    paddingHorizontal: 10,
    paddingVertical: 6,
    backgroundColor: Colors.drsGreen,
    borderRadius: Radii.full,
  },
  etaPillLabel: { ...Type.caption, fontWeight: "700", color: "#fff" },
  body: { padding: 16, paddingBottom: 120, gap: Spacing.sm },
  sectionH: {
    ...Type.caption,
    fontSize: 12,
    fontWeight: "700",
    color: Colors.drsGrayLight,
    letterSpacing: 0.6,
    marginTop: 4,
    marginLeft: 4,
    textTransform: "uppercase",
  },
  card: {
    backgroundColor: Colors.surfaceBase,
    borderRadius: Radii.drs,
    ...Shadows.sm,
  },
  boxRow: {
    flexDirection: "row",
    alignItems: "center",
    gap: 12,
    padding: 14,
  },
  boxIcon: {
    width: 34,
    height: 34,
    borderRadius: 8,
    backgroundColor: Colors.surfacePage,
    alignItems: "center",
    justifyContent: "center",
  },
  boxId: { ...Type.bodyBold, fontSize: 15, color: Colors.drsGray },
  boxSub: { ...Type.caption, color: Colors.textSecondary, marginTop: 2 },
  boxCount: { ...Type.bodyBold, color: Colors.drsGreenDark },
  boxUnit: { ...Type.caption, color: Colors.drsGrayLight, fontWeight: "500" },
  kvRow: {
    flexDirection: "row",
    paddingHorizontal: 14,
    paddingVertical: 8,
  },
  kvLabel: { ...Type.body, fontSize: 14, color: Colors.textSecondary, width: 120 },
  kvValue: { ...Type.body, fontSize: 14, color: Colors.drsGray, flex: 1, fontWeight: "500" },
  foot: {
    position: "absolute",
    left: 0,
    right: 0,
    bottom: 0,
    flexDirection: "row",
    gap: 10,
    backgroundColor: Colors.surfaceBase,
    borderTopWidth: 1,
    borderTopColor: "#e4e4e2",
    paddingHorizontal: 16,
    paddingTop: 12,
    paddingBottom: 28,
  },
  btn: {
    flex: 1,
    borderRadius: Radii.drs,
    paddingVertical: 14,
    alignItems: "center",
  },
  btnPrimary: { backgroundColor: Colors.drsGreen },
  btnPrimaryLabel: { ...Type.bodyBold, color: "#fff", fontSize: 14 },
  btnSecondary: {
    backgroundColor: Colors.surfacePage,
    borderWidth: 1.5,
    borderColor: "#e4e4e2",
  },
  btnSecondaryLabel: { ...Type.bodyBold, color: Colors.drsGray, fontSize: 14 },
});
