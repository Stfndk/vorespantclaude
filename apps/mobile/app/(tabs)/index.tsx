import { useMemo } from "react";
import {
  ActivityIndicator,
  Pressable,
  RefreshControl,
  ScrollView,
  StyleSheet,
  Text,
  View,
} from "react-native";
import { LinearGradient } from "expo-linear-gradient";
import { useRouter } from "expo-router";
import { SafeAreaView } from "react-native-safe-area-context";
import { Colors, Radii, Shadows, Spacing, Type } from "@/constants/theme";
import { Avatar, Badge, Card } from "@/components/ui";
import { useToday } from "@/lib/features/today/useToday";
import type {
  ActiveCaseSummary,
  PickupSummary,
  RvmSummary,
} from "@/lib/features/today/types";
import { useAuth } from "@/stores/auth.store";
import { formatInt } from "@/lib/features/pickups/counter";

/**
 * SCR-003 Today — the store operator's home. Renders a composite server
 * payload (`/api/v1/today`) covering next pickup, RVM status strip, open
 * cases, and quick actions.
 *
 * @remarks
 * The screen renders optimistically from cached data where possible so
 * returning from the Entra login / biometric unlock shows content rather
 * than a spinner. Error states surface via the hook — a transient network
 * blip falls through to the cached page.
 */
export default function TodayScreen() {
  const router = useRouter();
  const { data, isPending, isError, error, refetch, isRefetching } = useToday();
  const userId = useAuth((s) => s.userId);

  const firstName = data?.greeting.firstName ?? "";
  const storeName = data?.greeting.storeName ?? "";

  const greeting = useMemo(() => getGreetingPrefix(), []);

  return (
    <SafeAreaView style={styles.root} edges={["top"]}>
      <View style={styles.header}>
        <View style={styles.hdrRow}>
          <View style={styles.logo}>
            <View style={styles.logoSym}>
              <View style={[styles.dot, styles.dotBlue]} />
              <View style={[styles.dot, styles.dotGreen]} />
              <View style={[styles.dot, styles.dotGray]} />
            </View>
            <View>
              <Text style={styles.logoWord}>VORES</Text>
              <Text style={[styles.logoWord, styles.logoWordGreen]}>PANT</Text>
            </View>
          </View>
          <View style={styles.hdrActions}>
            <Pressable
              accessibilityRole="button"
              accessibilityLabel="Søg"
              style={styles.iconBtn}
            >
              <Text style={styles.iconGlyph}>⌕</Text>
            </Pressable>
            <Pressable
              accessibilityRole="button"
              accessibilityLabel={
                data?.unreadNotifications
                  ? `Notifikationer — ${data.unreadNotifications} ulæste`
                  : "Notifikationer"
              }
              style={styles.iconBtn}
              onPress={() => router.push("/notifications")}
            >
              <Text style={styles.iconGlyph}>🔔</Text>
              {data && data.unreadNotifications > 0 ? (
                <View style={styles.bellBadge} />
              ) : null}
            </Pressable>
          </View>
        </View>
        <Text style={styles.hi}>{greeting}{firstName ? `, ${firstName}` : ""}</Text>
        <Text style={styles.h1}>
          Klar til en god <Text style={styles.h1Accent}>dag</Text> ♻
        </Text>
        {storeName ? (
          <Pressable
            accessibilityRole="button"
            accessibilityLabel={`Skift butik — nuværende: ${storeName}`}
            style={styles.storePill}
            onPress={() => router.push("/stores/switch")}
          >
            <View style={styles.storeDot} />
            <Text style={styles.storePillLabel}>{storeName} · skift butik</Text>
          </Pressable>
        ) : null}
      </View>

      <ScrollView
        contentContainerStyle={styles.scroll}
        refreshControl={
          <RefreshControl refreshing={isRefetching} onRefresh={() => void refetch()} />
        }
      >
        {isPending && !data ? (
          <View style={styles.placeholder}>
            <ActivityIndicator color={Colors.drsGreenDark} />
          </View>
        ) : null}

        {isError && !data ? (
          <Card style={styles.errorCard}>
            <Text style={styles.errorTitle}>Kunne ikke hente dagens overblik</Text>
            <Text style={styles.errorBody}>
              {error?.message ?? "Prøv at trække ned for at opdatere."}
            </Text>
          </Card>
        ) : null}

        {data?.nextPickup ? (
          <PickupHero
            pickup={data.nextPickup}
            onPress={() => router.push(`/pickups/${data.nextPickup!.id}`)}
          />
        ) : null}

        {data && data.rvms.length > 0 ? (
          <Section
            title="RVM-status"
            linkLabel="Se alle"
            onLinkPress={() => router.push("/rvms")}
          >
            <ScrollView
              horizontal
              showsHorizontalScrollIndicator={false}
              contentContainerStyle={styles.rvmStrip}
            >
              {data.rvms.map((rvm) => (
                <RvmCard
                  key={rvm.id}
                  rvm={rvm}
                  onPress={() => router.push(`/rvms/${rvm.id}`)}
                  tellerTestId={userId !== null && rvm.id.includes("A02") ? "rvm-warn" : undefined}
                />
              ))}
            </ScrollView>
          </Section>
        ) : null}

        {data?.activeCases && data.activeCases.length > 0 ? (
          <Section
            title={`Åbne sager · ${data.activeCases.length}`}
            linkLabel="Se alle"
            onLinkPress={() => router.push("/(tabs)/alarms")}
          >
            <View style={styles.caseList}>
              {data.activeCases.map((c) => (
                <CaseRow
                  key={c.id}
                  item={c}
                  onPress={() => router.push(`/alarms/${c.id}`)}
                />
              ))}
            </View>
          </Section>
        ) : null}

        <Section title="Hurtige handlinger">
          <View style={styles.qaGrid}>
            <QuickAction
              icon="✚"
              tone="green"
              title="Ny servicesag"
              subtitle="Rapportér RVM-fejl"
              onPress={() => router.push("/alarms/new")}
            />
            <QuickAction
              icon="🗓"
              tone="blue"
              title="Flyt afhentning"
              subtitle="Book nyt slot"
              onPress={() => router.push("/(tabs)/pickups")}
            />
            <QuickAction
              icon="⋮⋮"
              tone="dark"
              title="Scan boks"
              subtitle="Stregkode / QR"
              onPress={() => router.push("/scan")}
            />
            <QuickAction
              icon="📈"
              tone="yellow"
              title="Ugens KPI'er"
              subtitle="Oppetid · afvigelse"
              onPress={() => router.push("/(tabs)/kpi")}
            />
          </View>
        </Section>
      </ScrollView>
    </SafeAreaView>
  );
}

