import { NotificationsInbox } from "@/components/notifications/NotificationsInbox";

/**
 * Store portal — notifications inbox route.
 *
 * Rendered inside the `(store)` route group, whose layout already applies
 * the `RequireAuth` + `AppShell` chrome. The page itself is a thin shell that
 * defers all interactive state to `<NotificationsInbox />`, a client
 * component.
 *
 * Corresponds to the approved design in `UI/designs/SCR-100-notifications-inbox.html`.
 */
export default function StoreNotificationsPage() {
  return (
    <div className="mx-auto w-full max-w-3xl">
      <NotificationsInbox />
    </div>
  );
}

export const metadata = {
  title: "Notifikationer — Vores Pant",
};
