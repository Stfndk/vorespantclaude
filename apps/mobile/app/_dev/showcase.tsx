import { ScrollView, View, Text, StyleSheet } from "react-native";
import { useState } from "react";
import {
  AppBar,
  Avatar,
  Badge,
  Button,
  Card,
  EmptyState,
  FormField,
  Highlight,
  KpiCard,
  ListItem,
  Modal,
  SkeletonLoader,
  SlaProgressBar,
  ToastProvider,
  useToast,
} from "@/components/ui";
import { Colors, Spacing, Type } from "@/constants/theme";

/**
 * Dev-only showcase screen. Lists every component in the library in every
 * state so design QA can eyeball cross-platform parity in one scroll.
 *
 * Route: `/_dev/showcase`. Not exposed in production navigation.
 */
export default function Showcase() {
  return (
    <ToastProvider>
      <ShowcaseInner />
    </ToastProvider>
  );
}

function ShowcaseInner() {
  const [modalOpen, setModalOpen] = useState(false);
  const [input, setInput] = useState("");
  const toast = useToast();

  return (
    <View style={styles.root}>
      <AppBar title="Component showcase" subtitle="Design QA reference" />
      <ScrollView contentContainerStyle={styles.scroll}>
        <Section title="Buttons">
          <View style={styles.row}>
            <Button label="Primary" onPress={() => undefined} />
            <Button label="Secondary" variant="secondary" onPress={() => undefined} />
            <Button label="Ghost" variant="ghost" onPress={() => undefined} />
          </View>
          <View style={styles.row}>
            <Button label="Danger" variant="danger" onPress={() => undefined} />
            <Button label="Loading" loading onPress={() => undefined} />
            <Button label="Disabled" disabled onPress={() => undefined} />
          </View>
          <View style={styles.row}>
            <Button label="Small" size="sm" onPress={() => undefined} />
            <Button label="Medium" size="md" onPress={() => undefined} />
            <Button label="Large" size="lg" onPress={() => undefined} />
          </View>
        </Section>

        <Section title="KPI cards">
          <KpiCard label="Afhentninger i dag" value="42" subtitle="vs. i går" trend="up" trendValue="+12%" />
          <KpiCard label="Aktive alarmer" value="3" subtitle="prioritet 1-2" trend="down" trendValue="−25%" />
          <KpiCard label="SLA sidste 24t" value="98%" trend="flat" trendValue="±0%" />
        </Section>

        <Section title="SLA progress">
          <Card>
            <SlaProgressBar label="Service-alarmer < 24t" percent={98} />
            <View style={{ height: Spacing.md }} />
            <SlaProgressBar label="Afhentning planlagt" percent={92} />
            <View style={{ height: Spacing.md }} />
            <SlaProgressBar label="Kritisk nede-tid" percent={85} />
          </Card>
        </Section>

        <Section title="Badges + Highlights">
          <View style={styles.row}>
            <Badge label="Ny" tone="brand" />
            <Badge label="Info" tone="info" />
            <Badge label="OK" tone="success" />
            <Badge label="Advarsel" tone="warning" />
            <Badge label="Fejl" tone="danger" />
            <Badge label="Outline" tone="brand" solid={false} />
          </View>
          <View style={styles.row}>
            <Highlight label="Køb flere pant-kasser" tone="green" />
            <Highlight label="Kritisk" tone="orange" />
            <Highlight label="Nyhed" tone="blue" />
          </View>
        </Section>

        <Section title="Avatars">
          <View style={styles.row}>
            <Avatar name="Steffen Pedersen" size="sm" />
            <Avatar name="Mette Nielsen" size="md" />
            <Avatar name="Lars Hansen" size="lg" />
          </View>
        </Section>

        <Section title="List items">
          <Card flush>
            <ListItem
              title="Alarm: Fejl på Tomra T-820"
              subtitle="Netto Østerbro · for 5 min siden"
              trailing={<Badge label="P1" tone="danger" />}
              onPress={() => undefined}
            />
            <ListItem
              title="Planlagt afhentning"
              subtitle="Onsdag 14:00 · 12 CS-kasser"
              trailing={<Badge label="I dag" tone="info" />}
              onPress={() => undefined}
            />
            <ListItem
              title="Ulæste notifikationer"
              subtitle="3 nye meddelelser"
              divider={false}
              onPress={() => undefined}
            />
          </Card>
        </Section>

        <Section title="Form">
          <FormField
            label="E-mail"
            value={input}
            onChangeText={setInput}
            placeholder="din@adresse.dk"
            keyboardType="email-address"
            autoCapitalize="none"
            helper="Brug din DRS-konto."
          />
          <FormField
            label="Adgangskode"
            value=""
            placeholder="••••••••"
            secureTextEntry
            error="Adgangskoden skal være mindst 12 tegn."
          />
        </Section>

        <Section title="Skeletons">
          <SkeletonLoader height={20} />
          <View style={{ height: Spacing.sm }} />
          <SkeletonLoader height={80} radius="drs" />
        </Section>

        <Section title="Empty state">
          <EmptyState
            title="Ingen alarmer"
            description="Alle reverse-vending-machines kører som forventet. Godt gået."
            actionLabel="Genindlæs"
            onAction={() => toast.show({ tone: "info", message: "Genindlæser …" })}
          />
        </Section>

        <Section title="Toasts">
          <View style={styles.row}>
            <Button label="Info" variant="ghost" onPress={() => toast.show({ tone: "info", message: "Besked sendt." })} />
            <Button label="Success" variant="ghost" onPress={() => toast.show({ tone: "success", message: "Alarm nulstillet." })} />
            <Button label="Warning" variant="ghost" onPress={() => toast.show({ tone: "warning", message: "SLA risikerer brud." })} />
            <Button label="Danger" variant="ghost" onPress={() => toast.show({ tone: "danger", message: "Handling fejlede." })} />
          </View>
        </Section>

        <Section title="Modal">
          <Button label="Åbn modal" onPress={() => setModalOpen(true)} />
        </Section>
      </ScrollView>

      <Modal
        visible={modalOpen}
        onDismiss={() => setModalOpen(false)}
        title="Nulstil alarm?"
        subtitle="Du har 2 af 3 nulstillinger tilbage i dag."
        actions={
          <>
            <Button label="Afbryd" variant="ghost" onPress={() => setModalOpen(false)} />
            <Button
              label="Bekræft"
              onPress={() => {
                setModalOpen(false);
                toast.show({ tone: "success", message: "Alarm nulstillet." });
              }}
            />
          </>
        }
      >
        <Text style={styles.modalBody}>
          Når du nulstiller alarmen, lukkes sagen og Tomra-enheden genstartes.
          Dette tæller mod dagens kvote.
        </Text>
      </Modal>
    </View>
  );
}

function Section({ title, children }: { title: string; children: React.ReactNode }) {
  return (
    <View style={styles.section}>
      <Text style={styles.sectionTitle}>{title}</Text>
      <View style={styles.sectionBody}>{children}</View>
    </View>
  );
}

const styles = StyleSheet.create({
  root: { flex: 1, backgroundColor: Colors.surfacePage },
  scroll: { padding: Spacing.md, gap: Spacing.lg },
  section: { gap: Spacing.sm },
  sectionTitle: {
    ...Type.caption,
    color: Colors.textSecondary,
    textTransform: "uppercase",
    letterSpacing: 1,
  },
  sectionBody: { gap: Spacing.sm },
  row: { flexDirection: "row", flexWrap: "wrap", gap: Spacing.sm, alignItems: "center" },
  modalBody: { ...Type.body, color: Colors.textPrimary },
});
