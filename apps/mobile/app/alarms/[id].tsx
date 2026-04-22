/**
 * Alarm detail — SCR-012.
 *
 * Shown when the user taps an alarm row. Renders a red hero gradient
 * with the severity chip + countdown SLA bar, a card with RVM / code
 * detail, a timeline of log events, and two CTAs:
 *   - "Opret servicesag" → SCR-014 (new case)
 *   - "Nulstil RVM"      → SCR-013 (confirm reset)
 *
 * The reset CTA is disabled when `canRemoteReset === false` (GAP-003
 * quota exhausted for today). The button then routes to the new-case
 * flow so the store isn't left without a path forward.
 */

import { useEffect, useMemo, useRef } from "react";
import {
  Animated,
  Easing,
  Pressable,
  ScrollView,
  StyleSheet,
  Text,
  View,
} from "react-native";
import { LinearGradient } from "expo-linear-gradient";
import { SafeAreaView } from "react-native-safe-area-context";
import { router, useLocalSearchParams } from "expo-router";
import { MaterialCommunityIcons } from "@expo/vector-icons";
import { Colors, Radii, Shadows, Spacing, Type } from "@/constants/theme";
import { useAlarm } from "@/lib/features/alarms/useAlarms";
import type { AlarmSeverity, AlarmTimelineEvent } from "@/lib/features/alarms/types";
import { formatRemaining, slaState } from "@/lib/features/sla";

export default function AlarmDetailScreen() {
  const { id } = useLocalSearchParams<{ id: string }>();
  const { data, isPending, isError } = useAlarm(id);

  const gradient = useMemo<[string, string]>(() => {
    const sev = data?.severity ?? "p1";
    return severityGradient(sev);
  }, [data?.severity]);

  return (
    <View style={{ flex: 1, backgroundColor: Colors.surfacePage }}>
      <LinearGradient colors={gradient} style={styles.hero}>
        <SafeAreaView edges={["top"]}>
          <View style={styles.heroNav}>
            <Pressable
              onPress={() => router.back()}
              style={styles.navBtn}
              accessibilityLabel="Tilbage"
            >
              <MaterialCommunityIcons name="chevron-left" size={22} color="#fff" />
            </Pressable>
            <View style={styles.sevChip}>
              <Text style={styles.sevChipLabel}>
                {data ? `${data.severity.toUpperCase()} · ${sevLabel(data.severity)}` : "Alarm"}
              </Text>
            </View>
            <Pressable style={styles.navBtn} accessibilityLabel="Menu">
              <MaterialCommunityIcons name="dots-vertical" size={20} color="#fff" />
            </Pressable>
          </View>

          <View style={styles.heroTitle}>
            <Text style={styles.heroCode}>{data?.code ?? "F-----"}</Text>
            <Text style={styles.heroH1}>
              {isPending ? "Henter …" : isError ? "Kunne ikke hente alarm" : data?.title}
            </Text>
            {data ? (
              <Text style={styles.heroSub}>
                {data.rvmId} · {data.storeName}
              </Text>
            ) : null}
          </View>

          {data ? (
            <SlaBar deadline={data.slaDeadline} openedAt={data.openedAt} />
          ) : null}
        </SafeAreaView>
      </LinearGradient>

      <ScrollView contentContainerStyle={styles.body}>
        <Card title="Detaljer">
          <KV label="RVM" value={data ? `${data.rvm.id} · ${data.rvm.model}` : "—"} />
          <KV label="Butik" value={data?.rvm.storeName ?? "—"} />
          <KV
            label="Første alarm"
            value={data?.openedAt ? formatTime(data.openedAt) : "—"}
          />
          <KV label="Fejlkode" value={data?.errorCode ?? "—"} />
          <KV
            label="Tildelt"
            value={data?.assignee ? data.assignee.name : "Ingen"}
          />
        </Card>

        {data?.canRemoteReset === false ? (
          <View style={styles.quotaCard}>
            <MaterialCommunityIcons
              name="alert-octagon-outline"
              size={20}
              color={Colors.drsOrange}
            />
            <View style={{ flex: 1 }}>
              <Text style={styles.quotaTitle}>
                Daglig nulstillings-kvote opbrugt
              </Text>
              <Text style={styles.quotaBody}>
                {data.resetQuota.used} af {data.resetQuota.max} nulstillinger
                brugt i dag. Opret i stedet en servicesag — en tekniker
                besvarer hurtigst muligt.
              </Text>
            </View>
          </View>
        ) : null}

        <Card title="Hændelses-log">
          <Timeline events={data?.timeline ?? []} />
        </Card>
      </ScrollView>

      <View style={styles.foot}>
        <Pressable
          onPress={() => router.push(`/alarms/new?rvmId=${data?.rvmId ?? ""}`)}
          style={({ pressed }) => [
            styles.btn,
            styles.btnSecondary,
            pressed && { opacity: 0.9 },
          ]}
        >
          <Text style={styles.btnSecondaryLabel}>Opret servicesag</Text>
        </Pressable>
        <Pressable
          disabled={!data?.canRemoteReset}
          onPress={() => router.push(`/alarms/${id}/reset`)}
          style={({ pressed }) => [
            styles.btn,
            styles.btnPrimary,
            !data?.canRemoteReset && styles.btnDisabled,
            pressed && { opacity: 0.9 },
          ]}
        >
          <Text style={styles.btnPrimaryLabel}>Nulstil RVM</Text>
        </Pressable>
      </View>
    </View>
  );
}

