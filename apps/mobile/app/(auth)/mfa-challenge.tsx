import { useEffect, useMemo, useRef, useState } from "react";
import {
  View,
  Text,
  TextInput,
  Pressable,
  StyleSheet,
  ScrollView,
} from "react-native";
import { useRouter } from "expo-router";
import { AppBar, Button } from "@/components/ui";
import { Colors, Radii, Spacing, Type } from "@/constants/theme";
import { api, ApiError } from "@/lib/api/client";
import { useAuth } from "@/stores/auth.store";
import {
  OTP_LENGTH,
  applyKey,
  emptyOtp,
  formatCountdown,
  isComplete,
  joinOtp,
} from "@/lib/auth/otp";
import { addBreadcrumb, captureError } from "@/lib/telemetry";

/**
 * SCR-092 MFA challenge.
 *
 * Reads the pending challenge from the auth store (populated by the enrol
 * screen or by a 403 `mfa_required` API response). Shows a 6-input OTP
 * with a countdown, resend button (disabled until countdown hits 30 s
 * remaining), and "use backup method" escape hatch.
 *
 * On success, `setSession` is called with the tokens returned by
 * `/api/v1/auth/mfa/verify` and the pending challenge is cleared.
 */
export default function MfaChallenge() {
  const router = useRouter();
  const challenge = useAuth((s) => s.pendingMfaChallenge);
  const setSession = useAuth((s) => s.setSession);
  const clearChallenge = useAuth((s) => s.setPendingMfaChallenge);

  const [slots, setSlots] = useState<string[]>(() => emptyOtp());
  const [submitting, setSubmitting] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const [now, setNow] = useState(() => Date.now());

  const inputs = useRef<Array<TextInput | null>>([]);

  useEffect(() => {
    const id = setInterval(() => setNow(Date.now()), 1000);
    return () => clearInterval(id);
  }, []);

  useEffect(() => {
    // If there is no active challenge the user got here directly — bounce.
    if (!challenge) {
      router.replace("/(auth)/login");
    }
  }, [challenge, router]);

  const remaining = useMemo(() => {
    if (!challenge) return 0;
    return Math.max(0, Math.floor((challenge.expiresAt - now) / 1000));
  }, [challenge, now]);

  const canResend = remaining <= 30 && remaining > 0;

  const onChangeAt = (index: number, input: string) => {
    setError(null);
    const { next, focus } = applyKey(slots, index, input);
    setSlots(next);
    const target = inputs.current[focus];
    if (target && focus !== index) {
      target.focus();
    }
  };

  const onSubmit = async () => {
    if (!challenge || !isComplete(slots)) return;
    setSubmitting(true);
    setError(null);
    try {
      const code = joinOtp(slots);
      addBreadcrumb("auth", "mfa.verify.submit");
      const res = await api<{
        accessToken: string;
        refreshToken: string;
        expiresAt: string;
        userId: string;
      }>("/api/v1/auth/mfa/verify", {
        method: "POST",
        headers: { "content-type": "application/json" },
        body: JSON.stringify({
          sessionId: challenge.sessionId,
          code,
        }),
      });
      await setSession({
        token: res.accessToken,
        refreshToken: res.refreshToken,
        userId: res.userId,
        expiresAt: Date.parse(res.expiresAt),
      });
      clearChallenge(null);
      router.replace("/(tabs)");
    } catch (err) {
      if (err instanceof ApiError && err.status === 422) {
        setError("Forkert kode. Tjek din authenticator-app og prøv igen.");
      } else if (err instanceof ApiError && err.status === 410) {
        setError("Koden er udløbet. Tryk på 'Send ny kode' for at få en ny.");
      } else {
        setError("Vi kunne ikke bekræfte koden. Prøv igen.");
        captureError(err instanceof Error ? err : new Error(String(err)), {
          flow: "mfa-verify",
        });
      }
      setSlots(emptyOtp());
      inputs.current[0]?.focus();
    } finally {
      setSubmitting(false);
    }
  };

  const onResend = async () => {
    if (!challenge || !canResend) return;
    setError(null);
    try {
      addBreadcrumb("auth", "mfa.resend");
      const res = await api<{ sessionId: string; expiresAt: string }>(
        "/api/v1/auth/mfa/resend",
        {
          method: "POST",
          headers: { "content-type": "application/json" },
          body: JSON.stringify({ sessionId: challenge.sessionId }),
        },
      );
      clearChallenge({
        sessionId: res.sessionId,
        method: challenge.method,
        expiresAt: Date.parse(res.expiresAt),
      });
      setSlots(emptyOtp());
    } catch (err) {
      setError("Kunne ikke sende ny kode. Prøv igen om et øjeblik.");
      captureError(err instanceof Error ? err : new Error(String(err)), {
        flow: "mfa-resend",
      });
    }
  };

  if (!challenge) return null;

  return (
    <View style={styles.root}>
      <AppBar title="Sikker log ind" onBack={() => router.back()} />
      <ScrollView contentContainerStyle={styles.body}>
        <View style={styles.iconWrap}>
          <Text style={styles.iconText}>🔒</Text>
        </View>
        <Text style={styles.h1}>Indtast 6-cifret kode</Text>
        <Text style={styles.lead}>
          {challenge.method === "authenticator"
            ? "Åbn din authenticator-app og indtast koden for Vores Pant."
            : challenge.method === "sms"
              ? "Vi har sendt koden som SMS til din registrerede mobil."
              : "Vi har sendt koden til din registrerede e-mail."}
        </Text>

        <View style={styles.otpRow} accessibilityLabel="Engangskode">
          {slots.map((value, i) => (
            <TextInput
              key={i}
              ref={(r) => {
                inputs.current[i] = r;
              }}
              style={[
                styles.otpBox,
                value ? styles.otpBoxFilled : null,
                error ? styles.otpBoxError : null,
              ]}
              value={value}
              onChangeText={(text) => onChangeAt(i, text)}
              onKeyPress={(e) => {
                if (e.nativeEvent.key === "Backspace" && !value && i > 0) {
                  inputs.current[i - 1]?.focus();
                }
              }}
              keyboardType="number-pad"
              maxLength={1}
              autoComplete={i === 0 ? "sms-otp" : "off"}
              textContentType="oneTimeCode"
              returnKeyType="done"
              accessibilityLabel={`Ciffer ${i + 1} af ${OTP_LENGTH}`}
              autoFocus={i === 0}
            />
          ))}
        </View>

        <View style={styles.timerRow}>
          {remaining > 0 ? (
            <Text style={styles.timer}>
              Koden udløber om <Text style={styles.timerEmph}>{formatCountdown(remaining)}</Text>
            </Text>
          ) : (
            <Text style={[styles.timer, { color: Colors.error }]}>
              Koden er udløbet.
            </Text>
          )}
          <Pressable
            disabled={!canResend}
            onPress={onResend}
            accessibilityRole="button"
            accessibilityState={{ disabled: !canResend }}
            style={styles.resend}
          >
            <Text
              style={[
                styles.resendLabel,
                !canResend && { opacity: 0.5 },
              ]}
            >
              Send ny kode
            </Text>
          </Pressable>
        </View>

        {error ? (
          <View style={styles.errorBox} accessibilityLiveRegion="polite">
            <Text style={styles.errorText}>{error}</Text>
          </View>
        ) : null}
      </ScrollView>

      <View style={styles.foot}>
        <Button
          label="Bekræft"
          loading={submitting}
          disabled={submitting || !isComplete(slots)}
          onPress={onSubmit}
          fullWidth
        />
        <Pressable
          onPress={() => router.push("/(auth)/mfa-enrol")}
          accessibilityRole="button"
          style={styles.alt}
        >
          <Text style={styles.altLabel}>Brug backup-metode i stedet</Text>
        </Pressable>
      </View>
    </View>
  );
}

