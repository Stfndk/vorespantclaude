import { PreferencesMatrix } from "@/components/notifications/PreferencesMatrix";

/**
 * SCR-101 — HQ portal notification preferences.
 *
 * Identical to the store/regional variants — the matrix is user-scoped. HQ
 * users mostly care about the operations/compliance categories; the UI
 * doesn't hide the others since a user may still want to opt in.
 */
export default function HqNotificationPreferencesPage() {
  return (
    <div className="mx-auto w-full max-w-4xl space-y-6">
      <header className="space-y-1">
        <h1 className="font-display text-3xl font-bold text-drs-green-dark">
          Notifikationsindstillinger
        </h1>
        <p className="text-sm text-drs-gray-light">
          Vælg hvordan og hvornår du vil modtage besked. Kritiske notifikationer
          leveres altid, uanset dine indstillinger.
        </p>
      </header>
      <PreferencesMatrix />
    </div>
  );
}

export const metadata = {
  title: "Notifikationsindstillinger — Vores Pant",
};
