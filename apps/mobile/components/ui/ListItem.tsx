import { Pressable, View, Text, StyleSheet } from "react-native";
import type { PressableProps } from "react-native";
import { Colors, Spacing, Type } from "@/constants/theme";

export type ListItemProps = Omit<PressableProps, "children" | "style"> & {
  title: string;
  subtitle?: string;
  /** Right-aligned metadata (e.g. a timestamp or count). */
  trailing?: React.ReactNode;
  /** Optional icon or avatar rendered on the leading edge. */
  leading?: React.ReactNode;
  /** Renders a subtle bottom divider. Omit on the last row in a group. */
  divider?: boolean;
};

/**
 * Tappable list row. Used for alarms, pickups, notifications, and the
 * settings menu. The shape and spacing are identical to the web portal's
 * `DataTable` compact rows.
 */
export function ListItem({
  title,
  subtitle,
  trailing,
  leading,
  divider = true,
  onPress,
  ...rest
}: ListItemProps) {
  const pressable = typeof onPress === "function";
  return (
    <Pressable
      accessibilityRole={pressable ? "button" : "text"}
      onPress={onPress}
      style={({ pressed }) => [
        styles.row,
        divider && styles.divider,
        pressed && pressable && { backgroundColor: Colors.surfacePage },
      ]}
      {...rest}
    >
      {leading ? <View style={styles.leading}>{leading}</View> : null}
      <View style={styles.textCol}>
        <Text numberOfLines={1} style={styles.title}>
          {title}
        </Text>
        {subtitle ? (
          <Text numberOfLines={2} style={styles.subtitle}>
            {subtitle}
          </Text>
        ) : null}
      </View>
      {trailing ? <View style={styles.trailing}>{trailing}</View> : null}
    </Pressable>
  );
}

const styles = StyleSheet.create({
  row: {
    flexDirection: "row",
    alignItems: "center",
    paddingVertical: Spacing.md,
    paddingHorizontal: Spacing.md,
    gap: Spacing.md,
    backgroundColor: Colors.surfaceBase,
  },
  divider: {
    borderBottomWidth: StyleSheet.hairlineWidth,
    borderBottomColor: Colors.border,
  },
  leading: { justifyContent: "center" },
  textCol: { flex: 1 },
  title: { ...Type.bodyBold, color: Colors.textPrimary },
  subtitle: { ...Type.caption, color: Colors.textSecondary, marginTop: 2 },
  trailing: { marginLeft: Spacing.sm, alignItems: "flex-end" },
});