const styles = StyleSheet.create({
  root: { flex: 1, backgroundColor: Colors.surfacePage },
  body: {
    padding: Spacing.lg,
    alignItems: "center",
    gap: Spacing.md,
    paddingBottom: Spacing.xxl,
  },
  iconWrap: {
    width: 88,
    height: 88,
    borderRadius: 44,
    backgroundColor: Colors.drsGreenDark,
    alignItems: "center",
    justifyContent: "center",
    marginTop: Spacing.md,
  },
  iconText: { fontSize: 40 },
  h1: {
    ...Type.title,
    fontSize: 24,
    color: Colors.textPrimary,
    textAlign: "center",
  },
  lead: {
    ...Type.body,
    color: Colors.textSecondary,
    textAlign: "center",
    maxWidth: 300,
  },
  otpRow: {
    flexDirection: "row",
    gap: Spacing.xs,
    marginTop: Spacing.md,
  },
  otpBox: {
    width: 48,
    height: 60,
    textAlign: "center",
    fontSize: 24,
    fontWeight: "700",
    color: Colors.textPrimary,
    backgroundColor: Colors.surfaceBase,
    borderWidth: 1.5,
    borderColor: Colors.border,
    borderRadius: Radii.drs,
  },
  otpBoxFilled: { borderColor: Colors.drsGreen, backgroundColor: "#f4faee" },
  otpBoxError: { borderColor: Colors.error, backgroundColor: "#fdecea" },
  timerRow: { alignItems: "center", gap: 4, marginTop: Spacing.md },
  timer: { ...Type.body, color: Colors.textSecondary },
  timerEmph: { color: Colors.drsGreenDark, fontWeight: "700" },
  resend: { paddingVertical: 4 },
  resendLabel: { ...Type.body, color: Colors.drsBlue, fontWeight: "500" },
  errorBox: {
    alignSelf: "stretch",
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
  alt: { alignItems: "center", paddingVertical: Spacing.xs },
  altLabel: { ...Type.body, color: Colors.drsBlue, fontWeight: "500" },
});