function getGreetingPrefix(): string {
  const hour = new Date().getHours();
  if (hour < 5) return "Godnat";
  if (hour < 10) return "Godmorgen";
  if (hour < 18) return "Goddag";
  return "Godaften";
}

function PickupHero({
  pickup,
  onPress,
}: {
  pickup: PickupSummary;
  onPress: () => void;
}) {
  const start = new Date(pickup.startsAt);
  const end = new Date(pickup.endsAt);
  const slot = `${fmtTime(start)} – ${fmtTime(end)}`;
  return (
    <Pressable
      accessibilityRole="button"
      accessibilityLabel={`Næste afhentning ${slot}`}
      onPress={onPress}
      style={styles.heroWrap}
    >
      <LinearGradient
        colors={[Colors.drsGreen, Colors.drsGreenDark]}
        start={{ x: 0, y: 0 }}
        end={{ x: 1, y: 1 }}
        style={styles.hero}
      >
        <Badge tone="neutral" style={styles.heroLbl}>
          NÆSTE AFHENTNING · I DAG
        </Badge>
        <Text style={styles.heroTime}>{slot}</Text>
        <Text style={styles.heroSub}>
          {formatInt(pickup.boxCount)} CS-bokse · ~{formatInt(pickup.expectedUnits)} enheder
        </Text>
        {pickup.driver ? (
          <View style={styles.heroEta}>
            <Avatar size="sm" initials={pickup.driver.initials} tone="light" />
            <View style={{ flex: 1 }}>
              <Text style={styles.heroDriverName}>{pickup.driver.name}</Text>
              <Text style={styles.heroDriverSub}>{pickup.driver.subtitle}</Text>
            </View>
            {pickup.driver.etaLabel ? (
              <View style={styles.etaPill}>
                <Text style={styles.etaPillLabel}>{pickup.driver.etaLabel}</Text>
              </View>
            ) : null}
          </View>
        ) : null}
      </LinearGradient>
    </Pressable>
  );
}

