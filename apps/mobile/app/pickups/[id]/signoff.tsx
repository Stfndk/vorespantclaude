/**
 * Pickup sign-off screen (SCR-022).
 *
 * The final step of the pickup flow: shows a per-RVM summary of counted
 * units, asks the user to sign (finger-draw on a PanResponder-backed SVG
 * canvas), accept DRS' terms, and submits via `useSignOff`. On success we
 * route back to the pickups tab and flash a toast with the returned
 * receipt id + total units so the store user has something to point at
 * later.
 *
 * The signature surface is built on raw SVG paths rather than Skia to
 * avoid pulling a native module into the RN bundle — see
 * `docs/flows-store.md` for the trade-off note.
 *
 * Variance maths comes from `counter.ts` so the "auto-approved" chip and
 * the bottom banner colour stay consistent with SCR-021.
 */

import { useMemo, useRef, useState } from "react";
import {
  Alert,
  Pressable,
  ScrollView,
  StyleSheet,
  Text,
  TextInput,
  View,
  PanResponder,
  type GestureResponderEvent,
  type PanResponderGestureState,
} from "react-native";
import { SafeAreaView } from "react-native-safe-area-context";
import { router, useLocalSearchParams } from "expo-router";
import Svg, { Path } from "react-native-svg";
import { MaterialCommunityIcons } from "@expo/vector-icons";
import { Colors, Radii, Shadows, Spacing, Type } from "@/constants/theme";
import {
  usePickup,
  usePickupCounts,
  useSignOff,
} from "@/lib/features/pickups/usePickups";
import type { CsBox } from "@/lib/features/pickups/types";
import { useToday } from "@/lib/features/today/useToday";
import {
  computeVariance,
  formatDelta,
  formatInt,
  isWithinAutoApprove,
} from "@/lib/features/pickups/counter";

/** Width of the signature SVG canvas. Matches the parent card width. */
const SIGN_WIDTH = 320;
const SIGN_HEIGHT = 140;

interface RvmGroup {
  readonly rvmId: string;
  readonly expected: number;
  readonly counted: number;
  readonly boxes: readonly { readonly box: CsBox; readonly counted: number }[];
}

