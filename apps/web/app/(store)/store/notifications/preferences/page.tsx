import { PreferencesMatrix } from "@/components/notifications/PreferencesMatrix";

/**
 * SCR-101 — Store portal notification preferences.
 *
 * The `(store)` layout applies `RequireAuth` + `AppShell`; this shell only
 * renders the GAP-007 preferences matrix. The matrix itself talks to the
 * same `/api/v1/notifications/preferences` endpoint across all three
 * portals, so the regional/HQ pages are identical mirrors.
 */
export default function StoreNotificationPreferencesPage() {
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
