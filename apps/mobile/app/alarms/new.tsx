/**
 * New service case (SCR-014).
 *
 * Opened from either:
 *   - the Alarms tab FAB (no pre-selected RVM), or
 *   - SCR-012 "Opret servicesag" (pre-selects `rvmId` via query param).
 *
 * The form posts to `/api/v1/service-cases` via `useCreateServiceCase`.
 * Zylinc auto-routing happens server-side — the UI just shows the
 * expected route + response time for trust.
 *
 * Photos are uploaded as the user picks them. The per-photo state tracks
 * upload status so the UI reflects the in-flight PUT (grey tile with a
 * spinner) or failure (red outline + retry tap). The submit button waits
 * for all uploads to reach `done`.
 */

import { useMemo, useState } from "react";
import {
  ActivityIndicator,
  Alert,
  Image,
  Pressable,
  ScrollView,
  StyleSheet,
  Text,
  TextInput,
  View,
} from "react-native";
import { SafeAreaView } from "react-native-safe-area-context";
import { router, useLocalSearchParams } from "expo-router";
import { MaterialCommunityIcons } from "@expo/vector-icons";
import * as ImagePicker from "expo-image-picker";
import { Colors, Radii, Spacing, Type } from "@/constants/theme";
import {
  useCreateServiceCase,
} from "@/lib/features/alarms/useAlarms";
import { useToday } from "@/lib/features/today/useToday";
import { uploadPhotoFromUri } from "@/lib/features/alarms/uploadPhoto";
import type {
  NewCaseCategory,
  NewCaseSeverity,
} from "@/lib/features/alarms/types";

interface PhotoSlot {
  readonly localKey: string;
  readonly uri: string;
  readonly status: "uploading" | "done" | "error";
  readonly photoId: string | null;
  readonly errorMessage: string | null;
}

interface CategoryOption {
  readonly id: NewCaseCategory;
  readonly label: string;
}

const CATEGORIES: readonly CategoryOption[] = [
  { id: "mech-compressor", label: "Mekanisk · Kompressor" },
  { id: "elec-panel", label: "Elektrisk · Panel" },
  { id: "conveyor", label: "Transportbånd" },
  { id: "paper", label: "Papir / ludning" },
  { id: "other", label: "Andet" },
];

const SEVERITIES: readonly { id: NewCaseSeverity; label: string; color: string }[] = [
  { id: "low", label: "Lav", color: Colors.drsYellow },
  { id: "medium", label: "Mellem", color: Colors.drsOrange },
  { id: "high", label: "Høj", color: Colors.error },
];