export default function SignOffScreen() {
  const { id } = useLocalSearchParams<{ id: string }>();
  const { data: pickup } = usePickup(id);
  const { data: saved } = usePickupCounts(id);
  const { data: today } = useToday();
  const signOff = useSignOff();

  const defaultSigner = useMemo(() => {
    if (!today) return "";
    return `${today.greeting.firstName} · ${today.greeting.storeName}`;
  }, [today]);
  const [signer, setSigner] = useState(defaultSigner);
  const [accepted, setAccepted] = useState(false);

  // ---------------------------------------------------------------------------
  // Signature pad — we keep each stroke as an SVG path string. `paths` is the
  // committed history, `current` is the stroke currently under the finger.
  // ---------------------------------------------------------------------------
  const [paths, setPaths] = useState<string[]>([]);
  const current = useRef<string>("");
  const [currentTick, setCurrentTick] = useState(0);

  const panResponder = useRef(
    PanResponder.create({
      onStartShouldSetPanResponder: () => true,
      onMoveShouldSetPanResponder: () => true,
      onPanResponderGrant: (evt: GestureResponderEvent) => {
        const { locationX, locationY } = evt.nativeEvent;
        current.current = `M ${locationX.toFixed(1)} ${locationY.toFixed(1)}`;
        setCurrentTick((t) => t + 1);
      },
      onPanResponderMove: (
        evt: GestureResponderEvent,
        _gs: PanResponderGestureState,
      ) => {
        const { locationX, locationY } = evt.nativeEvent;
        current.current += ` L ${locationX.toFixed(1)} ${locationY.toFixed(1)}`;
        setCurrentTick((t) => t + 1);
      },
      onPanResponderRelease: () => {
        if (current.current) {
          const commit = current.current;
          setPaths((prev) => [...prev, commit]);
          current.current = "";
          setCurrentTick((t) => t + 1);
        }
      },
    }),
  ).current;

  function clearSignature() {
    setPaths([]);
    current.current = "";
    setCurrentTick((t) => t + 1);
  }

  const hasSignature = paths.length > 0 || current.current.length > 0;

  // ---------------------------------------------------------------------------
  // Summary maths
  // ---------------------------------------------------------------------------
  const groups: readonly RvmGroup[] = useMemo(() => {
    if (!pickup) return [];
    const countedMap = new Map<string, number>();
    for (const c of saved?.counts ?? []) {
      countedMap.set(c.boxId, c.counted);
    }
    const byRvm = new Map<string, RvmGroup>();
    for (const box of pickup.boxes) {
      const counted = countedMap.get(box.id) ?? 0;
      const existing = byRvm.get(box.rvmId);
      const nextBoxes = existing
        ? [...existing.boxes, { box, counted }]
        : [{ box, counted }];
      byRvm.set(box.rvmId, {
        rvmId: box.rvmId,
        expected: (existing?.expected ?? 0) + box.expectedUnits,
        counted: (existing?.counted ?? 0) + counted,
        boxes: nextBoxes,
      });
    }
    return [...byRvm.values()].sort((a, b) => a.rvmId.localeCompare(b.rvmId));
  }, [pickup, saved]);

  const totals = useMemo(() => {
    const expected = groups.reduce((sum, g) => sum + g.expected, 0);
    const counted = groups.reduce((sum, g) => sum + g.counted, 0);
    const variance = computeVariance(counted, expected);
    return { expected, counted, variance };
  }, [groups]);

  const autoApproved = isWithinAutoApprove(totals.variance.percent);
  const allBoxesCounted = useMemo(() => {
    if (!pickup) return false;
    const countedIds = new Set((saved?.counts ?? []).map((c) => c.boxId));
    return pickup.boxes.every((b) => countedIds.has(b.id));
  }, [pickup, saved]);

  const canSubmit =
    Boolean(id) &&
    signer.trim().length >= 2 &&
    accepted &&
    hasSignature &&
    allBoxesCounted &&
    !signOff.isPending;

  async function onConfirm() {
    if (!id || !canSubmit) return;
    // Build a minimal PNG-looking payload — server accepts any base64 string and
    // re-renders the SVG paths for the receipt. A real PNG encode would require
    // Skia; we defer that to a future task and pass the SVG source here.
    const svg = paths.join(" ") + (current.current ? " " + current.current : "");
    const base64 = toBase64(svg);
    const acceptanceRef = `tos-${new Date().toISOString()}`;
    try {
      const res = await signOff.mutateAsync({
        pickupId: id,
        signerName: signer.trim(),
        signaturePngBase64: base64,
        acceptanceRef,
      });
      Alert.alert(
        "Afhentning godkendt",
        `Kvittering ${res.receiptId} · ${formatInt(res.totalUnits)} enheder`,
        [
          {
            text: "OK",
            onPress: () => router.replace("/(tabs)/pickups"),
          },
        ],
      );
    } catch (err) {
      const msg =
        err instanceof Error ? err.message : "Ukendt fejl — prøv igen.";
      Alert.alert("Kunne ikke gemme", msg);
    }
  }

  if (!pickup) {
    return (
      <SafeAreaView style={styles.loading} edges={["top"]}>
        <Text style={styles.loadingLabel}>Indlæser afhentning …</Text>
      </SafeAreaView>
    );
  }

  return (
    <SafeAreaView style={styles.root} edges={["top"]}>
      <View style={styles.header}>
        <Pressable
          onPress={() => router.back()}
          accessibilityLabel="Tilbage"
          hitSlop={12}
        >
          <MaterialCommunityIcons
            name="chevron-left"
            size={28}
            color={Colors.drsGray}
          />
        </Pressable>
        <Text style={styles.h1}>Godkendelse</Text>
        <View style={{ width: 28 }} />
      </View>

      <ScrollView
        contentContainerStyle={styles.body}
        keyboardShouldPersistTaps="handled"
      >
        <Text style={styles.lead}>
          Gennemgå tællingen, skriv under og godkend. Kvitteringen sendes til
          chaufføren og til din butiksmail.
        </Text>

        {/* === Totals card === */}
        <View style={styles.totalsCard}>
          <View style={styles.totalsRow}>
            <Text style={styles.totalsLabel}>I alt talt</Text>
            <Text style={styles.totalsValue}>
              {formatInt(totals.counted)}
            </Text>
          </View>
          <View style={styles.totalsRow}>
            <Text style={styles.totalsLabel}>Forventet</Text>
            <Text style={styles.totalsValueMuted}>
              {formatInt(totals.expected)}
            </Text>
          </View>
          <View style={styles.totalsDivider} />
          <View style={styles.totalsRow}>
            <Text style={styles.totalsLabel}>Afvigelse</Text>
            <View
              style={[
                styles.variancePill,
                autoApproved ? styles.variancePillOk : styles.variancePillWarn,
              ]}
            >
              <Text
                style={[
                  styles.variancePillLabel,
                  autoApproved
                    ? styles.variancePillLabelOk
                    : styles.variancePillLabelWarn,
                ]}
              >
                {formatDelta(totals.variance.delta)} ·{" "}
                {totals.variance.percent.toFixed(1)} %
              </Text>
            </View>
          </View>
          <Text style={styles.autoApprove}>
            {autoApproved
              ? "Inden for ±10 % — auto-godkendes af DRS."
              : "Uden for ±10 % — afventer manuel gennemgang hos DRS."}
          </Text>
        </View>

        {/* === Per-RVM breakdown === */}
        <Text style={styles.sectionTitle}>Pr. RVM</Text>
        <View style={styles.groupsCard}>
          {groups.map((g, i) => {
            const v = computeVariance(g.counted, g.expected);
            const ok = isWithinAutoApprove(v.percent);
            return (
              <View
                key={g.rvmId}
                style={[
                  styles.groupRow,
                  i < groups.length - 1 && styles.groupRowDivider,
                ]}
              >
                <View style={styles.groupMain}>
                  <Text style={styles.groupId}>{g.rvmId}</Text>
                  <Text style={styles.groupSub}>
                    {g.boxes.length} bokse · {formatInt(g.counted)} talt /
                    {" "}
                    {formatInt(g.expected)} forventet
                  </Text>
                </View>
                <View
                  style={[
                    styles.groupPill,
                    ok ? styles.variancePillOk : styles.variancePillWarn,
                  ]}
                >
                  <Text
                    style={[
                      styles.groupPillLabel,
                      ok
                        ? styles.variancePillLabelOk
                        : styles.variancePillLabelWarn,
                    ]}
                  >
                    {formatDelta(v.delta)}
                  </Text>
                </View>
              </View>
            );
          })}
        </View>

        {/* === Driver card === */}
        <Text style={styles.sectionTitle}>Chauffør</Text>
        <View style={styles.driverCard}>
          <View style={styles.driverAvatar}>
            <Text style={styles.driverInitials}>
              {pickup.driver.initials}
            </Text>
          </View>
          <View style={styles.driverMain}>
            <Text style={styles.driverName}>{pickup.driver.name}</Text>
            <Text style={styles.driverSub}>
              {pickup.driver.vehicle} · {pickup.route}
            </Text>
          </View>
        </View>

        {!allBoxesCounted ? (
          <View style={styles.warn}>
            <MaterialCommunityIcons
              name="alert-outline"
              size={18}
              color={Colors.drsOrange}
            />
            <Text style={styles.warnLabel}>
              Der mangler stadig tælling på mindst én boks — vend tilbage og
              udfyld før godkendelse.
            </Text>
          </View>
        ) : null}

        {/* === Signer name === */}
        <Text style={styles.sectionTitle}>Underskriver</Text>
        <TextInput
          style={styles.input}
          value={signer}
          onChangeText={setSigner}
          placeholder="Navn · butik"
          placeholderTextColor={Colors.drsGrayLight}
          autoCorrect={false}
          autoCapitalize="words"
          maxLength={80}
        />

        {/* === Signature pad === */}
        <Text style={styles.sectionTitle}>Underskrift</Text>
        <View
          style={styles.signPad}
          {...panResponder.panHandlers}
          accessibilityLabel="Tegn din underskrift"
        >
          <Svg width={SIGN_WIDTH} height={SIGN_HEIGHT}>
            {paths.map((d, i) => (
              <Path
                key={`p-${i}`}
                d={d}
                stroke={Colors.drsGray}
                strokeWidth={2.5}
                fill="none"
                strokeLinecap="round"
                strokeLinejoin="round"
              />
            ))}
            {current.current ? (
              <Path
                // currentTick forces a re-render on every move event.
                key={`cur-${currentTick}`}
                d={current.current}
                stroke={Colors.drsGray}
                strokeWidth={2.5}
                fill="none"
                strokeLinecap="round"
                strokeLinejoin="round"
              />
            ) : null}
          </Svg>
          {!hasSignature ? (
            <Text style={styles.signHint}>Skriv under her</Text>
          ) : null}
        </View>
        <View style={styles.signActions}>
          <Pressable
            onPress={clearSignature}
            style={({ pressed }) => [
              styles.signClear,
              pressed && { opacity: 0.9 },
            ]}
          >
            <MaterialCommunityIcons
              name="eraser"
              size={16}
              color={Colors.drsGray}
            />
            <Text style={styles.signClearLabel}>Ryd</Text>
          </Pressable>
          <Text style={styles.signNote}>
            Tegn med fingeren — din underskrift gemmes med kvitteringen.
          </Text>
        </View>

        {/* === Terms === */}
        <Pressable
          onPress={() => setAccepted((v) => !v)}
          style={styles.terms}
          accessibilityRole="checkbox"
          accessibilityState={{ checked: accepted }}
        >
          <MaterialCommunityIcons
            name={accepted ? "checkbox-marked" : "checkbox-blank-outline"}
            size={22}
            color={accepted ? Colors.drsGreenDark : Colors.drsGrayLight}
          />
          <Text style={styles.termsLabel}>
            Jeg bekræfter, at tællingen er korrekt og accepterer DRS'
            afhentningsvilkår.
          </Text>
        </Pressable>
      </ScrollView>

      {/* === Footer === */}
      <View style={styles.footer}>
        <Pressable
          onPress={() => router.back()}
          style={({ pressed }) => [
            styles.btn,
            styles.btnSecondary,
            pressed && { opacity: 0.9 },
          ]}
        >
          <Text style={styles.btnSecondaryLabel}>Tilbage</Text>
        </Pressable>
        <Pressable
          disabled={!canSubmit}
          onPress={onConfirm}
          style={({ pressed }) => [
            styles.btn,
            styles.btnPrimary,
            !canSubmit && styles.btnDisabled,
            pressed && { opacity: 0.9 },
          ]}
        >
          <Text style={styles.btnPrimaryLabel}>
            {signOff.isPending ? "Sender …" : "Godkend afhentning"}
          </Text>
        </Pressable>
      </View>
    </SafeAreaView>
  );
}

