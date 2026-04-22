import { useLocalSearchParams } from "expo-router";
import { View, Text, StyleSheet } from "react-native";
import { Colors, Spacing, Type } from "@/constants/theme";

/**
 * Dev-only deep-link target. Used by the TASK-001 acceptance criterion
 * "Deep link `vorespant://test/<slug>` resolves to a test route". Safe to
 * ship — the route renders nothing privileged.
 */
export default function TestDeepLink() {
  const { slug } = useLocalSearchParams<{ slug: string }>();
  return (
    <View style={styles.root}>
      <Text style={styles.title}>Deep link OK</Text>
      <Text style={styles.sub}>slug: {slug ?? "(none)"}</Text>
    </View>
  );
}

const styles = StyleSheet.create({
  root: {
    flex: 1,
    padding: Spacing.xl,
    backgroundColor: Colors.surfacePage,
    justifyContent: "center",
    alignItems: "center",
  },
  title: { ...Type.display, color: Colors.drsGreenDark, marginBottom: Spacing.sm },
  sub: { ...Type.body, color: Colors.textPrimary },
});
