import { useEffect, useRef } from "react";
import {
  Animated,
  Easing,
  StyleSheet,
  Text,
  View,
  AccessibilityInfo,
} from "react-native";
import Constants from "expo-constants";
import { LinearGradient } from "expo-linear-gradient";
import { Colors, Type } from "@/constants/theme";

/**
 * SCR-001 Splash.
 *
 * Rendered while the auth store hydrates on cold start, and as the transition
 * frame during sign-in. Matches `UI/designs/SCR-001-splash.html`:
 *   - green gradient (drsGreen → drsGreenDark)
 *   - DRS three-circle logo
 *   - wordmark + payoff
 *   - indeterminate spinner
 *
 * The spinner animation respects `AccessibilityInfo.isReduceMotionEnabled()`.
 */
export default function Splash() {
  return <SplashView />;
}

/**
 * Standalone component so the root layout can render the same visual splash
 * in overlay mode while awaiting hydration (before router is mounted).
 */
export function SplashView({ label = "Indlæser" }: { label?: string }) {
  const spin = useRef(new Animated.Value(0)).current;
  const reduceMotion = useRef(false);

  useEffect(() => {
    let isMounted = true;
    void AccessibilityInfo.isReduceMotionEnabled().then((v) => {
      if (!isMounted) return;
      reduceMotion.current = v;
      if (v) return;
      Animated.loop(
        Animated.timing(spin, {
          toValue: 1,
          duration: 900,
          easing: Easing.linear,
          useNativeDriver: true,
        }),
      ).start();
    });
    return () => {
      isMounted = false;
    };
  }, [spin]);

  const rotate = spin.interpolate({
    inputRange: [0, 1],
    outputRange: ["0deg", "360deg"],
  });

  const version =
    Constants.expoConfig?.version ?? Constants.expoConfig?.runtimeVersion ?? "1.0";

  return (
    <View
      style={styles.root}
      accessible
      accessibilityRole="image"
      accessibilityLabel={`Vores Pant — ${label}`}
    >
      <LinearGradient
        colors={[Colors.drsGreen, Colors.drsGreenDark]}
        start={{ x: 0, y: 0 }}
        end={{ x: 1, y: 1 }}
        style={StyleSheet.absoluteFill}
      />
      <View style={styles.blobA} />
      <View style={styles.blobB} />

      <View style={styles.center}>
        <Logo />
        <Text style={styles.wordmark}>Vores Pant</Text>
        <Text style={styles.payoff}>DET HELE VÆRD</Text>
      </View>

      <View style={styles.bottom}>
        <Animated.View
          style={[styles.spinner, { transform: [{ rotate }] }]}
          accessibilityElementsHidden
          importantForAccessibility="no"
        />
        <Text style={styles.version}>v{version} · Dansk Retursystem</Text>
      </View>
    </View>
  );
}

/** DRS three-overlapping-circles mark with screen-blend. */
function Logo() {
  return (
    <View style={logo.wrap} accessibilityElementsHidden importantForAccessibility="no">
      <View style={[logo.dot, logo.a]} />
      <View style={[logo.dot, logo.b]} />
      <View style={[logo.dot, logo.c]} />
    </View>
  );
}

const styles = StyleSheet.create({
  root: {
    flex: 1,
    justifyContent: "space-between",
    alignItems: "center",
    paddingTop: 120,
    paddingBottom: 60,
    overflow: "hidden",
  },
  center: { alignItems: "center", gap: 16 },
  wordmark: {
    ...Type.display,
    color: "#fff",
    fontSize: 36,
    lineHeight: 40,
    fontWeight: "700",
    letterSpacing: -0.5,
  },
  payoff: {
    ...Type.caption,
    color: "rgba(255,255,255,0.9)",
    letterSpacing: 3,
    fontWeight: "500",
  },
  bottom: { alignItems: "center", gap: 14 },
  spinner: {
    width: 28,
    height: 28,
    borderRadius: 14,
    borderWidth: 3,
    borderColor: "rgba(255,255,255,0.3)",
    borderTopColor: "#fff",
  },
  version: {
    ...Type.caption,
    color: "rgba(255,255,255,0.7)",
    letterSpacing: 0.5,
  },
  blobA: {
    position: "absolute",
    top: -120,
    right: -140,
    width: 420,
    height: 420,
    borderRadius: 210,
    backgroundColor: Colors.drsBlue,
    opacity: 0.25,
  },
  blobB: {
    position: "absolute",
    bottom: -80,
    left: -100,
    width: 320,
    height: 320,
    borderRadius: 160,
    backgroundColor: "#fff",
    opacity: 0.15,
  },
});

const logo = StyleSheet.create({
  wrap: { width: 108, height: 108, position: "relative" },
  dot: { position: "absolute", width: 72, height: 72, borderRadius: 36 },
  a: { backgroundColor: Colors.drsBlue, top: 0, left: 0, opacity: 0.85 },
  b: { backgroundColor: Colors.drsGreen, top: 0, right: 0, opacity: 0.85 },
  c: { backgroundColor: "#fff", bottom: 0, left: 18, opacity: 0.9 },
});
