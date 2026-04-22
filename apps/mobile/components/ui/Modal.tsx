import { Modal as RNModal, View, Text, Pressable, StyleSheet } from "react-native";
import { SafeAreaView } from "react-native-safe-area-context";
import { Colors, Radii, Spacing, Type } from "@/constants/theme";

export type ModalProps = {
  visible: boolean;
  /** Called when the user taps the backdrop, the dismiss button, or back-gestures. */
  onDismiss: () => void;
  title?: string;
  /** Optional helper shown beneath the title. */
  subtitle?: string;
  /** Footer actions — usually a pair of Buttons (primary + ghost). */
  actions?: React.ReactNode;
  children?: React.ReactNode;
};

/**
 * Bottom-sheet style modal. Used for confirmation dialogs (reset alarm,
 * approve onboarding) and inline forms (sign-off, reject reason).
 *
 * - Full-screen backdrop with 40 % opacity black overlay.
 * - Sheet rounded at the top, flush at the bottom to accommodate safe-area.
 * - Dismisses on Android hardware back via `onRequestClose`.
 */
export function Modal({ visible, onDismiss, title, subtitle, actions, children }: ModalProps) {
  return (
    <RNModal
      visible={visible}
      transparent
      animationType="slide"
      onRequestClose={onDismiss}
    >
      <Pressable style={styles.backdrop} onPress={onDismiss} accessibilityLabel="Luk">
        <Pressable style={styles.sheetWrap} onPress={() => undefined}>
          <SafeAreaView edges={["bottom"]} style={styles.sheet}>
            {title ? (
              <View style={styles.header}>
                <Text style={styles.title}>{title}</Text>
                {subtitle ? <Text style={styles.subtitle}>{subtitle}</Text> : null}
              </View>
            ) : null}
            <View style={styles.body}>{children}</View>
            {actions ? <View style={styles.actions}>{actions}</View> : null}
          </SafeAreaView>
        </Pressable>
      </Pressable>
    </RNModal>
  );
}

const styles = StyleSheet.create({
  backdrop: {
    flex: 1,
    backgroundColor: "rgba(0,0,0,0.4)",
    justifyContent: "flex-end",
  },
  sheetWrap: {},
  sheet: {
    backgroundColor: Colors.surfaceBase,
    borderTopLeftRadius: Radii.lg,
    borderTopRightRadius: Radii.lg,
    paddingHorizontal: Spacing.lg,
    paddingTop: Spacing.lg,
  },
  header: { marginBottom: Spacing.md },
  title: { ...Type.title, color: Colors.drsGreenDark },
  subtitle: { ...Type.body, color: Colors.textSecondary, marginTop: Spacing.xs },
  body: { marginBottom: Spacing.lg },
  actions: { flexDirection: "row", gap: Spacing.sm, justifyContent: "flex-end", paddingBottom: Spacing.md },
});
