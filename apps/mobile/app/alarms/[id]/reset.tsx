/**
 * Confirm remote-reset sheet (SCR-013).
 *
 * Presented as a modal-like bottom sheet after the user taps "Nulstil
 * RVM" on SCR-012. The destructive action requires explicit confirmation
 * and a reason code for audit logs.
 *
 * GAP-003 daily-reset quota is surfaced in an orange banner using
 * `resetQuota.used / max`. The server is the ultimate gate — a 429 is
 * still handled here via a visible error alert — but we try never to
 * let a user into this sheet when `canRemoteReset === false`.
 */

import { useMemo, useState } from "react";
import {
  Alert,
  Pressable,
  ScrollView,
  StyleSheet,
  Text,
  TextInput,
  View,
} from "react-native";
import { SafeAreaView } from "react-native-safe-area-context";
import { router, useLocalSearchParams } from "expo-router";
import { MaterialCommunityIcons } from "@expo/vector-icons";
import { Colors, Radii, Shadows, Spacing, Type } from "@/constants/theme";
import { useAlarm, useRemoteReset } from "@/lib/features/alarms/useAlarms";
import type { ResetReason } from "@/lib/features/alarms/types";

interface ReasonOption {
  readonly id: ResetReason;
  readonly label: string;
}

const REASONS: readonly ReasonOption[] = [
  { id: "paper-jam", label: "Papir-problem efter blokering" },
  { id: "panel-unresponsive", label: "Ingen respons fra panel" },
  { id: "compressor-retry", label: "Kompressor-genstart" },
  { id: "other", label: "Andet" },
];

