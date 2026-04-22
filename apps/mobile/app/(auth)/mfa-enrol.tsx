import { useState } from "react";
import {
  View,
  Text,
  Pressable,
  StyleSheet,
  ScrollView,
} from "react-native";
import { useRouter } from "expo-router";
import { Button, AppBar } from "@/components/ui";
import { Colors, Radii, Spacing, Type } from "@/constants/theme";
import { api, ApiError } from "@/lib/api/client";
import { useAuth } from "@/stores/auth.store";
import { addBreadcrumb, captureError } from "@/lib/telemetry";

type MfaMethod = "authenticator" | "sms" | "email";

const METHOD_COPY: Record<
  MfaMethod,
  { title: string; subtitle: string; icon: string; cta: string }
> = {
  authenticator: {
    title: "Authenticator-app",
    subtitle: "Microsoft / Google Authenticator · anbefalet",
    icon: "📱",
    cta: "Fortsæt med Authenticator",
  },
  sms: {
    title: "SMS til din mobil",
    subtitle: "Kode sendes til det nummer vi har på din konto",
    icon: "💬",
    cta: "Fortsæt med SMS",
  },
  email: {
    title: "E-mail til butiks-mail",
    subtitle: "Kode sendes til din registrerede butiksadresse",
    icon: "✉️",
    cta: "Fortsæt med e-mail",
  },
};

/**
 * SCR-091 MFA enrol.
 *
 * Post-login screen where first-time users pick a second-factor method.
 * Submits to `/api/v1/auth/mfa/enrol` which returns a challenge — we route
 * onwards to SCR-092 passing the sessionId so the challenge screen can
 * display the OTP timer correctly.
 */
export default function MfaEnrol() {
  const router = useRouter();
  const setPendingMfaChallenge = useAuth((s) => s.setPendingMfaChallenge);
  const setMfaEnrolled = useAuth((s) => s.setMfaEnrolled);

  const [selected, setSelected] = useState<MfaMethod>("authenticator");
  const [submitting, setSubmitting] = useState(false);
  const [error, setError] = useState<string | null>(null);

  const onContinue = async () => {
    setError(null);
    setSubmitting(true);
    addBreadcrumb("auth", "mfa.enrol.submit", { method: selected });
    try {
      const res = await api<{
        sessionId: string;
        expiresAt: string; // ISO
      }>("/api/v1/auth/mfa/enrol", {
        method: "POST",
        headers: { "content-type": "application/json" },
        body: JSON.stringify({ method: selected }),
      });
      setPendingMfaChallenge({
        sessionId: res.sessionId,
        method: selected,
        expiresAt: Date.parse(res.expiresAt),
      });
      await setMfaEnrolled(true);
      router.push("/(auth)/mfa-challenge");
    } catch (err) {
      const msg =
        err instanceof ApiError && err.detail
          ? err.detail
          : "Vi kunne ikke starte to-faktor. Prøv igen.";
      setError(msg);
      captureError(err instanceof Error ? err : new Error(String(err)), {
        flow: "mfa-enrol",
        method: selected,
      });
    } finally {
      setSubmitting(false);
    }
  };

  const onSkip = () => {
    addBreadcrumb("auth", "mfa.enrol.skipped");
    router.replace("/(tabs)");
  };

  return (
    <View style={styles.root}>
      <AppBar
        title="Sikkerhed"
        subtitle="Trin 1 af 2"
        onBack={() => router.back()}
      />
      <ScrollView contentContainerStyle={styles.body}>
        <Text style={styles.h1}>
          Beskyt din konto med{" "}
          <Text style={styles.emph}>to-faktor</Text>
        </Text>
        <Text style={styles.lead}>
          Vælg hvordan du vil modtage en engangskode når du logger ind fra et
          nyt sted.
        </Text>

        <View
          style={styles.options}
          accessibilityRole="radiogroup"
          accessibilityLabel="Vælg to-faktor metode"
        >
          {(Object.keys(METHOD_COPY) as MfaMethod[]).map((method) => (
            <MethodRow
              key={method}
              method={method}
              selected={selected === method}
              onSelect={() => setSelected(method)}
            />
          ))}
        </View>

        {error ? (
          <View style={styles.errorBox} accessibilityLiveRegion="polite">
            <Text style={styles.errorText}>{error}</Text>
          </View>
        ) : null}
      </ScrollView>

      <View style={styles.foot}>
        <Button
          label={METHOD_COPY[selected].cta}
          loading={submitting}
          disabled={submitting}
          onPress={onContinue}
          fullWidth
        />
        <Pressable onPress={onSkip} accessibilityRole="button" style={styles.skip}>
          <Text style={styles.skipLabel}>Spring over (ikke anbefalet)</Text>
        </Pressable>
      </View>
    </View>
  );
}

