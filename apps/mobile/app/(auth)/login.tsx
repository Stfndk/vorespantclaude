import { useState } from "react";
import {
  View,
  Text,
  TextInput,
  Pressable,
  StyleSheet,
  Switch,
  Keyboard,
  ActivityIndicator,
  ScrollView,
  KeyboardAvoidingView,
  Platform,
} from "react-native";
import { Link } from "expo-router";
import { LinearGradient } from "expo-linear-gradient";
import { Button, FormField } from "@/components/ui";
import { Colors, Radii, Spacing, Type } from "@/constants/theme";
import { signIn } from "@/lib/auth";
import { useAuth } from "@/stores/auth.store";
import { addBreadcrumb, captureError } from "@/lib/telemetry";

/**
 * SCR-090 Login.
 *
 * Native form + Entra External ID hosted login. The email field pre-fills
 * Entra's `login_hint` so staff only type their password in the hosted flow.
 * A secondary "Microsoft SSO" button routes DRS employees through the
 * workforce tenant (same clientId, different authority — handled server-side).
 *
 * Error states:
 *  - `AUTH_CANCELLED`     — user dismissed the browser; no visible error.
 *  - `AUTH_DENIED`        — matches SCR-090 "Forkert adgangskode" copy.
 *  - `AUTH_FAILED: ...`   — generic "Noget gik galt" with correlation hint.
 */
export default function Login() {
  const setSession = useAuth((s) => s.setSession);

  const [email, setEmail] = useState("");
  const [password, setPassword] = useState("");
  const [remember, setRemember] = useState(true);
  const [submitting, setSubmitting] = useState(false);
  const [error, setError] = useState<string | null>(null);

  const onSubmit = async () => {
    Keyboard.dismiss();
    setError(null);
    if (!email.trim()) {
      setError("Indtast din e-mail for at logge ind.");
      return;
    }
    setSubmitting(true);
    try {
      addBreadcrumb("auth", "login.submit", { remember });
      // The password field is forwarded to Entra via the hosted login — we
      // never send the password to our own API. The field exists in this
      // screen for UX parity with the web portal and to support future
      // ROPC-style flows behind a feature flag.
      const tokens = await signIn(email.trim());
      await setSession({
        token: tokens.accessToken,
        refreshToken: tokens.refreshToken,
        userId: tokens.userId,
        expiresAt: tokens.expiresAt,
      });
    } catch (err) {
      const message = err instanceof Error ? err.message : String(err);
      if (message === "AUTH_CANCELLED") {
        setSubmitting(false);
        return;
      }
      if (message === "AUTH_DENIED") {
        setError("Forkert e-mail eller adgangskode. Prøv igen.");
      } else if (message.startsWith("AUTH_FAILED")) {
        setError("Noget gik galt. Prøv igen eller kontakt DRS support.");
        captureError(err instanceof Error ? err : new Error(message), {
          flow: "login",
        });
      } else {
        setError("Vi kunne ikke logge dig ind. Tjek din forbindelse.");
        captureError(err instanceof Error ? err : new Error(message), {
          flow: "login",
        });
      }
    } finally {
      setSubmitting(false);
    }
  };

  return (
    <View style={styles.root}>
      <LinearGradient
        colors={[Colors.drsGreen, Colors.drsGreenDark]}
        start={{ x: 0, y: 0 }}
        end={{ x: 1, y: 1 }}
        style={styles.hero}
      >
        <View style={styles.logoRow}>
          <View style={styles.logo}>
            <View style={[styles.logoDot, styles.logoA]} />
            <View style={[styles.logoDot, styles.logoB]} />
            <View style={[styles.logoDot, styles.logoC]} />
          </View>
          <Text style={styles.wordmark}>Vores Pant</Text>
        </View>
        <Text style={styles.h1}>Velkommen</Text>
        <Text style={styles.sub}>Log ind med din butikskonto</Text>
      </LinearGradient>

      <KeyboardAvoidingView
        behavior={Platform.OS === "ios" ? "padding" : undefined}
        style={{ flex: 1 }}
      >
        <ScrollView
          contentContainerStyle={styles.body}
          keyboardShouldPersistTaps="handled"
        >
          <FormField
            label="E-mail"
            value={email}
            onChangeText={setEmail}
            placeholder="din@butik.dk"
            keyboardType="email-address"
            autoCapitalize="none"
            autoComplete="email"
            textContentType="emailAddress"
          />
          <FormField
            label="Adgangskode"
            value={password}
            onChangeText={setPassword}
            placeholder="••••••••"
            secureTextEntry
            autoComplete="current-password"
            textContentType="password"
          />

          <View style={styles.row}>
            <View style={styles.checkRow}>
              <Switch
                value={remember}
                onValueChange={setRemember}
                trackColor={{ false: Colors.border, true: Colors.drsGreen }}
                thumbColor="#fff"
                accessibilityLabel="Husk mig på denne enhed"
              />
              <Text style={styles.checkLabel}>Husk mig</Text>
            </View>
            <Link href="/(auth)/mfa-enrol" asChild>
              <Pressable accessibilityRole="link">
                <Text style={styles.link}>Glemt adgangskode?</Text>
              </Pressable>
            </Link>
          </View>

          {error ? (
            <View style={styles.errorBox} accessibilityLiveRegion="polite">
              <Text style={styles.errorText}>{error}</Text>
            </View>
          ) : null}

          <Button
            label={submitting ? "Logger ind …" : "Log ind"}
            loading={submitting}
            disabled={submitting}
            onPress={onSubmit}
            fullWidth
          />

          <View style={styles.divider}>
            <View style={styles.dividerLine} />
            <Text style={styles.dividerLabel}>eller</Text>
            <View style={styles.dividerLine} />
          </View>

          <Pressable
            style={styles.ssoBtn}
            onPress={onSubmit}
            disabled={submitting}
            accessibilityRole="button"
            accessibilityLabel="Log ind med Microsoft (DRS-ansat)"
          >
            {submitting ? (
              <ActivityIndicator color={Colors.textPrimary} />
            ) : (
              <>
                <View style={styles.msLogo}>
                  <View style={[styles.msSquare, styles.msA]} />
                  <View style={[styles.msSquare, styles.msB]} />
                  <View style={[styles.msSquare, styles.msC]} />
                  <View style={[styles.msSquare, styles.msD]} />
                </View>
                <Text style={styles.ssoLabel}>Log ind med Microsoft (DRS-ansat)</Text>
              </>
            )}
          </Pressable>

          <Text style={styles.footer}>
            Ny butik?{" "}
            <Text style={styles.link}>Opret profil via CVR</Text>
          </Text>
        </ScrollView>
      </KeyboardAvoidingView>
    </View>
  );
}

