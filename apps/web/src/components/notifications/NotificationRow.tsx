"use client";

import clsx from "clsx";
import Link from "next/link";
import type { NotificationItem } from "@/types/notifications";
import { formatRelativeDa } from "@/lib/format-relative";
import { NotificationIcon } from "./NotificationIcon";

/**
 * A single notification row. Structure mirrors `SCR-100-notifications-inbox.html`:
 * icon tile + body (title / description / meta) + unread indicator.
 *
 * Rendering contract:
 *   - Unread rows get a left green stripe and a green dot top-right.
 *   - Tap/click on the row: calls `onOpen(item)` — the page handler decides
 *     whether to follow `deepLink` and whether to call `markRead`. Decoupling
 *     keeps this component a pure presentational unit.
 *   - When a `deepLink` is present the row is rendered as an `<a>` with a
 *     semantic role; when absent it's a `<button>` so screen readers still
 *     announce it as actionable.
 */
export interface NotificationRowProps {
  item: NotificationItem;
  onOpen: (item: NotificationItem) => void;
  /** Injected in tests to pin the clock; defaults to now. */
  now?: Date;
}

const categoryLabels: Record<string, { label: string; tone: "crit" | "warn" | "info" | "neutral" }> = {
  alarmer: { label: "ALARM", tone: "crit" },
  godkendelser: { label: "GODKENDELSE", tone: "warn" },
  afhentninger: { label: "AFHENTNING", tone: "info" },
  rapporter: { label: "RAPPORT", tone: "neutral" },
  personale: { label: "PERSONALE", tone: "neutral" },
  service: { label: "SERVICE", tone: "neutral" },
  beskeder: { label: "BESKED", tone: "info" },
};

const toneClass: Record<"crit" | "warn" | "info" | "neutral", string> = {
  crit: "text-[#c0392b]",
  warn: "text-drs-orange",
  info: "text-drs-blue",
  neutral: "text-drs-gray-light",
};

export function NotificationRow({ item, onOpen, now }: NotificationRowProps) {
  const unread = item.readUtc === null;
  const cat = categoryLabels[item.category] ?? { label: item.category.toUpperCase(), tone: "neutral" };

  // Composed class: base card + unread left stripe. `relative` anchors the
  // unread dot. Keyboard focus visible for a11y.
  const classes = clsx(
    "relative flex gap-3 rounded-drs bg-white p-3.5 shadow-[0_1px_2px_rgba(87,87,86,0.04)]",
    "border-l-[3px] border-transparent transition-colors",
    "hover:bg-[#fafaf8] focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-drs-green",
    unread && "border-l-drs-green",
    // Keep the whole row clickable — no text-selection flicker on click.
    "cursor-pointer text-left",
  );

  const body = (
    <>
      <NotificationIcon category={item.category} severity={item.severity} />
      <div className="min-w-0 flex-1">
        <div className="text-[14px] font-bold leading-[1.35] tracking-[-0.005em] text-drs-gray">
          {item.title}
        </div>
        {item.body && (
          <div className="mt-[3px] text-[13px] leading-[1.45] text-[#7a7a79]">{item.body}</div>
        )}
        <div className="mt-2 flex flex-wrap items-center gap-2.5 text-[11px] text-drs-gray-light">
          <span className={clsx("font-bold uppercase tracking-[0.05em]", toneClass[cat.tone])}>
            {cat.label}
          </span>
          <span>{formatRelativeDa(item.createdUtc, now)}</span>
          {item.storeId && <span>{item.storeId}</span>}
        </div>
      </div>
      {unread && (
        <span
          aria-label="Ulæst"
          className="absolute right-4 top-4 h-2 w-2 rounded-full bg-drs-green"
        />
      )}
    </>
  );

  // Links when deep-link present so middle-click / Cmd-click open a new tab.
  if (item.deepLink) {
    return (
      <Link
        href={item.deepLink}
        onClick={() => onOpen(item)}
        className={classes}
        aria-label={`${item.title} — ${unread ? "ulæst" : "læst"}`}
      >
        {body}
      </Link>
    );
  }

  return (
    <button
      type="button"
      onClick={() => onOpen(item)}
      className={clsx(classes, "w-full")}
      aria-label={`${item.title} — ${unread ? "ulæst" : "læst"}`}
    >
      {body}
    </button>
  );
}
