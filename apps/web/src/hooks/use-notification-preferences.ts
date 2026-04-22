"use client";

import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import type { NotificationPreference } from "@/types/notifications";
import {
  fetchNotificationPreferences,
  updateNotificationPreferences,
} from "@/lib/notification-preferences-api";

/**
 * React Query wiring for GAP-007 notification preferences.
 *
 * SCR-101 uses `useNotificationPreferences()` to render the matrix and
 * `useUpdateNotificationPreferences()` to persist changes. Updates are sent
 * in bulk — the user clicks "Gem" once after toggling multiple checkboxes,
 * so we don't attempt per-cell optimism; instead we show a saving state on
 * the submit button and roll the cache forward on success.
 */

export const preferencesKeys = {
  all: ["notification-preferences"] as const,
  list: () => ["notification-preferences", "list"] as const,
};

/** Fetch the preferences matrix. Stale time aligned with settings screens — 60s. */
export function useNotificationPreferences() {
  return useQuery({
    queryKey: preferencesKeys.list(),
    queryFn: fetchNotificationPreferences,
    staleTime: 60_000,
  });
}

/**
 * Persist a full-matrix update. On success the cache is replaced with the
 * server's canonical return value so any server-side padding (e.g. default
 * channels filled in) is reflected in the UI immediately.
 */
export function useUpdateNotificationPreferences() {
  const qc = useQueryClient();
  return useMutation<NotificationPreference[], Error, NotificationPreference[]>({
    mutationFn: (prefs) => updateNotificationPreferences(prefs),
    onSuccess: (next) => {
      qc.setQueryData(preferencesKeys.list(), next);
    },
  });
}
