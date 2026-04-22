import { forwardRef } from "react";
import { View, Text, TextInput, StyleSheet } from "react-native";
import type { TextInputProps } from "react-native";
import { Colors, Radii, Spacing, Type } from "@/constants/theme";

export type FormFieldProps = Omit<TextInputProps, "style"> & {
  /** Label rendered above the input. */
  label: string;
  /** Error text shown beneath the input; switches the border to the error colour. */
  error?: string;
  /** Non-error helper text (e.g. password rules). */
  helper?: string;
};

/**
 * Labelled text input with error and helper-text support. Thin wrapper over
 * RN's `TextInput` that enforces our label pattern and the DRS 11 px radius.
 * Forwards the native ref so callers can call `.focus()` / `.blur()`.
 */
export const FormField = forwardRef<TextInput, FormFieldProps>(function FormField(
  { label, error, helper, ...inputProps },
  ref,
) {
  const hasError = Boolean(error);
  return (
    <View style={styles.root}>
      <Text style={styles.label}>{label}</Text>
      <TextInput
        ref={ref}
        placeholderTextColor={Colors.textSecondary}
        accessibilityLabel={label}
        {...(hasError ? { accessibilityHint: error } : {})}
        style={[
          styles.input,
          { borderColor: hasError ? Colors.error : Colors.border },
        ]}
        {...inputProps}
      />
      {hasError ? (
        <Text style={styles.error}>{error}</Text>
      ) : helper ? (
        <Text style={styles.helper}>{helper}</Text>
      ) : null}
    </View>
  );
});

const styles = StyleSheet.create({
  root: { gap: Spacing.xs },
  label: { ...Type.label, color: Colors.textPrimary },
  input: {
    backgroundColor: Colors.surfaceBase,
    borderWidth: 1,
    borderRadius: Radii.drs,
    paddingHorizontal: Spacing.md,
    paddingVertical: Spacing.sm,
    color: Colors.textPrimary,
    fontSize: 16,
    minHeight: 44,
  },
  helper: { ...Type.caption, color: Colors.textSecondary },
  error: { ...Type.caption, color: Colors.error },
});
