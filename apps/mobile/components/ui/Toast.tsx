import { createContext, useCallback, useContext, useEffect, useMemo, useRef, useState } from "react";
import { Animated, StyleSheet, Text, View } from "react-native";
import { Colors, Radii, Spacing, Type } from "@/constants/theme";

export type ToastTone = "info" | "success" | "warning" | "danger";

export type Toast = {
  id: string;
  message: string;
  tone: ToastTone;
  /** Dismiss automatically after this many ms. Default 3000. */
  duration?: number;
};

export type ToastContextValue = {
  show: (toast: Omit<Toast, "id">) => void;
};

const ToastContext = createContext<ToastContextValue | null>(null);

/**
 * Toast provider. Wrap above the app tree to enable inline, non-blocking
 * notifications. Toasts stack at the bottom and auto-dismiss after their
 * configured duration.
 */
export function ToastProvider({ children }: { children: React.ReactNode }) {
  const [toasts, setToasts] = useState<Toast[]>([]);
  const show = useCallback((t: Omit<Toast, "id">) => {
    const id = `${Date.now()}-${Math.random().toString(36).slice(2, 8)}`;
    setToasts((prev) => [...prev, { ...t, id }]);
    const duration = t.duration ?? 3000;
    setTimeout(() => {
      setToasts((prev) => prev.filter((x) => x.id !== id));
    }, duration);
  }, []);
  const value = useMemo(() => ({ show }), [show]);
  return (
    <ToastContext.Provider value={value}>
      {children}
      <View pointerEvents="none" style={styles.host} accessibilityLiveRegion="polite">
        {toasts.map((t) => (
          <ToastCard key={t.id} toast={t} />
        ))}
      </View>
    </ToastContext.Provider>
  );
}

/**
 * Imperative toast API. Call from event handlers — `useToast().show({ … })`.
 *
 * @throws If invoked outside a {@link ToastProvider}.
 */
export function useToast(): ToastContextValue {
  const ctx = useContext(ToastContext);
  if (!ctx) {
    throw new Error("useToast must be used inside a ToastProvider");
  }
  return ctx;
}

function ToastCard({ toast }: { toast: Toast }) {
  const opacity = useRef(new Animated.Value(0)).current;
  useEffect(() => {
    Animated.timing(opacity, { toValue: 1, duration: 150, useNativeDriver: true }).start();
  }, [opacity]);

  const palette = TONE[toast.tone];
  return (
    <Animated.View style={[styles.card, { backgroundColor: palette.bg, opacity }]}>
      <Text style={[styles.message, { color: palette.fg }]}>{toast.message}</Text>
    </Animated.View>
  );
}

const TONE: Record<ToastTone, { bg: string; fg: string }> = {
  info: { bg: Colors.drsBlue, fg: Colors.textOnBrand },
  success: { bg: Colors.drsGreenDark, fg: Colors.textOnBrand },
  warning: { bg: Colors.drsOrange, fg: "#1a1a1a" },
  danger: { bg: Colors.error, fg: Colors.textOnBrand },
};

const styles = StyleSheet.create({
  host: {
    position: "absolute",
    left: 0,
    right: 0,
    bottom: Spacing.xl,
    alignItems: "center",
    gap: Spacing.sm,
  },
  card: {
    marginHorizontal: Spacing.lg,
    paddingVertical: Spacing.md,
    paddingHorizontal: Spacing.lg,
    borderRadius: Radii.drs,
    minWidth: 240,
    maxWidth: "90%",
  },
  message: { ...Type.body, textAlign: "center" },
});
