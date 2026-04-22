"use client";

import Link from "next/link";
import clsx from "clsx";
import { useUnreadCount } from "@/hooks/use-notifications";

/**
 * Small notification badge for the top nav. Polls the API every 30 s for the
 * current unread count (see `useUnreadCount`) and renders a green pill next to
 * a bell icon. The whole thing is a `<Link>` so clicking it navigates to
 * `/store/notifications`.
 *
 * Behaviour:
 *   - Hidden count while loading the very first time — avoids a "0 → real"
 *     flicker on the dashboard.
 *   - Caps the displayed number at 99+ so the pill doesn't blow up the nav
 *     for users with a very noisy store (e.g. a new site during onboarding).
 *   - Announces the count to screen readers via `aria-label` on the link.
 */
export interface UnreadBadgeProps {
  /** Destination URL; defaults to the store portal inbox route. */
  href?: string;
  /** Optional className for the outer link — lets the nav size it. */
  className?: string;
}

export function UnreadBadge({ href = "/store/notifications", className }: UnreadBadgeProps) {
  const { data, isLoading } = useUnreadCount();
  const count = data ?? 0;
  const display = count > 99 ? "99+" : String(count);
  const ariaLabel =
    count === 0
      ? "Notifikationer — ingen ulæste"
      : `Notifikationer — ${count} ${count === 1 ? "ulæst" : "ulæste"}`;

  return (
    <Link
      href={href}
      aria-label={ariaLabel}
      className={clsx(
        "relative inline-flex items-center justify-center rounded-full p-2",
        "text-drs-gray hover:text-drs-gray hover:bg-[#fafaf8]",
        "focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-drs-green",
        "transition-colors",
        className,
      )}
    >
      <BellIcon />
      {!isLoading && count > 0 && (
        <span
          // Absolutely-positioned so the pill hugs the top-right of the bell
          // without distorting the nav's flex layout.
          className={clsx(
            "absolute -right-0.5 -top-0.5 inline-flex min-w-[18px] items-center justify-center",
            "rounded-full bg-drs-green px-1.5 py-0.5 text-[10px] font-bold leading-none text-white",
            "ring-2 ring-white",
          )}
          aria-hidden
        >
          {display}
        </span>
      )}
    </Link>
  );
}

/** 20px bell icon — matches the inbox header's design system. */
function BellIcon() {
  return (
    <svg
      width={20}
      height={20}
      viewBox="0 0 24 24"
      fill="none"
      stroke="currentColor"
      strokeWidth={2}
      strokeLinecap="round"
      strokeLinejoin="round"
      aria-hidden
    >
      <path d="M18 8A6 6 0 0 0 6 8c0 7-3 9-3 9h18s-3-2-3-9" />
      <path d="M13.73 21a2 2 0 0 1-3.46 0" />
    </svg>
  );
}
