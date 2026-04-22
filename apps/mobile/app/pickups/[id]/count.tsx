/**
 * CS-box counting flow (SCR-021).
 *
 * Presents one box at a time with expected-vs-counted comparison. Users
 * can step the counter by ±1 or ±10, enter a note, and scan the box QR.
 * Navigation moves box-by-box; counts auto-save to the server via
 * `useSaveCounts` so a killed app can resume where it left off.
 *
 * Variance maths (+ auto-approve rule) lives in `counter.ts` — this
 * screen owns only the UI state.
 */

import { useEffect, useMemo, useState } from "react";
import {
  ActivityIndicator,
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
import {
  usePickup,
  usePickupCounts,
  useSaveCounts,
} from "@/lib/features/pickups/usePickups";
import type { BoxCount } from "@/lib/features/pickups/types";
import {
  clampCount,
  computeVariance,
  formatDelta,
  formatInt,
  isWithinAutoApprove,
} from "@/lib/features/pickups/counter";

export default function CountScreen() {
  const { id } = useLocalSearchParams<{ id: string }>();
  const { data: pickup, isPending: pickupPending } = usePickup(id);
  const { data: saved, isPending: savedPending } = usePickupCounts(id);
  const save = useSaveCounts(id ?? "");

  const [idx, setIdx] = useState(0);
  const [counts, setCounts] = useState<Record<string, BoxCount>>({});

  // Hydrate counts from server payload when it arrives.
  useEffect(() => {
    if (!saved) return;
    const next: Record<string, BoxCount> = {};
    for (const c of saved.counts) next[c.boxId] = c;
    setCounts(next);
  }, [saved]);

  const boxes = pickup?.boxes ?? [];
  const box = boxes[idx];
  const current = box ? counts[box.id] : undefined;
  const countedValue = current?.counted ?? box?.expectedUnits ?? 0;

  const variance = useMemo(() => {
    if (!box) return { delta: 0, percent: 0 };
    return computeVariance(countedValue, box.expectedUnits);
  }, [countedValue, box]);

  if (pickupPending || savedPending) {
    return (
      <View style={styles.centered}>
        <ActivityIndicator color={Colors.drsGreenDark} />
      </View>
    );
  }
  if (!pickup || !box) {
    return (
      <View style={styles.centered}>
        <Text style={styles.err}>Kunne ikke indlæse bokse.</Text>
      </View>
    );
  }

  function updateCount(next: number, note?: string) {
    if (!box) return;
    const clamped = clampCount(next);
    const existing = counts[box.id];
    setCounts((prev) => ({
      ...prev,
      [box.id]: {
        boxId: box.id,
        counted: clamped,
        ...(note !== undefined
          ? { note }
          : existing?.note !== undefined
            ? { note: existing.note }
            : {}),
      },
    }));
    // Fire-and-forget auto-save — we don't await so the UI stays snappy.
    // Conflicts are resolved server-side (last-writer-wins per box).
    const newCounts: BoxCount[] = Object.values({
      ...counts,
      [box.id]: {
        boxId: box.id,
        counted: clamped,
        ...(note !== undefined
          ? { note }
          : existing?.note !== undefined
            ? { note: existing.note }
            : {}),
      },
    });
    save.mutate({ pickupId: pickup.id, counts: newCounts });
  }

  const progress = `${idx + 1} / ${boxes.length}`;
  const progressPct = ((idx + 1) / boxes.length) * 100;
  const autoOk = isWithinAutoApprove(variance.percent);

  return (
    <SafeAreaView style={styles.root} edges={["top"]}>
      <View style={styles.header}>
        <Pressable onPress={() => router.back()} hitSlop={12}>
          <MaterialCommunityIcons name="chevron-left" size={22} color={Colors.drsGray} />
        </Pressable>
        <Text style={styles.h1}>Tæl CS-bokse</Text>
        <Text style={styles.progress}>{progress}</Text>
      </View>

      <View style={styles.bar}>
        <View
          style={[
            styles.fill,
            { width: `${progressPct}%` },
          ]}
        />
      </View>

      <View style={styles.boxHeader}>
        <Text style={styles.boxCount}>
          Boks {idx + 1} af {boxes.length}
        </Text>
        <Text style={styles.boxTitle}>{box.id}</Text>
        <Text style={styles.boxSub}>
          {box.rvmId} · {box.fraction}
          {box.lastEmptyAt ? ` · seneste tømning ${formatTime(box.lastEmptyAt)}` : ""}
        </Text>
      </View>

      <ScrollView contentContainerStyle={styles.body}>
        <View style={styles.compare}>
          <Text style={styles.expectedLbl}>Forventet (RVM)</Text>
          <Text style={styles.expectedVal}>{formatInt(box.expectedUnits)}</Text>
          <Text style={styles.vs}>vs</Text>
          <Text style={styles.countedLbl}>Optalt</Text>
          <View style={styles.countedInput}>
            <Pressable
              onPress={() => updateCount(countedValue - 1)}
              style={styles.step}
              accessibilityLabel="Mindre"
            >
              <Text style={styles.stepLabel}>−</Text>
            </Pressable>
            <Text style={styles.countVal}>{formatInt(countedValue)}</Text>
            <Pressable
              onPress={() => updateCount(countedValue + 1)}
              style={styles.step}
              accessibilityLabel="Flere"
            >
              <Text style={styles.stepLabel}>+</Text>
            </Pressable>
          </View>
          <Text
            style={[
              styles.delta,
              autoOk ? styles.deltaOk : styles.deltaWarn,
            ]}
          >
            {formatDelta(variance.delta)} enheder · afvigelse {Math.abs(variance.percent).toFixed(1)}%
            {autoOk ? "" : " · kræver review"}
          </Text>
        </View>

        <View style={styles.quick}>
          {[-10, -1, 1, 10].map((d) => (
            <Pressable
              key={d}
              style={styles.quickBtn}
              onPress={() => updateCount(countedValue + d)}
            >
              <Text style={styles.quickLabel}>
                {d > 0 ? `+${d}` : `${d}`}
              </Text>
            </Pressable>
          ))}
        </View>

        <View style={styles.note}>
          <Text style={styles.fieldLabel}>Noter (valgfri)</Text>
          <TextInput
            style={styles.textarea}
            value={current?.note ?? ""}
            onChangeText={(t) => updateCount(countedValue, t)}
            placeholder="Fx bokslag slidt, fugtskade, afvigelse-kilde"
            placeholderTextColor={Colors.drsGrayLight}
            multiline
            maxLength={280}
          />
        </View>

        <View style={styles.scanHint}>
          <MaterialCommunityIcons
            name="qrcode-scan"
            size={18}
            color={Colors.drsGreenDark}
          />
          <Text style={styles.scanHintLabel}>
            Scan boks-QR eller indtast tal manuelt
          </Text>
        </View>
      </ScrollView>

      <View style={styles.foot}>
        <Pressable
          disabled={idx === 0}
          onPress={() => setIdx((i) => Math.max(0, i - 1))}
          style={({ pressed }) => [
            styles.btn,
            styles.btnSecondary,
            idx === 0 && styles.btnDisabled,
            pressed && { opacity: 0.9 },
          ]}
        >
          <Text style={styles.btnSecondaryLabel}>Tidligere</Text>
        </Pressable>
        <Pressable
          onPress={() => {
            if (idx < boxes.length - 1) {
              setIdx((i) => i + 1);
            } else {
              router.push(`/pickups/${id}/signoff`);
            }
          }}
          style={({ pressed }) => [
            styles.btn,
            styles.btnPrimary,
            pressed && { opacity: 0.9 },
          ]}
        >
          <Text style={styles.btnPrimaryLabel}>
            {idx < boxes.length - 1 ? "Næste boks →" : "Gå til godkendelse"}
          </Text>
        </Pressable>
      </View>
    </SafeAreaView>
  );
}

function formatTime(iso: string): string {
  const d = new Date(iso);
  return d.toLocaleTimeString("da-DK", { hour: "2-digit", minute: "2-digit" });
}

const styles = StyleSheet.create({
  root: { flex: 1, backgroundColor: Colors.surfacePage },
  centered: {
    flex: 1,
    alignItems: "center",
    justifyContent: "center",
    backgroundColor: Colors.surfacePage,
  },
  err: { ...Type.body, color: Colors.error },
  header: {
    flexDirection: "row",
    alignItems: "center",
    gap: Spacing.sm,
    paddingHorizontal: 20,
    paddingVertical: 14,
    backgroundColor: Colors.surfaceBase,
  },
  h1: { ...Type.title, color: Colors.drsGray, flex: 1 },
  progress: { ...Type.body, color: Colors.drsGreenDark, fontWeight: "700" },
  bar: {
    height: 4,
    backgroundColor: "#e4e4e2",
  },
  fill: {
    height: "100%",
    backgroundColor: Colors.drsGreen,
  },
  boxHeader: {
    backgroundColor: Colors.surfaceBase,
    paddingHorizontal: 20,
    paddingVertical: 16,
    borderBottomWidth: 1,
    borderBottomColor: "#e4e4e2",
  },
  boxCount: {
    ...Type.caption,
    color: Colors.drsGrayLight,
    fontWeight: "600",
  },
  boxTitle: {
    ...Type.display,
    fontSize: 24,
    color: Colors.drsGray,
    marginTop: 2,
  },
  boxSub: { ...Type.caption, color: Colors.textSecondary, marginTop: 4 },
  body: {
    padding: 20,
    gap: Spacing.md,
    paddingBottom: 120,
  },
  compare: {
    backgroundColor: Colors.surfaceBase,
    borderRadius: Radii.drs,
    padding: 20,
    alignItems: "center",
    gap: 8,
    ...Shadows.sm,
  },
  expectedLbl: {
    ...Type.caption,
    color: Colors.drsGrayLight,
    textTransform: "uppercase",
    letterSpacing: 0.6,
    fontWeight: "600",
  },
  expectedVal: {
    fontSize: 34,
    fontWeight: "700",
    color: Colors.drsGray,
    lineHeight: 40,
  },
  vs: { ...Type.caption, color: Colors.drsGrayLight, marginVertical: 4 },
  countedLbl: {
    ...Type.caption,
    color: Colors.drsGreenDark,
    textTransform: "uppercase",
    letterSpacing: 0.6,
    fontWeight: "700",
  },
  countedInput: {
    flexDirection: "row",
    alignItems: "center",
    gap: 14,
  },
  step: {
    width: 44,
    height: 44,
    borderRadius: 22,
    borderWidth: 1.5,
    borderColor: Colors.drsGreenDark,
    alignItems: "center",
    justifyContent: "center",
  },
  stepLabel: {
    fontSize: 24,
    fontWeight: "700",
    color: Colors.drsGreenDark,
  },
  countVal: {
    fontSize: 40,
    fontWeight: "700",
    color: Colors.drsGreenDark,
    minWidth: 140,
    textAlign: "center",
  },
  delta: {
    ...Type.caption,
    fontSize: 13,
    fontWeight: "600",
    marginTop: 4,
  },
  deltaOk: { color: Colors.drsGreenDark },
  deltaWarn: { color: Colors.drsOrange },
  quick: {
    flexDirection: "row",
    gap: 8,
  },
  quickBtn: {
    flex: 1,
    paddingVertical: 12,
    borderRadius: Radii.md,
    backgroundColor: Colors.surfaceBase,
    borderWidth: 1,
    borderColor: "#e4e4e2",
    alignItems: "center",
  },
  quickLabel: {
    ...Type.bodyBold,
    color: Colors.drsGray,
  },
  note: { gap: 6 },
  fieldLabel: {
    ...Type.caption,
    fontSize: 12,
    fontWeight: "700",
    color: Colors.drsGrayLight,
    letterSpacing: 0.5,
    textTransform: "uppercase",
  },
  textarea: {
    backgroundColor: Colors.surfaceBase,
    borderRadius: Radii.md,
    borderWidth: 1,
    borderColor: "#e4e4e2",
    padding: 12,
    minHeight: 80,
    textAlignVertical: "top",
    ...Type.body,
    color: Colors.drsGray,
  },
  scanHint: {
    flexDirection: "row",
    alignItems: "center",
    gap: 8,
    backgroundColor: "#f4fae7",
    borderRadius: Radii.md,
    padding: 12,
    borderWidth: 1,
    borderColor: "#d9e8b8",
  },
  scanHintLabel: { ...Type.caption, color: Colors.drsGreenDark, fontWeight: "500" },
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
  btnPrimaryLabel: { ...Type.bodyBold, color: "#fff" },
  btnSecondary: {
    backgroundColor: Colors.surfacePage,
    borderWidth: 1.5,
    borderColor: "#e4e4e2",
  },
  btnSecondaryLabel: { ...Type.bodyBold, color: Colors.drsGray },
  btnDisabled: { opacity: 0.5 },
});