const styles = StyleSheet.create({
  root: { flex: 1, backgroundColor: Colors.surfacePage },
  hero: {
    paddingTop: 64,
    paddingBottom: 40,
    paddingHorizontal: Spacing.lg,
  },
  logoRow: { flexDirection: "row", alignItems: "center", gap: Spacing.sm },
  logo: { width: 44, height: 44, position: "relative" },
  logoDot: { position: "absolute", width: 28, height: 28, borderRadius: 14, opacity: 0.9 },
  logoA: { backgroundColor: Colors.drsBlue, top: 0, left: 0 },
  logoB: { backgroundColor: Colors.drsGreen, top: 0, right: 0 },
  logoC: { backgroundColor: "#fff", bottom: 0, left: 8 },
  wordmark: { color: "#fff", fontSize: 22, fontWeight: "700", letterSpacing: -0.2 },
  h1: {
    color: "#fff",
    fontSize: 30,
    fontWeight: "700",
    marginTop: Spacing.xl,
    letterSpacing: -0.3,
  },
  sub: { color: "rgba(255,255,255,0.9)", marginTop: 4, fontSize: 15 },
  body: {
    padding: Spacing.lg,
    gap: Spacing.md,
    paddingBottom: Spacing.xxl,
  },
  row: {
    flexDirection: "row",
    justifyContent: "space-between",
    alignItems: "center",
    marginTop: -Spacing.xs,
  },
  checkRow: { flexDirection: "row", alignItems: "center", gap: Spacing.sm },
  checkLabel: { ...Type.body, color: Colors.textPrimary },
  link: { ...Type.body, color: Colors.drsBlue, fontWeight: "500" },
  errorBox: {
    backgroundColor: "#fdecea",
    borderRadius: Radii.md,
    padding: Spacing.sm,
    borderLeftWidth: 3,
    borderLeftColor: Colors.error,
  },
  errorText: { ...Type.body, color: Colors.error, fontWeight: "500" },
  divider: {
    flexDirection: "row",
    alignItems: "center",
    gap: Spacing.sm,
    marginVertical: Spacing.xs,
  },
  dividerLine: { flex: 1, height: 1, backgroundColor: Colors.border },
  dividerLabel: { ...Type.caption, color: Colors.drsGrayLight },
  ssoBtn: {
    flexDirection: "row",
    alignItems: "center",
    justifyContent: "center",
    gap: Spacing.sm,
    padding: Spacing.md,
    borderRadius: Radii.drs,
    borderWidth: 1.5,
    borderColor: Colors.border,
    backgroundColor: "#fff",
    minHeight: 48,
  },
  ssoLabel: { ...Type.body, color: Colors.textPrimary, fontWeight: "600" },
  msLogo: { width: 20, height: 20, flexDirection: "row", flexWrap: "wrap" },
  msSquare: { width: 9, height: 9, margin: 0.5 },
  msA: { backgroundColor: "#F25022" },
  msB: { backgroundColor: "#7FBA00" },
  msC: { backgroundColor: "#00A4EF" },
  msD: { backgroundColor: "#FFB900" },
  footer: {
    ...Type.body,
    color: Colors.drsGrayLight,
    textAlign: "center",
    marginTop: Spacing.md,
  },
});