function severityGradient(sev: AlarmSeverity): [string, string] {
  switch (sev) {
    case "p1":
      return ["#c0392b", "#8c2a20"];
    case "p2":
      return ["#f47e1f", "#c0611b"];
    case "p3":
      return ["#b88d00", "#8a6900"];
  }
}

function sevLabel(sev: AlarmSeverity): string {
  switch (sev) {
    case "p1":
      return "KRITISK";
    case "p2":
      return "ADVARSEL";
    case "p3":
      return "INFORMATION";
  }
}

function formatTime(iso: string): string {
  const d = new Date(iso);
  return d.toLocaleTimeString("da-DK", {
    hour: "2-digit",
    minute: "2-digit",
    second: "2-digit",
  });
}

function SlaBar({
  deadline,
  openedAt,
}: {
  deadline: string | null;
  openedAt: string;
}) {
  const state = slaState(deadline);
  const label = formatRemaining(deadline);
  const opacity = useRef(new Animated.Value(1)).current;

  useEffect(() => {
    if (state === "ok") return;
    const loop = Animated.loop(
      Animated.sequence([
        Animated.timing(opacity, {
          toValue: 0.3,
          duration: 750,
          useNativeDriver: true,
          easing: Easing.inOut(Easing.ease),
        }),
        Animated.timing(opacity, {
          toValue: 1,
          duration: 750,
          useNativeDriver: true,
          easing: Easing.inOut(Easing.ease),
        }),
      ]),
    );
    loop.start();
    return () => loop.stop();
  }, [state, opacity]);

  if (state === "none" || !label) return null;
  return (
    <View style={styles.slaBar}>
      <Animated.View style={[styles.slaDot, { opacity }]} />
      <View style={{ flex: 1 }}>
        <Text style={styles.slaTitle}>SLA: Svartid</Text>
        <Text style={styles.slaValue}>{label}</Text>
      </View>
      <View style={styles.slaRight}>
        <Text style={styles.slaRightText}>
          Startet {formatTime(openedAt).slice(0, 5)}
        </Text>
        {deadline ? (
          <Text style={styles.slaRightText}>
            Deadline {formatTime(deadline).slice(0, 5)}
          </Text>
        ) : null}
      </View>
    </View>
  );
}