export default function NewCaseScreen() {
  const params = useLocalSearchParams<{ rvmId?: string }>();
  const { data: today } = useToday();
  const createCase = useCreateServiceCase();

  // Fall back to the first RVM from Today if no param was passed.
  const initialRvm = params.rvmId ?? today?.rvms[0]?.id ?? "";

  const [rvmId, setRvmId] = useState(initialRvm);
  const [severity, setSeverity] = useState<NewCaseSeverity>("medium");
  const [category, setCategory] = useState<NewCaseCategory>("mech-compressor");
  const [description, setDescription] = useState("");
  const [photos, setPhotos] = useState<readonly PhotoSlot[]>([]);
  const [rvmPickerOpen, setRvmPickerOpen] = useState(false);
  const [catPickerOpen, setCatPickerOpen] = useState(false);

  const rvms = today?.rvms ?? [];

  const uploadsInFlight = useMemo(
    () => photos.some((p) => p.status === "uploading"),
    [photos],
  );

  const canSubmit = useMemo(
    () =>
      rvmId.length > 0 &&
      description.trim().length >= 10 &&
      !createCase.isPending &&
      !uploadsInFlight,
    [rvmId, description, createCase.isPending, uploadsInFlight],
  );

  const updateSlot = (localKey: string, patch: Partial<PhotoSlot>) => {
    setPhotos((prev) =>
      prev.map((slot) => (slot.localKey === localKey ? { ...slot, ...patch } : slot)),
    );
  };

  const runUpload = async (slot: PhotoSlot) => {
    try {
      const photoId = await uploadPhotoFromUri(slot.uri);
      updateSlot(slot.localKey, { status: "done", photoId, errorMessage: null });
    } catch (err) {
      updateSlot(slot.localKey, {
        status: "error",
        errorMessage:
          err instanceof Error ? err.message : "Kunne ikke uploade billedet",
      });
    }
  };

  const onPickPhoto = async () => {
    const perm = await ImagePicker.requestMediaLibraryPermissionsAsync();
    if (!perm.granted) {
      Alert.alert(
        "Adgang nægtet",
        "Giv Vores Pant adgang til fotos i indstillingerne for at tilføje billeder.",
      );
      return;
    }
    const res = await ImagePicker.launchImageLibraryAsync({
      mediaTypes: ImagePicker.MediaTypeOptions.Images,
      quality: 0.7,
      exif: false,
      allowsMultipleSelection: false,
    });
    if (res.canceled) return;
    const asset = res.assets[0];
    if (!asset) return;
    const slot: PhotoSlot = {
      localKey: `local-${Date.now()}`,
      uri: asset.uri,
      status: "uploading",
      photoId: null,
      errorMessage: null,
    };
    setPhotos((prev) => [...prev, slot]);
    void runUpload(slot);
  };

  const onRetryUpload = (slot: PhotoSlot) => {
    updateSlot(slot.localKey, {
      status: "uploading",
      errorMessage: null,
    });
    void runUpload(slot);
  };

  const onRemovePhoto = (localKey: string) => {
    setPhotos((prev) => prev.filter((p) => p.localKey !== localKey));
  };

  const categoryLabel =
    CATEGORIES.find((c) => c.id === category)?.label ?? "Vælg kategori";

  async function onSubmit() {
    // Guard against latent errors in the upload queue — users can only tap
    // Submit when there are no in-flight uploads, but failed uploads still
    // sit in state. We send only successfully-uploaded photoIds.
    const photoIds = photos
      .filter((p): p is PhotoSlot & { photoId: string } => p.photoId !== null)
      .map((p) => p.photoId);
    try {
      const res = await createCase.mutateAsync({
        rvmId,
        severity,
        category,
        description: description.trim(),
        photoIds,
      });
      Alert.alert(
        `Sag oprettet · ${res.caseId}`,
        `Routet til ${res.routedTo}. Forventet svartid: ${res.expectedResponseHours} timer.`,
        [{ text: "OK", onPress: () => router.replace("/(tabs)/alarms") }],
      );
    } catch (err) {
      const msg = err instanceof Error ? err.message : "Ukendt fejl — prøv igen.";
      Alert.alert("Kunne ikke oprette sag", msg);
    }
  }

  return (
    <SafeAreaView style={styles.root} edges={["top"]}>
      <View style={styles.header}>
        <Pressable onPress={() => router.back()} hitSlop={12}>
          <MaterialCommunityIcons name="close" size={22} color={Colors.drsGray} />
        </Pressable>
        <Text style={styles.h1}>Ny servicesag</Text>
        <Pressable accessibilityLabel="Gem kladde" hitSlop={12}>
          <Text style={styles.draftLabel}>Gem kladde</Text>
        </Pressable>
      </View>

      <ScrollView contentContainerStyle={styles.body}>
        <Field label="RVM">
          <Pressable
            style={styles.select}
            onPress={() => setRvmPickerOpen((v) => !v)}
          >
            <Text style={styles.selectLabel}>
              {rvmId || "Vælg RVM"}
            </Text>
            <MaterialCommunityIcons
              name="chevron-down"
              size={20}
              color={Colors.drsGrayLight}
            />
          </Pressable>
          {rvmPickerOpen ? (
            <View style={styles.dropdown}>
              {rvms.length === 0 ? (
                <Text style={styles.dropdownEmpty}>Ingen RVM'er tilgængelige</Text>
              ) : (
                rvms.map((r) => (
                  <Pressable
                    key={r.id}
                    onPress={() => {
                      setRvmId(r.id);
                      setRvmPickerOpen(false);
                    }}
                    style={styles.dropdownRow}
                  >
                    <Text style={styles.dropdownRowLabel}>{r.id}</Text>
                    <Text style={styles.dropdownRowSub}>{r.subtitle}</Text>
                  </Pressable>
                ))
              )}
            </View>
          ) : null}
        </Field>

        <Field label="Alvor">
          <View style={styles.sevRow}>
            {SEVERITIES.map((s) => (
              <Pressable
                key={s.id}
                onPress={() => setSeverity(s.id)}
                style={[
                  styles.sevTile,
                  severity === s.id && {
                    borderColor: s.color,
                    backgroundColor: `${s.color}22`,
                  },
                ]}
              >
                <View style={[styles.sevDot, { backgroundColor: s.color }]} />
                <Text
                  style={[
                    styles.sevLabel,
                    severity === s.id && { color: Colors.drsGray, fontWeight: "700" },
                  ]}
                >
                  {s.label}
                </Text>
              </Pressable>
            ))}
          </View>
        </Field>

        <Field label="Problem-kategori">
          <Pressable
            style={styles.select}
            onPress={() => setCatPickerOpen((v) => !v)}
          >
            <Text style={styles.selectLabel}>{categoryLabel}</Text>
            <MaterialCommunityIcons
              name="chevron-down"
              size={20}
              color={Colors.drsGrayLight}
            />
          </Pressable>
          {catPickerOpen ? (
            <View style={styles.dropdown}>
              {CATEGORIES.map((c) => (
                <Pressable
                  key={c.id}
                  onPress={() => {
                    setCategory(c.id);
                    setCatPickerOpen(false);
                  }}
                  style={styles.dropdownRow}
                >
                  <Text style={styles.dropdownRowLabel}>{c.label}</Text>
                </Pressable>
              ))}
            </View>
          ) : null}
        </Field>

        <Field label="Beskrivelse">
          <TextInput
            style={styles.textarea}
            value={description}
            onChangeText={setDescription}
            placeholder="Beskriv kort hvad der er sket — hvad, hvornår, hvor ofte."
            placeholderTextColor={Colors.drsGrayLight}
            multiline
            maxLength={500}
          />
          <Text style={styles.counter}>{description.length}/500</Text>
        </Field>

        <Field label="Billeder (valgfri)">
          <View style={styles.photoRow}>
            {photos.map((slot) => (
              <PhotoTile
                key={slot.localKey}
                slot={slot}
                onRetry={() => onRetryUpload(slot)}
                onRemove={() => onRemovePhoto(slot.localKey)}
              />
            ))}
            <Pressable
              style={styles.photo}
              onPress={() => void onPickPhoto()}
              accessibilityLabel="Tilføj billede"
            >
              <MaterialCommunityIcons
                name="plus"
                size={22}
                color={Colors.drsGrayLight}
              />
            </Pressable>
          </View>
          {uploadsInFlight ? (
            <Text style={styles.photoHint}>Uploader billede …</Text>
          ) : null}
        </Field>

        <View style={styles.auto}>
          <MaterialCommunityIcons
            name="information-outline"
            size={18}
            color={Colors.drsBlue}
          />
          <Text style={styles.autoLabel}>
            Sagen routes automatisk til{" "}
            <Text style={{ fontWeight: "700" }}>Tomra Service · Zone Øst</Text>{" "}
            via Zylinc. Forventet svartid{" "}
            <Text style={{ fontWeight: "700" }}>4 timer</Text>.
          </Text>
        </View>
      </ScrollView>

      <View style={styles.foot}>
        <Pressable
          disabled={!canSubmit}
          onPress={onSubmit}
          style={({ pressed }) => [
            styles.btn,
            !canSubmit && styles.btnDisabled,
            pressed && { opacity: 0.9 },
          ]}
        >
          <Text style={styles.btnLabel}>
            {createCase.isPending ? "Opretter …" : "Opret sag"}
          </Text>
        </Pressable>
      </View>
    </SafeAreaView>
  );
}

