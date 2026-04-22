/**
 * Push-notifications client (COMP-001 TASK-006).
 *
 * Responsibilities:
 * 1. Request OS notification permissions (iOS prompts on first call; Android
 *    13+ needs `POST_NOTIFICATIONS`).
 * 2. Obtain the Expo Push Token and register it with the API at
 *    `POST /api/v1/devices` so the notifications-worker can target this
 *    device + persona + store set.
 * 3. Wire three listeners:
 *    - **foreground**: raise a lightweight in-app toast without stealing focus.
 *    - **tap (any state)**: resolve the deep-link and navigate via the
 *      allow-listed {@link navigateToDeepLink} helper.
 *    - **initial** (cold-start from a push while the app was killed):
 *      fetch the launching notification and navigate once the router is ready.
 *
 * The worker already handles FCM / APNs fan-out — our only job here is to
 * plug into the SDK and mediate between the OS and the in-app router.
 */

import * as Device from "expo-device";
import * as Notifications from "expo-notifications";
import Constants from "expo-constants";
import { Platform } from "react-native";
import { api, ApiError } from "@/lib/api/client";
import { addBreadcrumb } from "@/lib/telemetry";
import { extractDeepLink, navigateToDeepLink } from "./deep-link";

/**
 * Channels are used by Android (SDK 26+) to categorise notifications. We
 * declare one channel per GAP-007 category so a user can silence one class
 * (e.g. "alarmer") without silencing all pushes.
 */
export const ANDROID_CHANNELS: ReadonlyArray<{ id: string; name: string; importance: Notifications.AndroidImportance }> = [
  { id: "alarmer",      name: "Alarmer",       importance: Notifications.AndroidImportance.HIGH },
  { id: "godkendelser", name: "Godkendelser",  importance: Notifications.AndroidImportance.DEFAULT },
  { id: "afhentninger", name: "Afhentninger",  importance: Notifications.AndroidImportance.DEFAULT },
  { id: "service",      name: "Service",       importance: Notifications.AndroidImportance.DEFAULT },
  { id: "personale",    name: "Personale",     importance: Notifications.AndroidImportance.LOW },
  { id: "rapporter",    name: "Rapporter",     importance: Notifications.AndroidImportance.LOW },
];

/**
 * Configure the foreground notification handler. Keep this at module scope
 * so Expo can pick it up before the first render — the SDK wires listeners
 * very early in the native lifecycle.
 *
 * We surface the banner + sound in-app (the OS toast behaviour) but leave
 * `shouldSetBadge: false` so the tab-bar dot stays under our control.
 */
Notifications.setNotificationHandler({
  handleNotification: async () => ({
    shouldShowAlert: true,
    shouldPlaySound: true,
    shouldSetBadge: false,
  }),
});

export interface PushRegistration {
  readonly token: string;
  readonly platform: "ios" | "android";
}

/**
 * Payload sent to `/api/v1/devices`. The server keys on `(userId, deviceId)`
 * so sending the same token multiple times is a cheap upsert.
 */
export interface RegisterDevicePayload {
  readonly token: string;
  readonly platform: "ios" | "android";
  readonly appVersion: string;
  readonly deviceModel: string | null;
  readonly osVersion: string | null;
}

/**
 * Request permissions + fetch the Expo push token. Returns `null` when the
 * user denied permission or the app is running on a simulator (Expo can't
 * issue tokens without a real device).
 *
 * @remarks
 * iOS returns `granted` for both "Allow" and "Provisional" — we treat both
 * as OK since provisional lets us deliver silent pushes that still show up
 * in the in-app inbox. Android 13+ requires an explicit grant.
 */
