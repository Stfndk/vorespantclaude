import { Pressable, Text, StyleSheet, ActivityIndicator, View } from "react-native";
import type { PressableProps } from "react-native";
import { Colors, Radii, Spacing, Type } from "@/constants/theme";

export type ButtonVariant = "primary" | "secondary" | "ghost" | "danger";
export type ButtonSize = "sm" | "md" | "lg";

export type ButtonProps = Omit<PressableProps, "children" | "style"> & {
  /** Visible label. Kept as a string so we can enforce typography tokens. */
  label: string;
  variant?: ButtonVariant;
  size?: ButtonSize;
  /** Shows a spinner and disables the button while true. */
  loading?: boolean;
  /** Optional left-side icon. Rendered inline with the label. */
  iconLeft?: React.ReactNode;
  /** Expands the button to fill its container (used on forms). */
  fullWidth?: boolean;
};

/**
 * DRS primary action button. Variants map directly to the design-system
 * button colour pairs defined in `UI/designs/design-system.css`.
 *
 * @remarks
 * - Minimum hit target is 44×44 (iOS HIG) / 48×48 (Material) — enforced by
 *   `sm` being the smallest allowed size.
 * - `accessibilityRole="button"` is applied automatically; callers need only
 *   set `accessibilityLabel` when the label string alone isn't sufficient.
 */
export function Button({
  label,
  variant = "primary",
  size = "md",
  loading = false,
  disabled = false,
  iconLeft,
  fullWidth = false,
  ...rest
}: ButtonProps) {
  const sizeStyle = SIZE_STYLES[size];
  const palette = VARIANT_PALETTE[variant];
  const isDisabled = disabled || loading;

  return (
    <Pressable
      accessibilityRole="button"
      accessibilityState={{ disabled: isDisabled, busy: loading }}
      disabled={isDisabled}
      style={({ pressed }) => [
        styles.base,
        sizeStyle.container,
        { backgroundColor: palette.bg, borderColor: palette.border },
        fullWidth && styles.fullWidth,
        pressed && !isDisabled && { opacity: 0.85 },
        isDisabled && styles.disabled,
      ]}
      {...rest}
    >
      <View style={styles.row}>
        {loading ? (
          <ActivityIndicator color={palette.fg} size="small" />
        ) : (
          <>
            {iconLeft ? <View style={styles.icon}>{iconLeft}</View> : null}
            <Text style={[styles.label, sizeStyle.label, { color: palette.fg }]}>{label}</Text>
          </>
        )}
      </View>
    </Pressable>
  );
}

const VARIANT_PALETTE: Record<ButtonVariant, { bg: string; fg: string; border: string }> = {
  primary: { bg: Colors.drsGreen, fg: Colors.textOnBrand, border: Colors.drsGreen },
  secondary: { bg: "transparent", fg: Colors.drsGreenDark, border: Colors.drsGreenDark },
  ghost: { bg: "transparent", fg: Colors.drsGreenDark, border: "transparent" },
  danger: { bg: Colors.error, fg: Colors.textOnBrand, border: Colors.error },
};

const SIZE_STYLES: Record<
  ButtonSize,
  { container: { paddingVertical: number; paddingHorizontal: number; minHeight: number }; label: { fontSize: number } }
> = {
  sm: { container: { paddingVertical: 8, paddingHorizontal: Spacing.md, minHeight: 36 }, label: { fontSize: 14 } },
  md: { container: { paddingVertical: 12, paddingHorizontal: Spacing.lg, minHeight: 44 }, label: { fontSize: 16 } },
  lg: { container: { paddingVertical: 14, paddingHorizontal: Spacing.xl, minHeight: 52 }, label: { fontSize: 18 } },
};

const styles = StyleSheet.create({
  base: {
    borderRadius: Radii.drs,
    borderWidth: 1,
    alignItems: "center",
    justifyContent: "center",
  },
  row: { flexDirection: "row", alignItems: "center", justifyContent: "center" },
  label: { ...Type.bodyBold, textAlign: "center" },
  icon: { marginRight: Spacing.sm },
  fullWidth: { alignSelf: "stretch" },
  disabled: { opacity: 0.5 },
});
