"use client";

import { useEffect, useMemo, useState } from "react";
import { toast } from "sonner";
import {
  NOTIFICATION_CATEGORY_LABELS,
  NOTIFICATION_CHANNEL_LABELS,
  NOTIFICATION_PREFERENCE_CATEGORIES,
  type NotificationPreference,
  type NotificationPreferenceCategory,
} from "@/types/notifications";
import {
  useNotificationPreferences,
  useUpdateNotificationPreferences,
} from "@/hooks/use-notification-preferences";

/**
 * SCR-101 — GAP-007 notification preferences matrix.
 *
 * The matrix has six rows (one per GAP-007 category), with these columns:
 *   - master toggle (Enabled)
 *   - four channel checkboxes (in-app, email, sms, push) — in-app is locked
 *     to match the category's master toggle, per the server contract
 *   - minimum severity dropdown (info / warning / critical)
 *   - quiet hours pair (both set or both null)
 *
 * Server-side validation mirrors the quiet-hours invariant; the client
 * re-asserts so the user sees the field-level error before hitting the wire.
 *
 * A single "Gem" button commits the whole matrix — there's no per-cell
 * autosave. This matches the design rationale from the create-ui phase: the
 * user expects an explicit save button in a settings screen, and bulk
 * updates keep the server idempotent.
 */

const SEVERITIES = ["info", "warning", "critical"] as const;
const CHANNELS_EDITABLE = ["email", "sms", "push"] as const;

const SEVERITY_LABELS: Record<(typeof SEVERITIES)[number], string> = {
  info: "Alle (info+)",
  warning: "Advarsler (warning+)",
  critical: "Kun kritiske",
};

/**
 * Server sometimes returns categories we don't yet render, and vice-versa.
 * We project the server response onto the frozen GAP-007 category order so
 * the UI stays predictable — missing categories get a sensible default row.
 */
function padMatrix(remote: NotificationPreference[]): NotificationPreference[] {
  const byCategory = new Map(remote.map((pref) => [pref.category, pref]));
  return NOTIFICATION_PREFERENCE_CATEGORIES.map((category) => {
    const existing = byCategory.get(category);
    if (existing) return existing;
    return {
      category,
      enabled: true,
      channels: ["inapp"],
      minimumSeverity: "info",
      quietHoursStart: null,
      quietHoursEnd: null,
    };
  });
}

