import { PreferencesMatrix } from "@/components/notifications/PreferencesMatrix";

/**
 * SCR-101 — Regional portal notification preferences.
 *
 * Mirrors the store/HQ variants. Backend returns preferences scoped to the
 * authenticated user (not the role context), so the matrix renders the same
 * six GAP-007 categories regardless of portal — differences only show up in
 * which categories actually produce events for this user.
 */
export default function RegionalNotificationPreferencesPage() {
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