/**
 * Minimal UTF-8 → base64 for the signature payload. React Native on Android
 * ships `btoa`/`atob` via Hermes; we use a tiny polyfill fallback that
 * encodes the SVG string safely so API contract stays happy even when the
 * runtime doesn't expose `btoa`.
 */
function toBase64(str: string): string {
  const g = globalThis as { btoa?: (s: string) => string };
  if (typeof g.btoa === "function") {
    try {
      return g.btoa(unescape(encodeURIComponent(str)));
    } catch {
      // fall through to manual encoder
    }
  }
  const chars =
    "ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789+/";
  const bytes = new TextEncoder().encode(str);
  let out = "";
  let i = 0;
  for (; i + 2 < bytes.length; i += 3) {
    const a = bytes[i] ?? 0;
    const b = bytes[i + 1] ?? 0;
    const c = bytes[i + 2] ?? 0;
    out +=
      (chars[a >> 2] ?? "") +
      (chars[((a & 3) << 4) | (b >> 4)] ?? "") +
      (chars[((b & 15) << 2) | (c >> 6)] ?? "") +
      (chars[c & 63] ?? "");
  }
  if (i < bytes.length) {
    const a = bytes[i] ?? 0;
    const b = i + 1 < bytes.length ? (bytes[i + 1] ?? 0) : 0;
    out +=
      (chars[a >> 2] ?? "") +
      (chars[((a & 3) << 4) | (b >> 4)] ?? "");
    out +=
      i + 1 < bytes.length ? (chars[(b & 15) << 2] ?? "") + "=" : "==";
  }
  return out;
}

