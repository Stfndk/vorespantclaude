/**
 * In-app toast shown when a push notification lands while the app is in
 * the foreground (COMP-001 TASK-006, step 4).
 *
 * The OS banner is already suppressed-to-in-app by the notification handler
 * in `push-client.ts` (we return `shouldShowAlert: true`). This component
 * is a lightweight, non-blocking secondary surface that fades in at the
 * top of the viewport, auto-dismisses after 4 s, and navigates on tap.
 *
 * We deliberately don't stack toasts — if another push arrives before the
 * current toast has cleared, the new one replaces it. Users who need the
 * full list open the Notifications inbox (SCR-100).
 */

import { useEffect, useRef } from "react";
import {
  Animated,
  Easing,
  Pressable,
  StyleSheet,
  Text,
  View,
} from "react-native";
import { SafeAreaView } from "react-native-safe-area-context";
import { MaterialCommunityIcons } from "@expo/vector-icons";
import { Colors, Radii, Shadows, Spacing, Type } from "@/constants/theme";
import { navigateToDeepLink } from "./deep-link";

export interface ToastPayload {
  readonly id: string;
  readonly title: string;
  readonly body: string;
  readonly deepLink: string | null;
  readonly severity: "info" | "warning" | "critical";
}

interface PushToastProps {
  readonly payload: ToastPayload | null;
  readonly onDismiss: () => void;
}

const DISMISS_MS = 4000;

/**
 * Render the active toast (or nothing). Re-mounts its animation whenever
 * `payload.id` changes so replaced toasts feel instant rather than stacked.
 */
export default function PushToast({ payload, onDismiss }: PushToastProps) {
  const opacity = useRef(new Animated.Value(0)).current;
  const translate = useRef(new Animated.Value(-40)).current;

  useEffect(() => {
    if (!payload) return;
    // Fade + slide in.
    Animated.parallel([
      Animated.timing(opacity, {
        toValue: 1,
        duration: 180,
        easing: Easing.out(Easing.ease),
        useNativeDriver: true,
      }),
      Animated.timing(translate, {
        toValue: 0,
        duration: 220,
        easing: Easing.out(Easing.cubic),
        useNativeDriver: true,
      }),
    ]).start();

    const timer = setTimeout(() => {
      Animated.parallel([
        Animated.timing(opacity, {
          toValue: 0,
          duration: 180,
          useNativeDriver: true,
        }),
        Animated.timing(translate, {
          toValue: -40,
          duration: 180,
          useNativeDriver: true,
        }),
      ]).start(() => onDismiss());
    }, DISMISS_MS);

    return () => clearTimeout(timer);
  }, [payload, opacity, translate, onDismiss]);

  if (!payload) return null;

  const tone = toneFor(payload.severity);

  return (
    <SafeAreaView
      pointerEvents="box-none"
      style={styles.wrap}
      edges={["top"]}
    >
      <Animated.View
        style={[
          styles.toast,
          {
            opacity,
            transform: [{ translateY: translate }],
            borderLeftColor: tone.border,
          },
        ]}
      >
        <Pressable
          onPress={() => {
            if (payload.deepLink) navigateToDeepLink(payload.deepLink);
            onDismiss();
          }}
          style={styles.inner}
          accessibilityRole="button"
          accessibilityLabel={`${payload.title}. ${payload.body}`}
        >
          <View style={[styles.iconBubble, { backgroundColor: tone.bg }]}>
            <MaterialCommunityIcons
              name={tone.icon}
              size={18}
              color={tone.fg}
            />
          </View>
          <View style={{ flex: 1 }}>
            <Text style={styles.title} numberOfLines={1}>
              {payload.title}
            </Text>
            <Text style={styles.body} numberOfLines={2}>
              {payload.body}
            </Text>
          </View>
        </Pressable>
      </Animated.View>
    </SafeAreaView>
  );
}

function toneFor(severity: ToastPayload["severity"]): {
  icon: React.ComponentProps<typeof MaterialCommunityIcons>["name"];
  fg: string;
  bg: string;
  border: string;
} {
  if (severity === "critical") {
    return { icon: "alert-circle", fg: Colors.error, bg: "#fce4e0", border: Colors.error };
  }
  if (severity === "warning") {
    return { icon: "alert-outline", fg: Colors.drsOrange, bg: "#fdeddd", border: Colors.drsOrange };
  }
  return { icon: "bell", fg: Colors.drsGreenDark, bg: "#eaf5d6", border: Colors.drsGreenDark };
}

const styles = StyleSheet.create({
  wrap: {
    position: "absolute",
    top: 0,
    left: 0,
    right: 0,
    paddingHorizontal: Spacing.md,
    paddingTop: Spacing.xs,
    zIndex: 9999,
  },
  toast: {
    backgroundColor: Colors.surfaceBase,
    borderRadius: Radii.drs,
    borderLeftWidth: 4,
    ...Shadows.md,
  },
  inner: {
    flexDirection: "row",
    alignItems: "center",
    padding: Spacing.sm,
    gap: Spacing.sm,
  },
  iconBubble: {
    width: 32,
    height: 32,
    borderRadius: 16,
    alignItems: "center",
    justifyContent: "center",
  },
  title: { ...Type.bodyBold, fontSize: 14, color: Colors.drsGray },
  body: { ...Type.caption, fontSize: 12, color: Colors.textSecondary, marginTop: 2 },
});