function MethodRow({
  method,
  selected,
  onSelect,
}: {
  method: MfaMethod;
  selected: boolean;
  onSelect: () => void;
}) {
  const copy = METHOD_COPY[method];
  return (
    <Pressable
      onPress={onSelect}
      accessibilityRole="radio"
      accessibilityState={{ selected }}
      accessibilityLabel={`${copy.title}. ${copy.subtitle}`}
      style={({ pressed }) => [
        styles.opt,
        selected && styles.optActive,
        pressed && { opacity: 0.85 },
      ]}
    >
      <View style={[styles.optIcon, selected && styles.optIconActive]}>
        <Text style={styles.optIconText}>{copy.icon}</Text>
      </View>
      <View style={styles.optBody}>
        <Text style={styles.optTitle}>{copy.title}</Text>
        <Text style={styles.optSub}>{copy.subtitle}</Text>
      </View>
      <View
        style={[styles.chk, selected && styles.chkActive]}
        accessibilityElementsHidden
        importantForAccessibility="no"
      />
    </Pressable>
  );
}

const styles = StyleSheet.create({
  root: { flex: 1, backgroundColor: Colors.surfacePage },
  body: { padding: Spacing.lg, paddingBottom: Spacing.xxl, gap: Spacing.md },
  h1: { ...Type.title, fontSize: 26, lineHeight: 32, color: Colors.textPrimary },
  emph: { color: Colors.drsGreenDark, fontWeight: "700" },
  lead: { ...Type.body, color: Colors.textSecondary, marginTop: 4 },
  options: { gap: Spacing.sm, marginTop: Spacing.lg },
  opt: {
    flexDirection: "row",
    alignItems: "center",
    gap: Spacing.sm,
    backgroundColor: Colors.surfaceBase,
    borderWidth: 1.5,
    borderColor: Colors.border,
    borderRadius: Radii.drs,
    padding: Spacing.md,
  },
  optActive: { borderColor: Colors.drsGreen, backgroundColor: "#f4faee" },
  optIcon: {
    width: 48,
    height: 48,
    borderRadius: Radii.drs,
    backgroundColor: "#f4faee",
    alignItems: "center",
    justifyContent: "center",
  },
  optIconActive: { backgroundColor: Colors.drsGreen },
  optIconText: { fontSize: 22 },
  optBody: { flex: 1 },
  optTitle: { ...Type.bodyBold, color: Colors.textPrimary, fontSize: 15 },
  optSub: { ...Type.caption, color: Colors.textSecondary, marginTop: 2 },
  chk: {
    width: 22,
    height: 22,
    borderRadius: 11,
    borderWidth: 2,
    borderColor: Colors.border,
  },
  chkActive: { borderColor: Colors.drsGreen, backgroundColor: Colors.drsGreen },
  errorBox: {
    backgroundColor: "#fdecea",
    borderRadius: Radii.md,
    padding: Spacing.sm,
    borderLeftWidth: 3,
    borderLeftColor: Colors.error,
  },
  errorText: { ...Type.body, color: Colors.error, fontWeight: "500" },
  foot: {
    padding: Spacing.lg,
    borderTopWidth: 1,
    borderTopColor: Colors.border,
    backgroundColor: Colors.surfaceBase,
    gap: Spacing.sm,
  },
  skip: { alignItems: "center", paddingVertical: Spacing.xs },
  skipLabel: { ...Type.caption, color: Colors.drsGrayLight },
});
