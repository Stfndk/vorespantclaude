import { View, Text, Pressable, StyleSheet } from "react-native";
import { SafeAreaView } from "react-native-safe-area-context";
import { Colors, Spacing, Type } from "@/constants/theme";

export type AppBarProps = {
  title: string;
  subtitle?: string;
  /** Optional back button handler — omits the button when undefined. */
  onBack?: () => void;
  /** Optional right-side slot (e.g. a notifications icon). */
  actions?: React.ReactNode;
};

/**
 * Top app-bar used on detail screens. Matches the web portal's `PageHeader`
 * rhythm (title + optional subtitle, actions right-aligned) so the mobile
 * and web experiences feel cohesive.
 */
export function AppBar({ title, subtitle, onBack, actions }: AppBarProps) {
  return (
    <SafeAreaView edges={["top"]} style={styles.safe}>
      <View style={styles.row}>
        {onBack ? (
          <Pressable
            onPress={onBack}
            accessibilityRole="button"
            accessibilityLabel="Tilbage"
            style={({ pressed }) => [styles.back, pressed && { opacity: 0.6 }]}
            hitSlop={12}
          >
            <Text style={styles.backChevron}>‹</Text>
          </Pressable>
        ) : (
          <View style={styles.back} />
        )}
        <View style={styles.textCol}>
          <Text numberOfLines={1} style={styles.title}>
            {title}
          </Text>
          {subtitle ? (
            <Text numberOfLines={1} style={styles.subtitle}>
              {subtitle}
            </Text>
          ) : null}
        </View>
        <View style={styles.actions}>{actions}</View>
      </View>
    </SafeAreaView>
  );
}

const styles = StyleSheet.create({
  safe: { backgroundColor: Colors.surfaceBase },
  row: {
    flexDirection: "row",
    alignItems: "center",
    paddingHorizontal: Spacing.md,
    paddingVertical: Spacing.sm,
    minHeight: 56,
    borderBottomWidth: StyleSheet.hairlineWidth,
    borderBottomColor: Colors.border,
  },
  back: { width: 36, alignItems: "flex-start", justifyContent: "center" },
  backChevron: { fontSize: 32, color: Colors.drsGreenDark, lineHeight: 32 },
  textCol: { flex: 1 },
  title: { ...Type.title, color: Colors.drsGreenDark },
  subtitle: { ...Type.caption, color: Colors.textSecondary },
  actions: { flexDirection: "row", alignItems: "center", gap: Spacing.sm },
});
