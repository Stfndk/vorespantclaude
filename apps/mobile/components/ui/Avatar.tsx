import { View, Text, StyleSheet } from "react-native";
import { Colors, Radii, Type } from "@/constants/theme";

export type AvatarSize = "sm" | "md" | "lg";

export type AvatarProps = {
  /** Full name — initials are derived client-side. */
  name: string;
  size?: AvatarSize;
  /** Background colour override. Defaults to a deterministic DRS brand colour. */
  color?: string;
};

/**
 * Circular initials avatar. No network image — keeps offline mode simple and
 * avoids a profile-picture privacy surface.
 *
 * @remarks
 * Colour defaults are seeded from the name's char codes so the same user
 * always gets the same hue. Not for aesthetics alone — it doubles as a
 * visual identity hint in dense lists (e.g. alarm assignments).
 */
export function Avatar({ name, size = "md", color }: AvatarProps) {
  const initials = getInitials(name);
  const dim = DIM[size];
  const bg = color ?? pickColor(name);

  return (
    <View
      accessibilityRole="image"
      accessibilityLabel={`Avatar for ${name}`}
      style={[
        styles.root,
        {
          width: dim,
          height: dim,
          borderRadius: Radii.full,
          backgroundColor: bg,
        },
      ]}
    >
      <Text style={[styles.label, { fontSize: dim * 0.4 }]}>{initials}</Text>
    </View>
  );
}

function getInitials(name: string): string {
  const parts = name.trim().split(/\s+/);
  if (parts.length === 0) return "?";
  const first = parts[0]?.[0] ?? "";
  const last = parts.length > 1 ? parts[parts.length - 1]?.[0] ?? "" : "";
  return `${first}${last}`.toUpperCase() || "?";
}

function pickColor(name: string): string {
  const palette = [
    Colors.drsGreen,
    Colors.drsGreenDark,
    Colors.drsBlue,
    Colors.drsNavy,
    Colors.drsPurple,
  ];
  let hash = 0;
  for (let i = 0; i < name.length; i += 1) {
    hash = (hash * 31 + name.charCodeAt(i)) | 0;
  }
  const idx = Math.abs(hash) % palette.length;
  return palette[idx] ?? Colors.drsGreen;
}

const DIM: Record<AvatarSize, number> = { sm: 28, md: 40, lg: 64 };

const styles = StyleSheet.create({
  root: { alignItems: "center", justifyContent: "center" },
  label: { ...Type.bodyBold, color: Colors.textOnBrand },
});
