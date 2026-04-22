import { NotificationsInbox } from "@/components/notifications/NotificationsInbox";

/**
 * HQ portal — notifications inbox route.
 *
 * Same component as the store inbox — the server-side filter (by user claims)
 * decides which events the current user can see. The frontend intentionally
 * doesn't branch per role; that's a product rule, not a UI rule. Layout-level
 * `RequireAuth` + `AppShell` handle chrome and access gating.
 */
export default function HqNotificationsPage() {
  return (
    <div className="mx-auto w-full max-w-3xl">
      <NotificationsInbox />
    </div>
  );
}

export const metadata = {
  title: "Notifikationer — Vores Pant",
};