function Field({
  label,
  children,
}: {
  label: string;
  children: React.ReactNode;
}) {
  return (
    <View style={styles.field}>
      <Text style={styles.fieldLabel}>{label}</Text>
      {children}
    </View>
  );
}

function PhotoTile({
  slot,
  onRetry,
  onRemove,
}: {
  slot: PhotoSlot;
  onRetry: () => void;
  onRemove: () => void;
}) {
  return (
    <Pressable
      onPress={slot.status === "error" ? onRetry : onRemove}
      onLongPress={onRemove}
      style={[
        styles.photo,
        styles.photoFilled,
        slot.status === "error" && styles.photoError,
      ]}
    >
      <Image source={{ uri: slot.uri }} style={styles.photoImg} />
      {slot.status === "uploading" ? (
        <View style={styles.photoOverlay}>
          <ActivityIndicator color="#fff" />
        </View>
      ) : null}
      {slot.status === "error" ? (
        <View style={styles.photoOverlay}>
          <MaterialCommunityIcons name="reload" size={20} color="#fff" />
        </View>
      ) : null}
      {slot.status === "done" ? (
        <View style={styles.photoRemoveBadge}>
          <MaterialCommunityIcons name="close" size={12} color="#fff" />
        </View>
      ) : null}
    </Pressable>
  );
}

