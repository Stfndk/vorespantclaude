import { useEffect, useRef } from "react";
import { Animated, StyleSheet } from "react-native";
import type { DimensionValue } from "react-native";
import { Colors, Radii } from "@/constants/theme";

export type SkeletonLoaderProps = {
  width?: DimensionValue;
  height?: DimensionValue;
  /** Rounded corners. Use `full` for circular skeletons (avatars). */
  radius?: keyof typeof Radii;
};

/**
 * Animated placeholder rectangle for async content. Pulses between two shades
 * of the surface-page colour so it never looks like a real disabled control.
 *
 * Use it above the fold while React Query resolves — every list and card in
 * the app should render a skeleton instead of an empty block on first paint.
 */
export function SkeletonLoader({
  width = "100%",
  height = 16,
  radius = "md",
}: SkeletonLoaderProps) {
  const pulse = useRef(new Animated.Value(0)).current;

  useEffect(() => {
    const loop = Animated.loop(
      Animated.sequence([
        Animated.timing(pulse, { toValue: 1, duration: 650, useNativeDriver: false }),
        Animated.timing(pulse, { toValue: 0, duration: 650, useNativeDriver: false }),
      ]),
    );
    loop.start();
    return () => loop.stop();
  }, [pulse]);

  const backgroundColor = pulse.interpolate({
    inputRange: [0, 1],
    outputRange: [Colors.surfacePage, Colors.border],
  });

  return (
    <Animated.View
      accessibilityElementsHidden
      importantForAccessibility="no"
      style={[
        styles.base,
        { width, height, borderRadius: Radii[radius], backgroundColor },
      ]}
    />
  );
}

const styles = StyleSheet.create({
  base: { overflow: "hidden" },
});