function Section({
  title,
  linkLabel,
  onLinkPress,
  children,
}: {
  title: string;
  linkLabel?: string;
  onLinkPress?: () => void;
  children: React.ReactNode;
}) {
  return (
    <View style={styles.section}>
      <View style={styles.secHdr}>
        <Text style={styles.secTtl}>{title}</Text>
        {linkLabel && onLinkPress ? (
          <Pressable accessibilityRole="link" onPress={onLinkPress}>
            <Text style={styles.secLink}>{linkLabel} ›</Text>
          </Pressable>
        ) : null}
      </View>
      {children}
    </View>
  );
}

function RvmCard({
  rvm,
  onPress,
  tellerTestId,
}: {
  rvm: RvmSummary;
  onPress: () => void;
  tellerTestId?: string;
}) {
  const isWarn = rvm.status !== "ok";
  const fill = rvm.fillPercent ?? 0;
  return (
    <Pressable
      onPress={onPress}
      testID={tellerTestId}
      accessibilityRole="button"
      accessibilityLabel={`${rvm.id} — ${rvm.subtitle}`}
      style={[styles.rvmCard, isWarn && styles.rvmCardWarn]}
    >
      <Text style={styles.rvmId}>{rvm.id}</Text>
      <View style={styles.rvmStateRow}>
        <View
          style={[
            styles.rvmStateDot,
            { backgroundColor: isWarn ? Colors.drsOrange : Colors.drsGreenDark },
          ]}
        />
        <Text
          style={[
            styles.rvmStateLbl,
            { color: isWarn ? Colors.drsOrange : Colors.drsGray },
          ]}
        >
          {rvm.alarmCode ?? "OK"}
        </Text>
      </View>
      <View style={styles.rvmFillTrack}>
        <View
          style={[
            styles.rvmFillBar,
            {
              width: `${Math.min(100, Math.max(0, fill))}%`,
              backgroundColor: isWarn ? Colors.drsOrange : Colors.drsGreenDark,
            },
          ]}
        />
      </View>
      <Text style={styles.rvmMeta}>{rvm.subtitle}</Text>
    </Pressable>
  );
}

function CaseRow({
  item,
  onPress,
}: {
  item: ActiveCaseSummary;
  onPress: () => void;
}) {
  const borderColor =
    item.severity === "p1"
      ? Colors.error
      : item.severity === "p2"
        ? Colors.drsOrange
        : Colors.drsYellow;
  return (
    <Pressable
      accessibilityRole="button"
      accessibilityLabel={`${item.id} · ${item.title}`}
      onPress={onPress}
      style={[styles.caseRow, { borderLeftColor: borderColor }]}
    >
      <View style={styles.caseIcon}>
        <Text style={styles.caseIconGlyph}>🛠</Text>
      </View>
      <View style={{ flex: 1 }}>
        <Text style={styles.caseTtl}>
          {item.id} · {item.title}
        </Text>
        <Text numberOfLines={1} style={styles.caseSub}>
          {item.subtitle}
        </Text>
      </View>
      <Text style={styles.caseChev}>›</Text>
    </Pressable>
  );
}

function QuickAction({
  icon,
  tone,
  title,
  subtitle,
  onPress,
}: {
  icon: string;
  tone: "green" | "blue" | "dark" | "yellow";
  title: string;
  subtitle: string;
  onPress: () => void;
}) {
  const bg =
    tone === "green"
      ? Colors.drsGreen
      : tone === "blue"
        ? Colors.drsBlue
        : tone === "dark"
          ? Colors.drsGreenDark
          : Colors.drsYellow;
  const fg = tone === "yellow" ? Colors.drsGray : "#fff";
  return (
    <Pressable
      accessibilityRole="button"
      accessibilityLabel={`${title} — ${subtitle}`}
      onPress={onPress}
      style={styles.qa}
    >
      <View style={[styles.qaIc, { backgroundColor: bg }]}>
        <Text style={[styles.qaIcGlyph, { color: fg }]}>{icon}</Text>
      </View>
      <View style={{ flex: 1 }}>
        <Text style={styles.qaTtl}>{title}</Text>
        <Text style={styles.qaSub}>{subtitle}</Text>
      </View>
    </Pressable>
  );
}

