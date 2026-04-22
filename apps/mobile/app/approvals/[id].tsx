/**
 * Approval detail + decision (SCR-061).
 *
 * The manager sees the full visit breakdown — per-RVM and per-box counts,
 * signature, photos, and a history timeline. They then approve or reject
 * with an optional note. Reject can optionally include per-box count
 * adjustments which the server re-runs through the variance check.
 */

import { useMemo, useState } from "react";
import {
  ActivityIndicator,
  Alert,
  Image,
  KeyboardAvoidingView,
  Platform,
  Pressable,
  ScrollView,
  StyleSheet,
  Text,
  TextInput,
  View,
} from "react-native";
import { SafeAreaView } from "react-native-safe-area-context";
import { Stack, router, useLocalSearchParams } from "expo-router";
import { MaterialCommunityIcons } from "@expo/vector-icons";
import { Colors, Radii, Shadows, Spacing, Type } from "@/constants/theme";
import {
  formatVariance,
  statusTone,
  useApproval,
  useDecide,
} from "@/lib/features/approvals/useApprovals";
import type {
  ApprovalDetail,
  ApprovalRvmLine,
  ApprovalStatus,
} from "@/lib/features/approvals/types";

type Decision = "approve" | "reject" | null;

export default function ApprovalDetailScreen() {
  const { id } = useLocalSearchParams<{ id: string }>();
  const idStr = Array.isArray(id) ? id[0] : id;
  const { data, isPending, isError, refetch } = useApproval(idStr);
  const decide = useDecide(idStr ?? "");

  const [decision, setDecision] = useState<Decision>(null);
  const [note, setNote] = useState("");

  if (isPending && !data) {
    return (
      <SafeAreaView style={styles.root} edges={["top"]}>
        <ActivityIndicator color={Colors.drsGreenDark} style={{ marginTop: 40 }} />
      </SafeAreaView>
    );
  }

  if (isError || !data) {
    return (
      <SafeAreaView style={styles.root} edges={["top"]}>
        <View style={styles.placeholder}>
          <Text style={styles.err}>Kunne ikke hente godkendelsen.</Text>
          <Pressable onPress={() => void refetch()} style={styles.retryBtn}>
            <Text style={styles.retryLabel}>Prøv igen</Text>
          </Pressable>
        </View>
      </SafeAreaView>
    );
  }

  const locked = data.status !== "pending";

  const onSubmit = () => {
    if (!decision || !idStr) return;
    const trimmed = note.trim();
    const payload = {
      decision,
      note: trimmed.length > 0 ? trimmed : null,
    } as const;
    decide.mutate(payload, {
      onSuccess: () => {
        Alert.alert(
          decision === "approve" ? "Godkendt" : "Afvist",
          decision === "approve"
            ? "Afhentningen er godkendt og chaufføren er underrettet."
            : "Afhentningen er afvist og sendt tilbage til chaufføren.",
          [{ text: "OK", onPress: () => router.replace("/approvals") }],
        );
      },
      onError: () =>
        Alert.alert(
          "Kunne ikke gemme afgørelsen",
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
        <Text style={styles.h1}>Godkendelse</Text>
        <View style={styles.iconBtn} />
      </View>

      <KeyboardAvoidingView
        behavior={Platform.OS === "ios" ? "padding" : undefined}
        style={{ flex: 1 }}
      >
        <ScrollView contentContainerStyle={styles.scroll} keyboardShouldPersistTaps="handled">
          <StatusHeader data={data} />
          <SummaryCard data={data} />
          {data.driverNote ? (
            <NoteCard title="Note fra chauffør" body={data.driverNote} />
          ) : null}
          <LinesCard data={data} />
          <SignatureCard data={data} />
          {data.photos.length > 0 ? <PhotosCard data={data} /> : null}
          <HistoryCard data={data} />
        </ScrollView>

        {!locked ? (
          <View style={styles.footer}>
            <View style={styles.decisionRow}>
              <Pressable
                onPress={() => setDecision("reject")}
                style={[
                  styles.decisionBtn,
                  decision === "reject" && styles.decisionBtnRejectOn,
                ]}
              >
                <MaterialCommunityIcons
                  name="close"
                  size={18}
                  color={decision === "reject" ? "#fff" : Colors.error}
                />
                <Text
                  style={[
                    styles.decisionLabel,
                    { color: decision === "reject" ? "#fff" : Colors.error },
                  ]}
                >
                  Afvis
                </Text>
              </Pressable>

              <Pressable
                onPress={() => setDecision("approve")}
                style={[
                  styles.decisionBtn,
                  decision === "approve" && styles.decisionBtnApproveOn,
                ]}
              >
                <MaterialCommunityIcons
                  name="check"
                  size={18}
                  color={decision === "approve" ? "#fff" : Colors.drsGreenDark}
                />
                <Text
                  style={[
                    styles.decisionLabel,
                    {
                      color:
                        decision === "approve" ? "#fff" : Colors.drsGreenDark,
                    },
                  ]}
                >
                  Godkend
                </Text>
              </Pressable>
            </View>

            {decision ? (
              <TextInput
                value={note}
                onChangeText={setNote}
                placeholder={
                  decision === "reject"
                    ? "Skriv en begrundelse (kræves ved afvisning)…"
                    : "Valgfri note til historikken"
                }
                placeholderTextColor={Colors.drsGrayLight}
                multiline
                style={styles.noteInput}
              />
            ) : null}

            <Pressable
              onPress={onSubmit}
              disabled={
                !decision ||
                decide.isPending ||
                (decision === "reject" && note.trim().length < 3)
              }
              style={({ pressed }) => [
                styles.submitBtn,
                {
                  backgroundColor:
                    decision === "reject"
                      ? Colors.error
                      : decision === "approve"
                        ? Colors.drsGreenDark
                        : Colors.drsGrayLight,
                },
                (!decision ||
                  (decision === "reject" && note.trim().length < 3)) && {
                  backgroundColor: Colors.drsGrayLight,
                },
                pressed && decision && { opacity: 0.92 },
              ]}
            >
              {decide.isPending ? (
                <ActivityIndicator color="#fff" />
              ) : (
                <Text style={styles.submitLabel}>
                  {decision === "reject"
                    ? "Bekræft afvisning"
                    : decision === "approve"
                      ? "Bekræft godkendelse"
                      : "Vælg en afgørelse"}
                </Text>
              )}
            </Pressable>
          </View>
        ) : null}
      </KeyboardAvoidingView>
    </SafeAreaView>
  );
}

function StatusHeader({ data }: { data: ApprovalDetail }) {
  const tone = statusTone(data.status);
  return (
    <View style={styles.statusHeader}>
      <View>
        <Text style={styles.storeName}>{data.storeName}</Text>
        <Text style={styles.driver}>
          {data.driverName} · afleveret {shortDateTime(data.submittedUtc)}
        </Text>
      </View>
      <View style={[styles.statusPill, statusPillStyle(tone)]}>
        <Text style={[styles.statusLabel, statusPillText(tone)]}>
          {statusLabel(data.status)}
        </Text>
      </View>
    </View>
  );
}

function SummaryCard({ data }: { data: ApprovalDetail }) {
  const varianceTone = varianceLevel(data.variancePercent);
  return (
    <View style={styles.card}>
      <Text style={styles.cardTitle}>Total</Text>
      <View style={styles.numbers}>
        <View style={styles.numberCell}>
          <Text style={styles.numberLabel}>Forventet</Text>
          <Text style={styles.numberValue}>
            {formatInt(data.totalExpected)}
          </Text>
        </View>
        <View style={styles.numberCell}>
          <Text style={styles.numberLabel}>Talt</Text>
          <Text style={styles.numberValue}>
            {formatInt(data.totalCounted)}
          </Text>
        </View>
        <View style={styles.numberCell}>
          <Text style={styles.numberLabel}>Afvigelse</Text>
          <Text style={[styles.numberValue, { color: varianceTone }]}>
            {formatVariance(data.variancePercent)}
          </Text>
        </View>
      </View>
    </View>
  );
}

function LinesCard({ data }: { data: ApprovalDetail }) {
  return (
    <View style={styles.card}>
      <Text style={styles.cardTitle}>Per RVM</Text>
      {data.lines.map((line) => (
        <RvmLine key={line.rvmId} line={line} />
      ))}
    </View>
  );
}

function RvmLine({ line }: { line: ApprovalRvmLine }) {
  const tone = varianceLevel(line.variancePercent);
  return (
    <View style={styles.rvmBlock}>
      <View style={styles.rvmHeader}>
        <Text style={styles.rvmLabel}>{line.rvmLabel}</Text>
        <Text style={[styles.rvmVariance, { color: tone }]}>
          {formatVariance(line.variancePercent)}
        </Text>
      </View>
      <Text style={styles.rvmCounts}>
        {formatInt(line.counted)} talt · {formatInt(line.expected)} forventet
      </Text>
      {line.boxes.map((b) => (
        <View key={b.boxId} style={styles.boxRow}>
          <Text style={styles.boxLabel}>{b.label}</Text>
          <Text style={styles.boxValue}>
            {formatInt(b.counted)} / {formatInt(b.expected)}
          </Text>
        </View>
      ))}
    </View>
  );
}

function SignatureCard({ data }: { data: ApprovalDetail }) {
  return (
    <View style={styles.card}>
      <Text style={styles.cardTitle}>Signatur</Text>
      <Text style={styles.cardHint}>Underskrevet af {data.signerName}</Text>
      {data.signaturePngUrl ? (
        <View style={styles.signatureBox}>
          <Image
            source={{ uri: data.signaturePngUrl }}
            style={styles.signatureImg}
            resizeMode="contain"
          />
        </View>
      ) : (
        <View style={[styles.signatureBox, styles.signatureMissing]}>
          <MaterialCommunityIcons
            name="draw"
            size={24}
            color={Colors.drsGrayLight}
          />
          <Text style={styles.signatureMissingLabel}>Ingen signatur vedlagt</Text>
        </View>
      )}
    </View>
  );
}

function PhotosCard({ data }: { data: ApprovalDetail }) {
  return (
    <View style={styles.card}>
      <Text style={styles.cardTitle}>Fotos ({data.photos.length})</Text>
      <ScrollView
        horizontal
        showsHorizontalScrollIndicator={false}
        contentContainerStyle={{ gap: Spacing.sm }}
      >
        {data.photos.map((photo) => (
          <Image
            key={photo.id}
            source={{ uri: photo.thumbnailUrl ?? photo.url }}
            style={styles.photo}
          />
        ))}
      </ScrollView>
    </View>
  );
}

function HistoryCard({ data }: { data: ApprovalDetail }) {
  const history = useMemo(() => data.history.slice().reverse(), [data.history]);
  return (
    <View style={styles.card}>
      <Text style={styles.cardTitle}>Historik</Text>
      {history.map((h, idx) => (
        <View
          key={`${h.atUtc}-${idx}`}
          style={[styles.historyRow, idx === 0 && { marginTop: 0 }]}
        >
          <View style={styles.historyDot} />
          <View style={{ flex: 1 }}>
            <Text style={styles.historyAction}>{h.action}</Text>
            <Text style={styles.historyMeta}>
              {h.actor} · {shortDateTime(h.atUtc)}
            </Text>
            {h.note ? (
              <Text style={styles.historyNote}>{h.note}</Text>
            ) : null}
          </View>
        </View>
      ))}
    </View>
  );
}

function NoteCard({ title, body }: { title: string; body: string }) {
  return (
    <View style={styles.card}>
      <Text style={styles.cardTitle}>{title}</Text>
      <Text style={styles.noteBody}>{body}</Text>
    </View>
  );
}

function statusLabel(s: ApprovalStatus): string {
  switch (s) {
    case "pending":
      return "Afventer";
    case "approved":
      return "Godkendt";
    case "rejected":
      return "Afvist";
    case "expired":
      return "Udløbet";
  }
}

function statusPillStyle(tone: "warning" | "success" | "danger" | "muted"): { backgroundColor: string } {
  switch (tone) {
    case "warning":
      return { backgroundColor: "#fdeddd" };
    case "success":
      return { backgroundColor: "#eaf5d6" };
    case "danger":
      return { backgroundColor: "#fce4e0" };
    case "muted":
      return { backgroundColor: "#f1f1ef" };
  }
}

function statusPillText(tone: "warning" | "success" | "danger" | "muted"): { color: string } {
  switch (tone) {
    case "warning":
      return { color: Colors.drsOrange };
    case "success":
      return { color: Colors.drsGreenDark };
    case "danger":
      return { color: Colors.error };
    case "muted":
      return { color: Colors.drsGrayLight };
  }
}

function varianceLevel(pct: number): string {
  const abs = Math.abs(pct);
  if (abs >= 25) return Colors.error;
  if (abs >= 10) return Colors.drsOrange;
  return Colors.drsGreenDark;
}

function shortDateTime(iso: string): string {
  const d = new Date(iso);
  if (Number.isNaN(d.getTime())) return iso;
  const day = String(d.getDate()).padStart(2, "0");
  const month = String(d.getMonth() + 1).padStart(2, "0");
  const hh = String(d.getHours()).padStart(2, "0");
  const mm = String(d.getMinutes()).padStart(2, "0");
  return `${day}.${month} · ${hh}:${mm}`;
}

function formatInt(n: number): string {
  return Math.max(0, Math.floor(n)).toLocaleString("da-DK").replace(/,/g, ".");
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
  scroll: {
    padding: Spacing.md,
    paddingBottom: 40,
    gap: Spacing.md,
  },
  statusHeader: {
    flexDirection: "row",
    alignItems: "flex-start",
    justifyContent: "space-between",
    gap: Spacing.sm,
  },
  storeName: { ...Type.title, fontSize: 18, color: Colors.drsGray },
  driver: { ...Type.caption, fontSize: 13, color: Colors.textSecondary, marginTop: 4 },
  statusPill: {
    paddingHorizontal: 10,
    paddingVertical: 5,
    borderRadius: 12,
  },
  statusLabel: { ...Type.caption, fontSize: 12, fontWeight: "700" },
  card: {
    backgroundColor: Colors.surfaceBase,
    borderRadius: Radii.drs,
    padding: Spacing.md,
    gap: Spacing.sm,
    ...Shadows.sm,
  },
  cardTitle: { ...Type.bodyBold, color: Colors.drsGray },
  cardHint: { ...Type.caption, fontSize: 13, color: Colors.textSecondary },
  numbers: {
    flexDirection: "row",
    gap: Spacing.sm,
    paddingHorizontal: 4,
    backgroundColor: Colors.surfacePage,
    borderRadius: Radii.md,
    paddingVertical: Spacing.xs,
  },
  numberCell: { flex: 1, alignItems: "center", paddingVertical: 8 },
  numberLabel: { ...Type.caption, fontSize: 11, color: Colors.drsGrayLight },
  numberValue: { ...Type.title, fontSize: 18, color: Colors.drsGray, marginTop: 2 },
  rvmBlock: {
    paddingTop: Spacing.sm,
    borderTopWidth: 1,
    borderTopColor: "#f1f1ef",
  },
  rvmHeader: {
    flexDirection: "row",
    justifyContent: "space-between",
    alignItems: "baseline",
  },
  rvmLabel: { ...Type.bodyBold, color: Colors.drsGray },
  rvmVariance: { ...Type.bodyBold, fontSize: 15 },
  rvmCounts: { ...Type.caption, fontSize: 13, color: Colors.textSecondary, marginTop: 2 },
  boxRow: {
    flexDirection: "row",
    justifyContent: "space-between",
    paddingVertical: 4,
  },
  boxLabel: { ...Type.caption, fontSize: 13, color: Colors.textSecondary },
  boxValue: { ...Type.caption, fontSize: 13, fontWeight: "600", color: Colors.drsGray },
  signatureBox: {
    height: 120,
    backgroundColor: Colors.surfacePage,
    borderRadius: Radii.md,
    padding: Spacing.sm,
    alignItems: "center",
    justifyContent: "center",
  },
  signatureImg: { width: "100%", height: "100%" },
  signatureMissing: { gap: Spacing.xs },
  signatureMissingLabel: {
    ...Type.caption,
    fontSize: 13,
    color: Colors.drsGrayLight,
  },
  photo: {
    width: 96,
    height: 96,
    borderRadius: Radii.md,
    backgroundColor: Colors.surfacePage,
  },
  historyRow: {
    flexDirection: "row",
    gap: Spacing.sm,
    marginTop: Spacing.sm,
  },
  historyDot: {
    width: 8,
    height: 8,
    borderRadius: 4,
    backgroundColor: Colors.drsGreen,
    marginTop: 6,
  },
  historyAction: { ...Type.body, color: Colors.drsGray },
  historyMeta: { ...Type.caption, fontSize: 12, color: Colors.drsGrayLight, marginTop: 2 },
  historyNote: {
    ...Type.caption,
    fontSize: 13,
    color: Colors.textSecondary,
    marginTop: 4,
    fontStyle: "italic",
  },
  noteBody: { ...Type.body, color: Colors.drsGray },
  footer: {
    padding: Spacing.md,
    backgroundColor: Colors.surfaceBase,
    borderTopWidth: 1,
    borderTopColor: "#e4e4e2",
    gap: Spacing.sm,
  },
  decisionRow: { flexDirection: "row", gap: Spacing.sm },
  decisionBtn: {
    flex: 1,
    flexDirection: "row",
    alignItems: "center",
    justifyContent: "center",
    gap: 6,
    paddingVertical: 12,
    borderRadius: Radii.drs,
    borderWidth: 1.5,
    borderColor: "#e4e4e2",
    backgroundColor: Colors.surfacePage,
  },
  decisionBtnApproveOn: {
    backgroundColor: Colors.drsGreenDark,
    borderColor: Colors.drsGreenDark,
  },
  decisionBtnRejectOn: {
    backgroundColor: Colors.error,
    borderColor: Colors.error,
  },
  decisionLabel: { ...Type.bodyBold, fontSize: 15 },
  noteInput: {
    ...Type.body,
    borderWidth: 1,
    borderColor: "#e4e4e2",
    borderRadius: Radii.md,
    padding: Spacing.sm,
    minHeight: 70,
    textAlignVertical: "top",
    color: Colors.drsGray,
    backgroundColor: Colors.surfacePage,
  },
  submitBtn: {
    borderRadius: Radii.drs,
    paddingVertical: 14,
    alignItems: "center",
  },
  submitLabel: { ...Type.bodyBold, color: "#fff" },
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
