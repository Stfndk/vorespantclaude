import { Stack, useRouter, useSegments } from "expo-router";
import { useCallback, useEffect, useRef, useState } from "react";
import { AppState, type AppStateStatus } from "react-native";
import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { SafeAreaProvider } from "react-native-safe-area-context";
import { StatusBar } from "expo-status-bar";
import * as SplashScreen from "expo-splash-screen";
import { useAuth } from "@/stores/auth.store";
import { initTelemetry, wrapWithTelemetry } from "@/lib/telemetry";
import { BIOMETRIC_GRACE_MS, requireBiometric } from "@/lib/auth";
import { useForceUpgrade } from "@/hooks/use-force-upgrade";
import { usePushBootstrap } from "@/lib/notifications/use-push-bootstrap";
import PushToast, { type ToastPayload } from "@/lib/notifications/PushToast";
import { extractDeepLink } from "@/lib/notifications/deep-link";
import UpgradeRequiredScreen from "./upgrade-required";
import { SplashView } from "./splash";

// Prevent the native splash screen from auto-hiding — we dismiss it manually
// once the in-JS splash has faded in.
void SplashScreen.preventAutoHideAsync();

initTelemetry();

const queryClient = new QueryClient({
  defaultOptions: {
    queries: {
      retry: 2,
      staleTime: 30_000,
      gcTime: 5 * 60 * 1000,
      refetchOnWindowFocus: true,
    },
  },
});

/**
 * Root layout.
 *
 * Responsibilities:
 * - Initialise Sentry before any navigation so crashes in the boot path are captured.
 * - Hydrate the auth store exactly once on cold start.
 * - Render the in-JS splash (SCR-001) while hydrating to hide the gap between
 *   the native splash and the first React render.
 * - Route:
 *     no token             → `/(auth)/login`
 *     pending MFA           → `/(auth)/mfa-challenge`
 *     token + hydrated     → `/(tabs)`
 * - Enforce biometric re-prompt on resume after {@link BIOMETRIC_GRACE_MS}.
 *
 * @remarks
 * The layout is wrapped with {@link Sentry.wrap} via `wrapWithTelemetry` so that
 * uncaught render errors surface in Sentry's native error boundary.
 */
function RootLayout() {
  const hydrate = useAuth((s) => s.hydrate);
  const hydrated = useAuth((s) => s.hydrated);
  const token = useAuth((s) => s.token);
  const pendingMfa = useAuth((s) => s.pendingMfaChallenge);
  const biometricEnabled = useAuth((s) => s.biometricEnabled);
  const markBackgrounded = useAuth((s) => s.markBackgrounded);
  const clearBackgrounded = useAuth((s) => s.clearBackgrounded);
  const backgroundedAt = useAuth((s) => s.backgroundedAt);

  const segments = useSegments();
  const router = useRouter();

  // Biometric lock state — true means the user must pass a biometric prompt
  // before seeing protected screens again.
  const [locked, setLocked] = useState(false);
  const checkingBiometric = useRef(false);

  // Force-upgrade verdict is fetched once on cold start. Failing open keeps
  // the user unblocked when the version-check endpoint is down — see
  // `useForceUpgrade` for the exact semantics.
  const upgrade = useForceUpgrade();

  // Lightweight foreground push toast. `setToast(null)` clears it; every new
  // push replaces the previous one rather than stacking.
  const [toast, setToast] = useState<ToastPayload | null>(null);
  const onForegroundPush = useCallback(
    (notification: {
      request: { identifier: string; content: { title: string | null; body: string | null; data: Record<string, unknown> } };
    }) => {
      const data = notification.request.content.data ?? {};
      const severity =
        typeof data["severity"] === "string" &&
        ["info", "warning", "critical"].includes(data["severity"] as string)
          ? (data["severity"] as ToastPayload["severity"])
          : "info";
      setToast({
        id: notification.request.identifier,
        title: notification.request.content.title ?? "Ny besked",
        body: notification.request.content.body ?? "",
        deepLink: extractDeepLink(data),
        severity,
      });
    },
    [],
  );

  // Only bootstrap push once the user is signed in — we don't want to ask
  // for notification permissions on the login screen.
  usePushBootstrap({
    enabled: hydrated && !!token && !pendingMfa,
    onForegroundPush,
  });

  useEffect(() => {
    void hydrate();
  }, [hydrate]);

  useEffect(() => {
    if (hydrated) {
      void SplashScreen.hideAsync();
    }
  }, [hydrated]);

  // Track foreground/background transitions to drive the biometric lock.
  useEffect(() => {
    const sub = AppState.addEventListener("change", (next: AppStateStatus) => {
      if (next === "background" || next === "inactive") {
        markBackgrounded();
      } else if (next === "active") {
        const bg = useAuth.getState().backgroundedAt;
        if (bg && Date.now() - bg > BIOMETRIC_GRACE_MS && useAuth.getState().biometricEnabled) {
          setLocked(true);
        }
        clearBackgrounded();
      }
    });
    return () => sub.remove();
  }, [markBackgrounded, clearBackgrounded]);

  // Prompt for biometrics when the lock is armed.
  useEffect(() => {
    if (!locked || checkingBiometric.current) return;
    checkingBiometric.current = true;
    void requireBiometric("Lås Vores Pant op").then((result) => {
      checkingBiometric.current = false;
      if (result.ok) {
        setLocked(false);
      } else if (result.reason === "cancelled" || result.reason === "failed") {
        // Force a full sign-out on failure — safer than leaving the lock up.
        void useAuth.getState().clear();
        setLocked(false);
      } else {
        // Device no longer has biometrics enrolled — drop the flag and carry on.
        void useAuth.getState().setBiometricEnabled(false);
        setLocked(false);
      }
    });
  }, [locked]);

  // Navigation guard.
  useEffect(() => {
    if (!hydrated) return;
    const inAuthGroup = segments[0] === "(auth)";
    if (pendingMfa && segments[1] !== "mfa-challenge") {
      router.replace("/(auth)/mfa-challenge");
      return;
    }
    if (!token && !inAuthGroup) {
      router.replace("/(auth)/login");
    } else if (token && inAuthGroup && !pendingMfa) {
      router.replace("/(tabs)");
    }
  }, [token, segments, router, hydrated, pendingMfa]);

  // Compose the rendered tree: splash → upgrade gate → biometric lock → app.
  const verdict = upgrade.verdict;
  const showUpgradeGate = verdict?.status === "required";

  return (
    <SafeAreaProvider>
      <QueryClientProvider client={queryClient}>
        <StatusBar style={hydrated && token && !locked && !showUpgradeGate ? "auto" : "light"} />
        {!hydrated || upgrade.isChecking ? (
          <SplashView label="Indlæser" />
        ) : showUpgradeGate && verdict ? (
          <UpgradeRequiredScreen
            currentVersion={verdict.currentVersion}
            minimumVersion={verdict.minimumVersion}
            storeUrl={verdict.storeUrl}
          />
        ) : locked && biometricEnabled ? (
          <SplashView label="Låst" />
        ) : (
          <>
            <Stack screenOptions={{ headerShown: false }} />
            <PushToast payload={toast} onDismiss={() => setToast(null)} />
          </>
        )}
      </QueryClientProvider>
    </SafeAreaProvider>
  );
}

export default wrapWithTelemetry(RootLayout);