export function PreferencesMatrix() {
  const query = useNotificationPreferences();
  const mutation = useUpdateNotificationPreferences();

  const [rows, setRows] = useState<NotificationPreference[]>([]);
  const [errors, setErrors] = useState<Record<string, string>>({});

  const baseline = useMemo(() => (query.data ? padMatrix(query.data) : []), [query.data]);

  useEffect(() => {
    if (baseline.length) setRows(baseline);
  }, [baseline]);

  const dirty = useMemo(() => JSON.stringify(rows) !== JSON.stringify(baseline), [rows, baseline]);

  const updateRow = (
    category: NotificationPreferenceCategory,
    patch: Partial<NotificationPreference>,
  ) => {
    setRows((prev) => prev.map((row) => (row.category === category ? { ...row, ...patch } : row)));
    setErrors((prev) => {
      if (!prev[category]) return prev;
      const next = { ...prev };
      delete next[category];
      return next;
    });
  };

  const toggleChannel = (
    category: NotificationPreferenceCategory,
    channel: (typeof CHANNELS_EDITABLE)[number],
  ) => {
    setRows((prev) =>
      prev.map((row) => {
        if (row.category !== category) return row;
        const has = row.channels.includes(channel);
        const channels = has
          ? row.channels.filter((c) => c !== channel)
          : [...row.channels, channel];
        return { ...row, channels };
      }),
    );
  };

  const onSave = async () => {
    // Re-assert the quiet-hours invariant up front — server would reject anyway,
    // but inline errors are friendlier than a toast.
    const fieldErrors: Record<string, string> = {};
    for (const row of rows) {
      const startSet = row.quietHoursStart !== null && row.quietHoursStart !== "";
      const endSet = row.quietHoursEnd !== null && row.quietHoursEnd !== "";
      if (startSet !== endSet) {
        fieldErrors[row.category] = "Sæt både start og slut, eller lad begge være tomme.";
      } else if (startSet && !/^([01]\d|2[0-3]):[0-5]\d$/.test(row.quietHoursStart!)) {
        fieldErrors[row.category] = "Start skal være formatet HH:mm.";
      } else if (endSet && !/^([01]\d|2[0-3]):[0-5]\d$/.test(row.quietHoursEnd!)) {
        fieldErrors[row.category] = "Slut skal være formatet HH:mm.";
      }
    }
    setErrors(fieldErrors);
    if (Object.keys(fieldErrors).length > 0) {
      toast.error("Tjek stille tider — nogle rækker mangler et tidsformat.");
      return;
    }

    // Normalise: "inapp" is always in channels when enabled; empty strings → null.
    const payload: NotificationPreference[] = rows.map((row) => {
      const channels = new Set(row.channels.filter((c) => c !== "inapp"));
      if (row.enabled) channels.add("inapp");
      return {
        ...row,
        channels: Array.from(channels),
        quietHoursStart: row.quietHoursStart === "" ? null : row.quietHoursStart,
        quietHoursEnd: row.quietHoursEnd === "" ? null : row.quietHoursEnd,
      };
    });

    try {
      await mutation.mutateAsync(payload);
      toast.success("Dine notifikationsindstillinger er gemt.");
    } catch (err) {
      toast.error(
        (err as Error).message ?? "Kunne ikke gemme indstillingerne. Prøv igen.",
      );
    }
  };

  if (query.isLoading) {
    return (
      <div aria-busy="true" className="space-y-2">
        {[0, 1, 2, 3, 4, 5].map((i) => (
          <div key={i} className="h-12 animate-pulse rounded-lg bg-drs-page" />
        ))}
      </div>
    );
  }

  if (query.error) {
    return (
      <p role="alert" className="rounded-md border border-[#c0392b]/40 bg-[#fce4e0] p-3 text-sm text-[#c0392b]">
        Kunne ikke indlæse notifikationsindstillinger. Prøv igen om lidt.
      </p>
    );
  }

  return (
    <div className="space-y-5">
      <div className="overflow-x-auto rounded-drs border border-drs-gray-light/40 bg-white">
        <table className="min-w-full text-left text-sm">
          <thead className="bg-drs-page text-xs uppercase tracking-widest text-drs-gray-light">
            <tr>
              <th scope="col" className="px-4 py-3">
                Kategori
              </th>
              <th scope="col" className="px-3 py-3 text-center">
                Aktiv
              </th>
              {CHANNELS_EDITABLE.map((channel) => (
                <th key={channel} scope="col" className="px-3 py-3 text-center">
                  {NOTIFICATION_CHANNEL_LABELS[channel]}
                </th>
              ))}
              <th scope="col" className="px-3 py-3">
                Min. niveau
              </th>
              <th scope="col" className="px-3 py-3">
                Stille tid
              </th>
            </tr>
          </thead>
          <tbody>
            {rows.map((row) => {
              const category = row.category as NotificationPreferenceCategory;
              const rowError = errors[row.category];
              return (
                <tr key={row.category} className="border-t border-drs-gray-light/30 align-top">
                  <th scope="row" className="px-4 py-3 font-semibold text-drs-gray">
                    {NOTIFICATION_CATEGORY_LABELS[category] ?? row.category}
                  </th>
                  <td className="px-3 py-3 text-center">
                    <label className="inline-flex cursor-pointer items-center">
                      <input
                        type="checkbox"
                        className="sr-only"
                        checked={row.enabled}
                        onChange={(e) => updateRow(category, { enabled: e.target.checked })}
                      />
                      <span
                        aria-hidden
                        className={[
                          "relative h-5 w-9 rounded-full transition-colors",
                          row.enabled ? "bg-drs-green" : "bg-drs-gray-light/60",
                        ].join(" ")}
                      >
                        <span
                          className={[
                            "absolute top-0.5 h-4 w-4 rounded-full bg-white transition-transform",
                            row.enabled ? "left-4" : "left-0.5",
                          ].join(" ")}
                        />
                      </span>
                      <span className="sr-only">
                        {row.enabled ? "Aktiveret" : "Deaktiveret"}
                      </span>
                    </label>
                  </td>
                  {CHANNELS_EDITABLE.map((channel) => (
                    <td key={channel} className="px-3 py-3 text-center">
                      <input
                        type="checkbox"
                        disabled={!row.enabled}
                        checked={row.channels.includes(channel)}
                        onChange={() => toggleChannel(category, channel)}
                        aria-label={`${NOTIFICATION_CHANNEL_LABELS[channel]} for ${NOTIFICATION_CATEGORY_LABELS[category] ?? row.category}`}
                        className="h-4 w-4 rounded border-drs-gray-light text-drs-green focus:ring-drs-green"
                      />
                    </td>
                  ))}
                  <td className="px-3 py-3">
                    <select
                      disabled={!row.enabled}
                      value={row.minimumSeverity}
                      onChange={(e) => updateRow(category, { minimumSeverity: e.target.value })}
                      className="w-full rounded-drs border border-drs-gray-light bg-white px-2 py-1.5 text-sm text-drs-gray focus:border-drs-green focus:outline-none focus:ring-2 focus:ring-drs-green/30 disabled:bg-drs-page"
                    >
                      {SEVERITIES.map((severity) => (
                        <option key={severity} value={severity}>
                          {SEVERITY_LABELS[severity]}
                        </option>
                      ))}
                    </select>
                  </td>
                  <td className="px-3 py-3">
                    <div className="flex items-center gap-1">
                      <input
                        type="time"
                        disabled={!row.enabled}
                        value={row.quietHoursStart ?? ""}
                        onChange={(e) =>
                          updateRow(category, {
                            quietHoursStart: e.target.value || null,
                          })
                        }
                        aria-label={`Stille tid start for ${NOTIFICATION_CATEGORY_LABELS[category] ?? row.category}`}
                        className="w-24 rounded-drs border border-drs-gray-light px-2 py-1 text-sm focus:border-drs-green focus:outline-none focus:ring-2 focus:ring-drs-green/30 disabled:bg-drs-page"
                      />
                      <span aria-hidden className="text-drs-gray-light">
                        –
                      </span>
                      <input
                        type="time"
                        disabled={!row.enabled}
                        value={row.quietHoursEnd ?? ""}
                        onChange={(e) =>
                          updateRow(category, {
                            quietHoursEnd: e.target.value || null,
                          })
                        }
                        aria-label={`Stille tid slut for ${NOTIFICATION_CATEGORY_LABELS[category] ?? row.category}`}
                        className="w-24 rounded-drs border border-drs-gray-light px-2 py-1 text-sm focus:border-drs-green focus:outline-none focus:ring-2 focus:ring-drs-green/30 disabled:bg-drs-page"
                      />
                    </div>
                    {rowError && (
                      <p role="alert" className="mt-1 text-xs text-[#c0392b]">
                        {rowError}
                      </p>
                    )}
                  </td>
                </tr>
              );
            })}
          </tbody>
        </table>
      </div>

      <footer className="flex items-center justify-between">
        <p className="text-xs text-drs-gray-light">
          Stille tider gælder i Europe/Copenhagen. Kritiske notifikationer
          leveres altid, uanset disse indstillinger.
        </p>
        <button
          type="button"
          onClick={onSave}
          disabled={!dirty || mutation.isPending}
          className="rounded-drs bg-drs-green-dark px-6 py-2.5 text-sm font-semibold text-white shadow-sm transition-colors hover:bg-drs-green focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-drs-green focus-visible:ring-offset-2 disabled:cursor-not-allowed disabled:opacity-60"
        >
          {mutation.isPending ? "Gemmer …" : "Gem indstillinger"}
        </button>
      </footer>
    </div>
  );
}