function Card({
  title,
  children,
}: {
  title: string;
  children: React.ReactNode;
}) {
  return (
    <View style={styles.card}>
      <Text style={styles.cardTitle}>{title.toUpperCase()}</Text>
      {children}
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

function Timeline({ events }: { events: readonly AlarmTimelineEvent[] }) {
  if (events.length === 0) {
    return <Text style={styles.tlEmpty}>Ingen hændelser endnu.</Text>;
  }
  return (
    <View style={styles.tl}>
      <View style={styles.tlRail} />
      {events.map((ev, idx) => (
        <View key={`${ev.at}-${idx}`} style={styles.tlItem}>
          <View
            style={[
              styles.tlDot,
              ev.kind === "opened" || ev.kind === "escalated"
                ? { backgroundColor: Colors.error }
                : null,
            ]}
          />
          <View style={{ flex: 1 }}>
            <Text style={styles.tlTime}>
              {formatTime(ev.at).slice(0, 5)} · {ev.actor ?? "System"}
            </Text>
            <Text style={styles.tlMsg}>{ev.message}</Text>
          </View>
        </View>
      ))}
    </View>
  );
}

const styles = StyleSheet.create({
  hero: {
    paddingHorizontal: 20,
    paddingBottom: 20,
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
    backgroundColor: "rgba(255,255,255,0.18)",
    alignItems: "center",
    justifyContent: "center",
  },
  sevChip: {
    paddingHorizontal: 10,
    paddingVertical: 4,
    borderRadius: 6,
    backgroundColor: "rgba(255,255,255,0.22)",
  },
  sevChipLabel: {
    ...Type.caption,
    fontSize: 11,
    letterSpacing: 0.5,
    fontWeight: "700",
    color: "#fff",
  },
  heroTitle: { paddingHorizontal: 4, paddingBottom: 22 },
  heroCode: {
    ...Type.caption,
    fontFamily: "Courier New",
    color: "rgba(255,255,255,0.85)",
    letterSpacing: 0.5,
  },
  heroH1: {
    fontSize: 26,
    fontWeight: "700",
    color: "#fff",
    marginTop: 4,
    lineHeight: 32,
    letterSpacing: -0.3,
  },
  heroSub: {
    ...Type.body,
    color: "rgba(255,255,255,0.9)",
    marginTop: 10,
  },
  slaBar: {
    flexDirection: "row",
    alignItems: "center",
    gap: 10,
    backgroundColor: "rgba(0,0,0,0.22)",
    borderRadius: Radii.drs,
    paddingHorizontal: 14,
    paddingVertical: 12,
    marginHorizontal: 4,
  },
  slaDot: {
    width: 10,
    height: 10,
    borderRadius: 5,
    backgroundColor: "#fff",
  },
  slaTitle: {
    ...Type.caption,
    fontSize: 11,
    letterSpacing: 0.6,
    color: "rgba(255,255,255,0.85)",
  },
  slaValue: { ...Type.bodyBold, color: "#fff", fontSize: 15 },
  slaRight: { alignItems: "flex-end" },
  slaRightText: {
    ...Type.caption,
    fontSize: 11,
    color: "rgba(255,255,255,0.85)",
  },
  body: {
    padding: 16,
    paddingBottom: 140,
    gap: Spacing.sm,
  },
  card: {
    backgroundColor: Colors.surfaceBase,
    borderRadius: Radii.drs,
    padding: 16,
    ...Shadows.sm,
  },
  cardTitle: {
    ...Type.caption,
    fontSize: 12,
    fontWeight: "700",
    color: Colors.drsGrayLight,
    letterSpacing: 0.6,
    marginBottom: 10,
  },
  kvRow: {
    flexDirection: "row",
    marginBottom: 8,
  },
  kvLabel: {
    ...Type.body,
    fontSize: 14,
    color: Colors.textSecondary,
    width: 110,
  },
  kvValue: {
    ...Type.body,
    fontSize: 14,
    fontWeight: "500",
    color: Colors.drsGray,
    flex: 1,
  },
  quotaCard: {
    flexDirection: "row",
    alignItems: "flex-start",
    gap: Spacing.sm,
    backgroundColor: "#fff2e0",
    borderRadius: Radii.drs,
    padding: 14,
    borderWidth: 1,
    borderColor: "#f7d9b5",
  },
  quotaTitle: {
    ...Type.bodyBold,
    color: Colors.drsOrange,
    marginBottom: 2,
  },
  quotaBody: { ...Type.caption, fontSize: 13, color: Colors.drsGray, lineHeight: 18 },
  tl: {
    position: "relative",
    paddingLeft: 18,
  },
  tlRail: {
    position: "absolute",
    left: 5,
    top: 6,
    bottom: 6,
    width: 2,
    backgroundColor: "#e4e4e2",
  },
  tlItem: {
    flexDirection: "row",
    gap: Spacing.sm,
    paddingVertical: 6,
  },
  tlDot: {
    position: "absolute",
    left: -18,
    top: 10,
    width: 12,
    height: 12,
    borderRadius: 6,
    backgroundColor: Colors.drsGreen,
    borderWidth: 2,
    borderColor: "#fff",
  },
  tlTime: { ...Type.caption, fontSize: 12, color: Colors.drsGrayLight, fontWeight: "500" },
  tlMsg: { ...Type.body, fontSize: 14, color: Colors.drsGray, marginTop: 2 },
  tlEmpty: { ...Type.caption, color: Colors.textSecondary },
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
  btnPrimary: {
    backgroundColor: Colors.drsGreen,
  },
  btnPrimaryLabel: {
    ...Type.bodyBold,
    color: "#fff",
    fontSize: 14,
  },
  btnSecondary: {
    backgroundColor: Colors.surfacePage,
    borderWidth: 1.5,
    borderColor: "#e4e4e2",
  },
  btnSecondaryLabel: {
    ...Type.bodyBold,
    color: Colors.drsGray,
    fontSize: 14,
  },
  btnDisabled: {
    backgroundColor: "#d5d5d3",
  },
});