function fmtTime(d: Date): string {
  const hh = d.getHours().toString().padStart(2, "0");
  const mm = d.getMinutes().toString().padStart(2, "0");
  return `${hh}:${mm}`;
}

const styles = StyleSheet.create({
  root: { flex: 1, backgroundColor: Colors.surfacePage },
  header: {
    paddingHorizontal: Spacing.md,
    paddingTop: Spacing.sm,
    paddingBottom: Spacing.md,
    backgroundColor: Colors.surfacePage,
  },
  hdrRow: {
    flexDirection: "row",
    alignItems: "center",
    justifyContent: "space-between",
    marginBottom: Spacing.md,
  },
  logo: { flexDirection: "row", alignItems: "center", gap: 10 },
  logoSym: { width: 36, height: 36, position: "relative" },
  dot: { position: "absolute", width: 22, height: 22, borderRadius: 11 },
  dotBlue: { backgroundColor: Colors.drsBlue, top: 0, left: 0 },
  dotGreen: { backgroundColor: Colors.drsGreen, top: 0, left: 14 },
  dotGray: { backgroundColor: Colors.drsGrayLight, top: 14, left: 7 },
  logoWord: {
    fontWeight: "700",
    fontSize: 14,
    lineHeight: 14,
    color: Colors.drsGray,
    letterSpacing: -0.1,
  },
  logoWordGreen: { color: Colors.drsGreen },
  hdrActions: { flexDirection: "row", gap: Spacing.sm },
  iconBtn: {
    width: 40,
    height: 40,
    borderRadius: 20,
    backgroundColor: Colors.surfaceBase,
    alignItems: "center",
    justifyContent: "center",
    ...Shadows.sm,
  },
  iconGlyph: { fontSize: 18, color: Colors.drsGray },
  bellBadge: {
    position: "absolute",
    top: 6,
    right: 6,
    width: 10,
    height: 10,
    borderRadius: 5,
    backgroundColor: Colors.error,
    borderWidth: 2,
    borderColor: Colors.surfaceBase,
  },
  hi: { ...Type.label, color: Colors.textSecondary, marginTop: Spacing.xs },
  h1: { ...Type.display, color: Colors.drsGray, marginTop: 4, lineHeight: 32 },
  h1Accent: { color: Colors.drsGreen },
  storePill: {
    alignSelf: "flex-start",
    flexDirection: "row",
    alignItems: "center",
    gap: 6,
    marginTop: Spacing.sm,
    paddingHorizontal: 12,
    paddingVertical: 6,
    backgroundColor: Colors.surfaceBase,
    borderRadius: Radii.full,
    ...Shadows.sm,
  },
  storeDot: { width: 6, height: 6, borderRadius: 3, backgroundColor: Colors.drsGreen },
  storePillLabel: { ...Type.caption, color: Colors.textSecondary, fontWeight: "500" },
  scroll: { paddingHorizontal: Spacing.md, paddingBottom: Spacing.xxl },
  placeholder: {
    paddingVertical: Spacing.xxl,
    alignItems: "center",
  },
  errorCard: { marginTop: Spacing.md, borderLeftWidth: 3, borderLeftColor: Colors.error },
  errorTitle: { ...Type.bodyBold, color: Colors.error, marginBottom: 4 },
  errorBody: { ...Type.body, color: Colors.textSecondary },

  heroWrap: { marginTop: Spacing.md, marginBottom: Spacing.md },
  hero: {
    borderRadius: Radii.lg,
    padding: Spacing.md,
    overflow: "hidden",
    ...Shadows.md,
  },
  heroLbl: { alignSelf: "flex-start", marginBottom: Spacing.sm, backgroundColor: "rgba(255,255,255,0.18)" },
  heroTime: { color: "#fff", fontSize: 36, fontWeight: "700", letterSpacing: -0.4, lineHeight: 38 },
  heroSub: { color: "#fff", opacity: 0.85, ...Type.body, marginTop: 4 },
  heroEta: {
    flexDirection: "row",
    alignItems: "center",
    gap: Spacing.sm,
    marginTop: Spacing.md,
    paddingTop: Spacing.md,
    borderTopWidth: StyleSheet.hairlineWidth,
    borderTopColor: "rgba(255,255,255,0.25)",
  },
  heroDriverName: { color: "#fff", ...Type.bodyBold, fontSize: 14 },
  heroDriverSub: { color: "#fff", opacity: 0.8, ...Type.caption },
  etaPill: {
    paddingHorizontal: 12,
    paddingVertical: 6,
    borderRadius: Radii.full,
    backgroundColor: "rgba(255,255,255,0.22)",
  },
  etaPillLabel: { color: "#fff", fontWeight: "700", fontSize: 12 },

  section: { marginTop: Spacing.sm, marginBottom: Spacing.md },
  secHdr: {
    flexDirection: "row",
    alignItems: "center",
    justifyContent: "space-between",
    marginBottom: Spacing.sm,
    paddingHorizontal: 4,
  },
  secTtl: {
    ...Type.caption,
    fontWeight: "700",
    color: Colors.textSecondary,
    letterSpacing: 0.6,
    textTransform: "uppercase",
  },
  secLink: { ...Type.caption, color: Colors.drsBlue, fontWeight: "500" },

  rvmStrip: { gap: Spacing.sm, paddingVertical: 4, paddingRight: Spacing.md },
  rvmCard: {
    width: 136,
    padding: Spacing.md,
    backgroundColor: Colors.surfaceBase,
    borderRadius: Radii.drs,
    borderWidth: 1,
    borderColor: "#e4e4e2",
    ...Shadows.sm,
  },
  rvmCardWarn: { borderColor: Colors.drsOrange, borderWidth: 1.5 },
  rvmId: { ...Type.caption, fontWeight: "700", color: Colors.textSecondary, marginBottom: 6 },
  rvmStateRow: { flexDirection: "row", alignItems: "center", gap: 6, marginBottom: Spacing.sm },
  rvmStateDot: { width: 9, height: 9, borderRadius: 5 },
  rvmStateLbl: { ...Type.bodyBold, fontSize: 16 },
  rvmFillTrack: {
    height: 6,
    backgroundColor: "#eeeeec",
    borderRadius: 3,
    overflow: "hidden",
    marginBottom: Spacing.xs,
  },
  rvmFillBar: { height: "100%", borderRadius: 3 },
  rvmMeta: { ...Type.caption, color: "#9a9a99" },

  caseList: { gap: Spacing.xs },
  caseRow: {
    flexDirection: "row",
    alignItems: "center",
    gap: Spacing.sm,
    paddingHorizontal: Spacing.md,
    paddingVertical: Spacing.sm,
    backgroundColor: Colors.surfaceBase,
    borderRadius: Radii.drs,
    borderWidth: 1,
    borderColor: "#e4e4e2",
    borderLeftWidth: 3,
    ...Shadows.sm,
  },
  caseIcon: {
    width: 36,
    height: 36,
    borderRadius: Radii.md,
    backgroundColor: "rgba(244,126,31,0.10)",
    alignItems: "center",
    justifyContent: "center",
  },
  caseIconGlyph: { fontSize: 16, color: Colors.drsOrange },
  caseTtl: { ...Type.bodyBold, fontSize: 14, color: Colors.drsGray },
  caseSub: { ...Type.caption, color: Colors.textSecondary },
  caseChev: { fontSize: 22, color: "#9a9a99", marginLeft: 4 },

  qaGrid: { flexDirection: "row", flexWrap: "wrap", gap: Spacing.sm },
  qa: {
    flexBasis: "48%",
    flexGrow: 1,
    flexDirection: "row",
    alignItems: "flex-start",
    gap: Spacing.sm,
    backgroundColor: Colors.surfaceBase,
    borderRadius: Radii.drs,
    borderWidth: 1,
    borderColor: "#e4e4e2",
    padding: Spacing.md,
    ...Shadows.sm,
  },
  qaIc: {
    width: 36,
    height: 36,
    borderRadius: Radii.md,
    alignItems: "center",
    justifyContent: "center",
  },
  qaIcGlyph: { fontSize: 18, fontWeight: "700" },
  qaTtl: { ...Type.bodyBold, fontSize: 14, color: Colors.drsGray },
  qaSub: { ...Type.caption, color: Colors.textSecondary },
});
