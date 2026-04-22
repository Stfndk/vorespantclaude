import { NotificationsInbox } from "@/components/notifications/NotificationsInbox";

/**
 * Regional portal — notifications inbox route.
 *
 * Identical to the store/HQ variants; see `/store/notifications` for the
 * rationale. Regional managers typically see a wider slice (aggregated alarms
 * across stores in their region), but the filtering is server-side. The
 * layout-level `RequireAuth` + `AppShell` handle chrome and access gating.
 */
export default function RegionalNotificationsPage() {
  return (
    <div className="mx-auto w-full max-w-3xl">
      <NotificationsInbox />
    </div>
  );
}

export const metadata = {
  title: "Notifikationer — Vores Pant",
};