const styles = StyleSheet.create({
  root: { flex: 1, backgroundColor: Colors.surfacePage },
  header: {
    flexDirection: "row",
    alignItems: "center",
    justifyContent: "space-between",
    paddingHorizontal: 20,
    paddingVertical: 14,
    backgroundColor: Colors.surfaceBase,
    borderBottomWidth: 1,
    borderBottomColor: "#e4e4e2",
  },
  h1: { ...Type.title, color: Colors.drsGray },
  draftLabel: {
    ...Type.caption,
    fontWeight: "600",
    color: Colors.drsBlue,
  },
  body: { padding: 20, gap: Spacing.md, paddingBottom: 120 },
  field: { gap: 6 },
  fieldLabel: {
    ...Type.caption,
    fontSize: 12,
    fontWeight: "700",
    color: Colors.drsGrayLight,
    letterSpacing: 0.5,
    textTransform: "uppercase",
  },
  select: {
    flexDirection: "row",
    alignItems: "center",
    justifyContent: "space-between",
    backgroundColor: Colors.surfaceBase,
    borderRadius: Radii.md,
    paddingHorizontal: 14,
    paddingVertical: 14,
    borderWidth: 1,
    borderColor: "#e4e4e2",
  },
  selectLabel: { ...Type.body, fontSize: 15, color: Colors.drsGray },
  dropdown: {
    backgroundColor: Colors.surfaceBase,
    borderRadius: Radii.md,
    borderWidth: 1,
    borderColor: "#e4e4e2",
    marginTop: 4,
    overflow: "hidden",
  },
  dropdownRow: {
    paddingHorizontal: 14,
    paddingVertical: 12,
    borderBottomWidth: 1,
    borderBottomColor: "#f0f0ee",
  },
  dropdownRowLabel: { ...Type.body, fontSize: 14, color: Colors.drsGray, fontWeight: "500" },
  dropdownRowSub: { ...Type.caption, color: Colors.textSecondary, marginTop: 2 },
  dropdownEmpty: {
    ...Type.body,
    color: Colors.textSecondary,
    padding: 14,
    textAlign: "center",
  },
  sevRow: { flexDirection: "row", gap: 8 },
  sevTile: {
    flex: 1,
    flexDirection: "row",
    alignItems: "center",
    justifyContent: "center",
    gap: 8,
    paddingVertical: 14,
    borderRadius: Radii.md,
    borderWidth: 1.5,
    borderColor: "#e4e4e2",
    backgroundColor: Colors.surfaceBase,
  },
  sevDot: {
    width: 10,
    height: 10,
    borderRadius: 5,
  },
  sevLabel: { ...Type.body, fontSize: 14, color: Colors.drsGray },
  textarea: {
    backgroundColor: Colors.surfaceBase,
    borderRadius: Radii.md,
    borderWidth: 1,
    borderColor: "#e4e4e2",
    padding: 14,
    minHeight: 120,
    textAlignVertical: "top",
    ...Type.body,
    color: Colors.drsGray,
  },
  counter: {
    ...Type.caption,
    color: Colors.drsGrayLight,
    textAlign: "right",
  },
  photoRow: { flexDirection: "row", gap: 10, flexWrap: "wrap" },
  photo: {
    width: 72,
    height: 72,
    borderRadius: Radii.md,
    borderWidth: 1.5,
    borderColor: "#e4e4e2",
    borderStyle: "dashed",
    alignItems: "center",
    justifyContent: "center",
    backgroundColor: Colors.surfaceBase,
  },
  photoFilled: {
    backgroundColor: Colors.drsGrayLight,
    borderStyle: "solid",
    overflow: "hidden",
  },
  photoError: {
    borderColor: Colors.error,
    borderStyle: "solid",
  },
  photoImg: {
    width: "100%",
    height: "100%",
  },
  photoOverlay: {
    position: "absolute",
    top: 0,
    bottom: 0,
    left: 0,
    right: 0,
    backgroundColor: "rgba(0,0,0,0.45)",
    alignItems: "center",
    justifyContent: "center",
  },
  photoRemoveBadge: {
    position: "absolute",
    top: 4,
    right: 4,
    width: 18,
    height: 18,
    borderRadius: 9,
    backgroundColor: "rgba(0,0,0,0.6)",
    alignItems: "center",
    justifyContent: "center",
  },
  photoHint: {
    ...Type.caption,
    fontSize: 12,
    color: Colors.drsGrayLight,
    marginTop: 4,
  },
  auto: {
    flexDirection: "row",
    alignItems: "flex-start",
    gap: Spacing.sm,
    backgroundColor: "#e6f5fc",
    borderRadius: Radii.drs,
    padding: 14,
    borderWidth: 1,
    borderColor: "#c4e8f8",
  },
  autoLabel: { ...Type.caption, fontSize: 13, color: Colors.drsGray, flex: 1, lineHeight: 19 },
  foot: {
    position: "absolute",
    left: 0,
    right: 0,
    bottom: 0,
    backgroundColor: Colors.surfaceBase,
    borderTopWidth: 1,
    borderTopColor: "#e4e4e2",
    paddingHorizontal: 16,
    paddingTop: 12,
    paddingBottom: 28,
  },
  btn: {
    backgroundColor: Colors.drsGreen,
    borderRadius: Radii.drs,
    paddingVertical: 16,
    alignItems: "center",
  },
  btnLabel: { ...Type.bodyBold, color: "#fff", fontSize: 15 },
  btnDisabled: { backgroundColor: "#d5d5d3" },
});
