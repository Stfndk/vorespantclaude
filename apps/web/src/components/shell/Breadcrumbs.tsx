"use client";

import Link from "next/link";
import clsx from "clsx";
import type { Crumb } from "@/lib/shell/breadcrumbs";

/**
 * Props for {@link Breadcrumbs}.
 */
export interface BreadcrumbsProps {
  /** Pre-computed breadcrumb trail from `computeBreadcrumbs`. */
  crumbs: readonly Crumb[];
  /** Optional extra classes for the root `<nav>`. */
  className?: string;
}

/**
 * Accessible breadcrumb trail rendered in the TopBar.
 *
 * Renders an ordered list inside a `<nav aria-label="Brødkrumme">` with a
 * slash separator between items. The final crumb is announced as the current
 * page via `aria-current="page"` and rendered as plain text instead of a link.
 *
 * Intentional choices:
 *   - Uses the Danish label "Brødkrumme" for the aria-label so screen readers
 *     match the rest of the UI language.
 *   - Truncates individual crumbs with `truncate` + `max-w-[180px]` so a long
 *     segment (e.g. a store name) doesn't push the whole bar onto two lines
 *     at narrow widths.
 */
export function Breadcrumbs({ crumbs, className }: BreadcrumbsProps) {
  if (crumbs.length === 0) return null;
  return (
    <nav
      aria-label="Brødkrumme"
      className={clsx("text-sm text-drs-gray", className)}
    >
      <ol className="flex flex-wrap items-center gap-1">
        {crumbs.map((crumb, i) => {
          const isLast = i === crumbs.length - 1;
          return (
            <li key={`${crumb.label}-${i}`} className="flex items-center gap-1">
              {i > 0 && (
                <span aria-hidden className="text-drs-gray-light">
                  /
                </span>
              )}
              {isLast || !crumb.href ? (
                <span
                  aria-current={isLast ? "page" : undefined}
                  className={clsx(
                    "max-w-[220px] truncate",
                    isLast && "font-medium text-drs-gray",
                  )}
                >
                  {crumb.label}
                </span>
              ) : (
                <Link
                  href={crumb.href}
                  className="max-w-[220px] truncate rounded transition hover:text-drs-green-dark focus:outline-none focus-visible:ring-2 focus-visible:ring-drs-green"
                >
                  {crumb.label}
                </Link>
              )}
            </li>
          );
        })}
      </ol>
    </nav>
  );
}