const styles = StyleSheet.create({
  root: { flex: 1, backgroundColor: Colors.surfacePage },
  loading: {
    flex: 1,
    backgroundColor: Colors.surfacePage,
    alignItems: "center",
    justifyContent: "center",
  },
  loadingLabel: { ...Type.body, color: Colors.textSecondary },
  header: {
    flexDirection: "row",
    alignItems: "center",
    justifyContent: "space-between",
    paddingHorizontal: 16,
    paddingVertical: 12,
    backgroundColor: Colors.surfaceBase,
    borderBottomWidth: 1,
    borderBottomColor: "#ececea",
  },
  h1: { ...Type.title, color: Colors.drsGray },
  body: {
    padding: Spacing.md,
    gap: Spacing.md,
    paddingBottom: Spacing.xl,
  },
  lead: { ...Type.body, color: Colors.drsGray, lineHeight: 22 },
  sectionTitle: {
    ...Type.caption,
    fontSize: 12,
    fontWeight: "700",
    color: Colors.drsGrayLight,
    letterSpacing: 0.6,
    marginTop: Spacing.xs,
  },

  // Totals
  totalsCard: {
    backgroundColor: Colors.surfaceBase,
    borderRadius: Radii.drs,
    padding: 16,
    gap: 10,
    ...Shadows.sm,
  },
  totalsRow: {
    flexDirection: "row",
    justifyContent: "space-between",
    alignItems: "center",
  },
  totalsLabel: { ...Type.body, fontSize: 14, color: Colors.textSecondary },
  totalsValue: {
    ...Type.display,
    fontSize: 28,
    color: Colors.drsGreenDark,
    fontWeight: "700",
  },
  totalsValueMuted: {
    ...Type.title,
    fontSize: 18,
    color: Colors.drsGray,
    fontWeight: "600",
  },
  totalsDivider: { height: 1, backgroundColor: "#ececea", marginVertical: 4 },
  variancePill: {
    paddingHorizontal: 10,
    paddingVertical: 4,
    borderRadius: Radii.full,
  },
  variancePillOk: { backgroundColor: "#e8f4d8" },
  variancePillWarn: { backgroundColor: "#fff0db" },
  variancePillLabel: { ...Type.caption, fontSize: 13, fontWeight: "700" },
  variancePillLabelOk: { color: Colors.drsGreenDark },
  variancePillLabelWarn: { color: Colors.drsOrange },
  autoApprove: {
    ...Type.caption,
    fontSize: 12,
    color: Colors.textSecondary,
    lineHeight: 16,
  },

  // Groups
  groupsCard: {
    backgroundColor: Colors.surfaceBase,
    borderRadius: Radii.drs,
    paddingHorizontal: 14,
    ...Shadows.sm,
  },
  groupRow: {
    flexDirection: "row",
    alignItems: "center",
    paddingVertical: 12,
    gap: Spacing.sm,
  },
  groupRowDivider: { borderBottomWidth: 1, borderBottomColor: "#ececea" },
  groupMain: { flex: 1 },
  groupId: { ...Type.bodyBold, fontSize: 15, color: Colors.drsGray },
  groupSub: {
    ...Type.caption,
    fontSize: 12,
    color: Colors.textSecondary,
    marginTop: 2,
  },
  groupPill: {
    paddingHorizontal: 10,
    paddingVertical: 3,
    borderRadius: Radii.full,
  },
  groupPillLabel: { ...Type.caption, fontSize: 12, fontWeight: "700" },

  // Driver
  driverCard: {
    backgroundColor: Colors.surfaceBase,
    borderRadius: Radii.drs,
    padding: 14,
    flexDirection: "row",
    alignItems: "center",
    gap: 12,
    ...Shadows.sm,
  },
  driverAvatar: {
    width: 42,
    height: 42,
    borderRadius: 21,
    backgroundColor: Colors.drsGreen,
    alignItems: "center",
    justifyContent: "center",
  },
  driverInitials: { ...Type.bodyBold, color: "#fff" },
  driverMain: { flex: 1 },
  driverName: { ...Type.bodyBold, color: Colors.drsGray },
  driverSub: {
    ...Type.caption,
    fontSize: 12,
    color: Colors.textSecondary,
    marginTop: 2,
  },

  warn: {
    flexDirection: "row",
    gap: 10,
    alignItems: "flex-start",
    backgroundColor: "#fff2e0",
    borderWidth: 1,
    borderColor: "#f7d9b5",
    borderRadius: Radii.drs,
    padding: 12,
  },
  warnLabel: {
    ...Type.caption,
    fontSize: 13,
    color: Colors.drsGray,
    flex: 1,
    lineHeight: 18,
  },

  // Inputs
  input: {
    backgroundColor: Colors.surfaceBase,
    borderRadius: Radii.md,
    padding: 12,
    borderWidth: 1,
    borderColor: "#e4e4e2",
    ...Type.body,
    color: Colors.drsGray,
  },

  // Signature
  signPad: {
    alignSelf: "center",
    width: SIGN_WIDTH,
    height: SIGN_HEIGHT,
    backgroundColor: Colors.surfaceBase,
    borderRadius: Radii.md,
    borderWidth: 1.5,
    borderColor: "#e4e4e2",
    borderStyle: "dashed",
    overflow: "hidden",
    alignItems: "center",
    justifyContent: "center",
  },
  signHint: {
    position: "absolute",
    ...Type.caption,
    color: Colors.drsGrayLight,
    fontSize: 13,
  },
  signActions: {
    flexDirection: "row",
    alignItems: "center",
    gap: Spacing.sm,
  },
  signClear: {
    flexDirection: "row",
    alignItems: "center",
    gap: 4,
    paddingHorizontal: 10,
    paddingVertical: 6,
    borderRadius: Radii.md,
    backgroundColor: Colors.surfaceBase,
    borderWidth: 1,
    borderColor: "#e4e4e2",
  },
  signClearLabel: { ...Type.caption, fontSize: 12, color: Colors.drsGray },
  signNote: {
    ...Type.caption,
    fontSize: 11,
    color: Colors.textSecondary,
    flex: 1,
    lineHeight: 15,
  },

  // Terms
  terms: {
    flexDirection: "row",
    alignItems: "flex-start",
    gap: Spacing.sm,
    backgroundColor: Colors.surfaceBase,
    borderRadius: Radii.md,
    padding: 12,
    borderWidth: 1,
    borderColor: "#e4e4e2",
  },
  termsLabel: {
    ...Type.body,
    fontSize: 14,
    color: Colors.drsGray,
    flex: 1,
    lineHeight: 20,
  },

  // Footer
  footer: {
    flexDirection: "row",
    gap: 10,
    padding: 16,
    borderTopWidth: 1,
    borderTopColor: "#ececea",
    backgroundColor: Colors.surfaceBase,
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
  btnPrimary: { backgroundColor: Colors.drsGreenDark },
  btnPrimaryLabel: { ...Type.bodyBold, color: "#fff" },
  btnDisabled: { backgroundColor: "#d5d5d3" },
});
