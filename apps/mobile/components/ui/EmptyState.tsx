import { View, Text, StyleSheet } from "react-native";
import { Colors, Spacing, Type } from "@/constants/theme";
import { Button } from "./Button";

export type EmptyStateProps = {
  title: string;
  description?: string;
  /** Optional call-to-action label; renders a primary button below the description. */
  actionLabel?: string;
  onAction?: () => void;
  /** Optional icon / illustration slot above the title. */
  illustration?: React.ReactNode;
};

/**
 * Empty / zero-state panel. Shown on lists that have no rows (alarms,
 * pickups, notifications) and on error states where the underlying data
 * couldn't be loaded.
 *
 * Design requirement (per `UI/designs`): every screen must render *something*
 * on failure — never a blank canvas.
 */
export function EmptyState({
  title,
  description,
  actionLabel,
  onAction,
  illustration,
}: EmptyStateProps) {
  return (
    <View style={styles.root} accessible accessibilityLabel={title}>
      {illustration ? <View style={styles.illustration}>{illustration}</View> : null}
      <Text style={styles.title}>{title}</Text>
      {description ? <Text style={styles.description}>{description}</Text> : null}
      {actionLabel && onAction ? (
        <View style={styles.action}>
          <Button label={actionLabel} onPress={onAction} />
        </View>
      ) : null}
    </View>
  );
}

const styles = StyleSheet.create({
  root: {
    alignItems: "center",
    justifyContent: "center",
    paddingHorizontal: Spacing.xl,
    paddingVertical: Spacing.xxl,
    gap: Spacing.sm,
  },
  illustration: { marginBottom: Spacing.md },
  title: { ...Type.title, color: Colors.drsGreenDark, textAlign: "center" },
  description: { ...Type.body, color: Colors.textSecondary, textAlign: "center" },
  action: { marginTop: Spacing.md },
});