export default function ConfirmResetScreen() {
  const { id } = useLocalSearchParams<{ id: string }>();
  const { data } = useAlarm(id);
  const reset = useRemoteReset(id ?? "");

  const [reason, setReason] = useState<ResetReason>("paper-jam");
  const [note, setNote] = useState("");

  const quotaText = useMemo(() => {
    if (!data) return "";
    return `${data.resetQuota.used} af ${data.resetQuota.max} nulstillinger brugt i dag på ${data.rvmId}. Efter ${data.resetQuota.max} kræves servicesag.`;
  }, [data]);

  async function onConfirm() {
    if (!id) return;
    try {
      await reset.mutateAsync({ reason, note: note.trim() || undefined });
      Alert.alert(
        "Nulstilling sendt",
        "RVM'en genstarter nu. Du får besked når den er online igen.",
        [{ text: "OK", onPress: () => router.back() }],
      );
    } catch (err) {
      const msg =
        err instanceof Error ? err.message : "Ukendt fejl — prøv igen.";
      Alert.alert("Kunne ikke nulstille", msg);
    }
  }

  return (
    <SafeAreaView style={styles.root} edges={["bottom"]}>
      <View style={styles.sheet}>
        <View style={styles.grabber} />
        <View style={styles.header}>
          <MaterialCommunityIcons
            name="restart-alert"
            size={24}
            color={Colors.drsOrange}
          />
          <Text style={styles.h1}>Nulstil RVM</Text>
          <Pressable
            onPress={() => router.back()}
            accessibilityLabel="Luk"
            hitSlop={12}
          >
            <MaterialCommunityIcons name="close" size={20} color={Colors.drsGray} />
          </Pressable>
        </View>

        <ScrollView contentContainerStyle={styles.body}>
          <Text style={styles.lead}>
            Dette sender en genstart til {data?.rvmId ?? "RVM'en"}. Handlingen
            logges med dit brugernavn og kan ikke fortrydes.
          </Text>

          <View style={styles.kvCard}>
            <KV label="RVM" value={data?.rvmId ?? "—"} />
            <KV label="Alarm" value={data ? `${data.code} · ${data.title}` : "—"} />
            <KV label="Varighed" value="~45 sek." />
          </View>

          {data ? (
            <View
              style={[
                styles.quota,
                data.canRemoteReset ? null : styles.quotaBlocked,
              ]}
            >
              <MaterialCommunityIcons
                name="alert-circle-outline"
                size={18}
                color={data.canRemoteReset ? Colors.drsOrange : Colors.error}
              />
              <Text style={styles.quotaLabel}>{quotaText}</Text>
            </View>
          ) : null}

          <Text style={styles.sectionTitle}>Årsag (til audit)</Text>
          <View style={styles.reasons}>
            {REASONS.map((r) => (
              <Pressable
                key={r.id}
                onPress={() => setReason(r.id)}
                style={[
                  styles.reason,
                  reason === r.id && styles.reasonActive,
                ]}
              >
                <MaterialCommunityIcons
                  name={
                    reason === r.id ? "radiobox-marked" : "radiobox-blank"
                  }
                  size={20}
                  color={
                    reason === r.id ? Colors.drsGreenDark : Colors.drsGrayLight
                  }
                />
                <Text
                  style={[
                    styles.reasonLabel,
                    reason === r.id && { color: Colors.drsGray, fontWeight: "600" },
                  ]}
                >
                  {r.label}
                </Text>
              </Pressable>
            ))}
          </View>

          <Text style={styles.sectionTitle}>Note (valgfrit)</Text>
          <TextInput
            style={styles.input}
            value={note}
            onChangeText={setNote}
            placeholder="Kort beskrivelse (maks. 140 tegn)"
            placeholderTextColor={Colors.drsGrayLight}
            multiline
            maxLength={140}
          />
        </ScrollView>

        <View style={styles.actions}>
          <Pressable
            onPress={() => router.back()}
            style={({ pressed }) => [
              styles.btn,
              styles.btnSecondary,
              pressed && { opacity: 0.9 },
            ]}
          >
            <Text style={styles.btnSecondaryLabel}>Annullér</Text>
          </Pressable>
          <Pressable
            disabled={reset.isPending || data?.canRemoteReset === false}
            onPress={onConfirm}
            style={({ pressed }) => [
              styles.btn,
              styles.btnDanger,
              (reset.isPending || data?.canRemoteReset === false) &&
                styles.btnDisabled,
              pressed && { opacity: 0.9 },
            ]}
          >
            <Text style={styles.btnDangerLabel}>
              {reset.isPending ? "Nulstiller …" : "Nulstil nu"}
            </Text>
          </Pressable>
        </View>
      </View>
    </SafeAreaView>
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

const styles = StyleSheet.create({
  root: {
    flex: 1,
    backgroundColor: "rgba(0,0,0,0.5)",
    justifyContent: "flex-end",
  },
  sheet: {
    backgroundColor: Colors.surfaceBase,
    borderTopLeftRadius: 22,
    borderTopRightRadius: 22,
    ...Shadows.lg,
    maxHeight: "92%",
  },
  grabber: {
    width: 44,
    height: 4,
    borderRadius: 2,
    backgroundColor: "#d8d8d6",
    alignSelf: "center",
    marginTop: 8,
    marginBottom: 4,
  },
  header: {
    flexDirection: "row",
    alignItems: "center",
    gap: Spacing.sm,
    paddingHorizontal: 20,
    paddingVertical: 12,
    borderBottomWidth: 1,
    borderBottomColor: "#f0f0ee",
  },
  h1: { ...Type.title, color: Colors.drsGray, flex: 1 },
  body: {
    padding: 20,
    gap: Spacing.md,
  },
  lead: { ...Type.body, color: Colors.drsGray, lineHeight: 22 },
  kvCard: {
    backgroundColor: Colors.surfacePage,
    borderRadius: Radii.drs,
    padding: 14,
    gap: 8,
  },
  kvRow: { flexDirection: "row" },
  kvLabel: { ...Type.body, fontSize: 14, color: Colors.textSecondary, width: 90 },
  kvValue: { ...Type.body, fontSize: 14, color: Colors.drsGray, flex: 1, fontWeight: "500" },
  quota: {
    flexDirection: "row",
    gap: Spacing.sm,
    backgroundColor: "#fff2e0",
    borderWidth: 1,
    borderColor: "#f7d9b5",
    borderRadius: Radii.drs,
    padding: 12,
    alignItems: "flex-start",
  },
  quotaBlocked: {
    backgroundColor: "#fde6e4",
    borderColor: "#f0b5b0",
  },
  quotaLabel: { ...Type.caption, fontSize: 13, color: Colors.drsGray, flex: 1, lineHeight: 18 },
  sectionTitle: {
    ...Type.caption,
    fontSize: 12,
    fontWeight: "700",
    color: Colors.drsGrayLight,
    letterSpacing: 0.6,
    marginTop: Spacing.sm,
  },
  reasons: {
    gap: 6,
  },
  reason: {
    flexDirection: "row",
    alignItems: "center",
    gap: Spacing.sm,
    paddingHorizontal: 12,
    paddingVertical: 12,
    borderRadius: Radii.md,
    borderWidth: 1,
    borderColor: "#e4e4e2",
  },
  reasonActive: {
    borderColor: Colors.drsGreenDark,
    backgroundColor: "#f4fae7",
  },
  reasonLabel: { ...Type.body, fontSize: 14, color: Colors.drsGray },
  input: {
    backgroundColor: Colors.surfacePage,
    borderRadius: Radii.md,
    padding: 12,
    minHeight: 72,
    textAlignVertical: "top",
    ...Type.body,
    color: Colors.drsGray,
  },
  actions: {
    flexDirection: "row",
    gap: 10,
    padding: 16,
    borderTopWidth: 1,
    borderTopColor: "#f0f0ee",
  },
  btn: {
    flex: 1,
    borderRadius: Radii.drs,
    paddingVertical: 14,
    alignItems: "center",
  },
  btnSecondary: {
    backgroundColor: Colors.surfacePage,
    borderWidth: 1.5,
    borderColor: "#e4e4e2",
  },
  btnSecondaryLabel: { ...Type.bodyBold, color: Colors.drsGray },
  btnDanger: {
    backgroundColor: Colors.error,
  },
  btnDangerLabel: { ...Type.bodyBold, color: "#fff" },
  btnDisabled: {
    backgroundColor: "#d5d5d3",
  },
});
