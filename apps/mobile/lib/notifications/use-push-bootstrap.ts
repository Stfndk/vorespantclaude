/**
 * Push-notifications bootstrap hook (COMP-001 TASK-006).
 *
 * Coordinates the full lifecycle once the user is authenticated:
 *   1. Requests permissions + fetches the Expo push token.
 *   2. Registers the device with the API.
 *   3. Subscribes to foreground/tap listeners.
 *   4. Consumes the initial (cold-start) notification once the router is mounted.
 *
 * The hook is intentionally not reactive to `token` changes — we re-register
 * on every fresh mount (i.e. after sign-in the root layout re-keys the tree,
 * which is the existing pattern the auth store already uses).
 *
 * @param enabled When `false`, the hook is a no-op. The root layout gates this
 *                on `hydrated && !!token` so we never register before MFA has
 *                completed.
 * @param onForegroundPush Optional handler invoked when a push lands while the
 *                         app is foreground — consumer shows a toast.
 */

import { useEffect } from "react";
import type * as Notifications from "expo-notifications";
import {
  consumeInitialPushNavigation,
  registerDeviceWithApi,
  requestPushPermissions,
  setupPushListeners,
  type ForegroundHandler,
  type PushListenerHandle,
} from "./push-client";
import { addBreadcrumb } from "@/lib/telemetry";

export function usePushBootstrap(opts: {
  enabled: boolean;
  onForegroundPush?: ForegroundHandler;
}): void {
  const { enabled, onForegroundPush } = opts;

  useEffect(() => {
    if (!enabled) return;
    let cancelled = false;
    let listeners: PushListenerHandle | null = null;

    (async () => {
      try {
        const reg = await requestPushPermissions();
        if (cancelled) return;
        if (reg) {
          await registerDeviceWithApi(reg);
          if (cancelled) return;
        }
        listeners = setupPushListeners({
          onForeground: (n: Notifications.Notification) => {
            onForegroundPush?.(n);
          },
        });
        // Drain the cold-start notification last — by now the router stack
        // has mounted and `router.push` is safe to call.
        await consumeInitialPushNavigation();
      } catch (err) {
        addBreadcrumb("push", "bootstrap failed", { error: String(err) });
      }
    })();

    return () => {
      cancelled = true;
      listeners?.remove();
    };
  }, [enabled, onForegroundPush]);
}