export async function requestPushPermissions(): Promise<PushRegistration | null> {
  if (!Device.isDevice) {
    addBreadcrumb("push", "skipped — not a physical device");
    return null;
  }
  const current = await Notifications.getPermissionsAsync();
  let status = current.status;
  if (status !== "granted") {
    const next = await Notifications.requestPermissionsAsync();
    status = next.status;
  }
  if (status !== "granted") {
    addBreadcrumb("push", "permission denied");
    return null;
  }

  // Android channels must be set up *before* the first push arrives; it's
  // cheap to re-assert on every launch.
  if (Platform.OS === "android") {
    for (const ch of ANDROID_CHANNELS) {
      await Notifications.setNotificationChannelAsync(ch.id, {
        name: ch.name,
        importance: ch.importance,
        lightColor: "#93c24c",
        vibrationPattern: ch.importance >= Notifications.AndroidImportance.HIGH
          ? [0, 250, 250, 250]
          : [0, 150, 150, 150],
      });
    }
  }

  const projectId =
    (Constants.expoConfig?.extra as { eas?: { projectId?: string } } | undefined)?.eas?.projectId ??
    Constants.easConfig?.projectId;
  if (!projectId) {
    addBreadcrumb("push", "skipped — no EAS projectId configured");
    return null;
  }

  const { data: token } = await Notifications.getExpoPushTokenAsync({ projectId });
  const platform: "ios" | "android" = Platform.OS === "ios" ? "ios" : "android";
  addBreadcrumb("push", "token acquired", { platform });
  return { token, platform };
}

/**
 * Upsert the device registration on the API.
 *
 * Failures are **non-fatal** — if the backend rejects the registration we
 * log it and continue. The next cold start will try again, and every push
 * still lands in the in-app inbox via the fan-out side of the worker.
 */
export async function registerDeviceWithApi(reg: PushRegistration): Promise<boolean> {
  const body: RegisterDevicePayload = {
    token: reg.token,
    platform: reg.platform,
    appVersion: (Constants.expoConfig?.version as string | undefined) ?? "0.0.0",
    deviceModel: Device.modelName ?? null,
    osVersion: Device.osVersion ?? null,
  };
  try {
    await api<void>("/api/v1/devices", {
      method: "POST",
      headers: { "content-type": "application/json" },
      body: JSON.stringify(body),
    });
    addBreadcrumb("push", "device registered");
    return true;
  } catch (err) {
    const reason = err instanceof ApiError ? `${err.status} ${err.title}` : String(err);
    addBreadcrumb("push", "device registration failed — will retry next launch", { reason });
    return false;
  }
}

/**
 * Subscription container returned by {@link setupPushListeners}. Call
 * `remove()` on unmount to avoid leaking listeners across auth transitions.
 */
export interface PushListenerHandle {
  remove(): void;
}

/**
 * Callback fired when a notification arrives while the app is in the
 * foreground. Defaults to a no-op; the caller (root layout) plugs in an
 * in-app toast via this hook.
 */
export type ForegroundHandler = (notification: Notifications.Notification) => void;

/**
 * Wire the listeners needed to react to pushes. Should be called exactly
 * once on authenticated app start.
 *
 * - `onForeground`: called on foreground arrivals so the UI can show a toast.
 * - On tap (any state): extracts `data.deepLink` and navigates via
 *   {@link navigateToDeepLink}.
 */
export function setupPushListeners(opts: {
  onForeground?: ForegroundHandler;
}): PushListenerHandle {
  const recvSub = Notifications.addNotificationReceivedListener((n) => {
    opts.onForeground?.(n);
    addBreadcrumb("push", "foreground received", {
      id: n.request.identifier,
    });
  });

  const respSub = Notifications.addNotificationResponseReceivedListener((response) => {
    const data = response.notification.request.content.data as
      | Record<string, unknown>
      | undefined;
    const deepLink = extractDeepLink(data);
    addBreadcrumb("push", "tapped", { deepLink });
    navigateToDeepLink(deepLink);
  });

  return {
    remove() {
      recvSub.remove();
      respSub.remove();
    },
  };
}

/**
 * When the app is launched by tapping a push (cold start from killed),
 * Expo surfaces the launching notification via `getLastNotificationResponseAsync`.
 * We consume it once the router is mounted so the user lands on the
 * intended screen rather than the default tab.
 */
export async function consumeInitialPushNavigation(): Promise<boolean> {
  try {
    const initial = await Notifications.getLastNotificationResponseAsync();
    if (!initial) return false;
    const data = initial.notification.request.content.data as
      | Record<string, unknown>
      | undefined;
    const deepLink = extractDeepLink(data);
    if (!deepLink) return false;
    addBreadcrumb("push", "initial (cold-start) navigation", { deepLink });
    return navigateToDeepLink(deepLink);
  } catch (err) {
    addBreadcrumb("push", "initial lookup failed", { error: String(err) });
    return false;
  }
}
