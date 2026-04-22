"use client";

import { useEffect, useMemo, useRef, useState } from "react";
import clsx from "clsx";
import { useTokenClaims } from "@/lib/auth/use-auth";
import { useActiveContext } from "@/stores/active-context";
import type { NavSection } from "@/lib/shell/nav-config";

/**
 * Props for {@link ContextSwitcher}.
 */
export interface ContextSwitcherProps {
  /** Which section the user is currently in — decides whether to show the store or region picker. */
  section: NavSection;
}

/**
 * Dropdown in the top bar that lets multi-scope users pick which store,
 * region, or chain they're currently viewing.
 *
 * Visibility rules (driven by `section` + token claims):
 *   - `store` — shown when a user has 2+ stores on their token; picks the
 *     active store for `/store/**` pages.
 *   - `regional` — placeholder; a future `regionIds` claim will drive this.
 *   - `hq` — placeholder; chain-level switching for multi-chain Hovedkontor.
 *   - `drs` — always hidden (DRS staff operate tenant-wide).
 *
 * Empty states collapse the switcher to an unobtrusive inline label so the
 * top bar stays tidy for single-scope users.
 */
export function ContextSwitcher({ section }: ContextSwitcherProps) {
  const claims = useTokenClaims();
  const activeStoreId = useActiveContext((s) => s.activeStoreId);
  const setActiveStore = useActiveContext((s) => s.setActiveStore);
  const [open, setOpen] = useState(false);
  const buttonRef = useRef<HTMLButtonElement>(null);
  const menuRef = useRef<HTMLDivElement>(null);

  // Default the active store to the first on the token when unset. This
  // runs once on mount + whenever the claims change (e.g. re-login with a
  // different account). Centralised here so every scoped query starts from
  // a valid id.
  const storeIds = claims?.storeIds ?? [];
  useEffect(() => {
    if (!activeStoreId && storeIds.length > 0) {
      setActiveStore(storeIds[0]);
    }
  }, [activeStoreId, storeIds, setActiveStore]);

  useEffect(() => {
    if (!open) return;
    const onDocClick = (e: MouseEvent) => {
      if (!menuRef.current?.contains(e.target as Node) && !buttonRef.current?.contains(e.target as Node)) {
        setOpen(false);
      }
    };
    const onKey = (e: KeyboardEvent) => {
      if (e.key === "Escape") {
        setOpen(false);
        buttonRef.current?.focus();
      }
    };
    document.addEventListener("mousedown", onDocClick);
    document.addEventListener("keydown", onKey);
    return () => {
      document.removeEventListener("mousedown", onDocClick);
      document.removeEventListener("keydown", onKey);
    };
  }, [open]);

  const showForStore = section === "store" && storeIds.length >= 2;
  const showLabelOnly = useMemo(() => {
    if (section === "drs") return false;
    if (section === "store") return storeIds.length === 1;
    return false;
  }, [section, storeIds.length]);

  if (showForStore) {
    const current = activeStoreId ?? storeIds[0];
    return (
      <div className="relative">
        <button
          ref={buttonRef}
          type="button"
          onClick={() => setOpen((v) => !v)}
          aria-haspopup="listbox"
          aria-expanded={open}
          aria-label="Vælg butik"
          className={clsx(
            "flex items-center gap-2 rounded-drs border border-drs-gray-light bg-white px-3 py-1.5 text-sm text-drs-gray transition",
            "hover:border-drs-green-dark focus:outline-none focus-visible:ring-2 focus-visible:ring-drs-green",
          )}
        >
          <span className="text-drs-gray-light">Butik:</span>
          <span className="font-medium">{current}</span>
          <ChevronDown />
        </button>
        {open && (
          <div
            ref={menuRef}
            role="listbox"
            aria-label="Butikker"
            className="absolute left-0 z-50 mt-2 max-h-72 w-64 overflow-auto rounded-drs border border-drs-gray-light bg-white p-1 shadow-lg"
          >
            {storeIds.map((id) => {
              const active = id === current;
              return (
                <button
                  key={id}
                  type="button"
                  role="option"
                  aria-selected={active}
                  onClick={() => {
                    setActiveStore(id);
                    setOpen(false);
                  }}
                  className={clsx(
                    "block w-full rounded px-3 py-2 text-left text-sm transition",
                    active
                      ? "bg-drs-green/10 font-medium text-drs-green-dark"
                      : "text-drs-gray hover:bg-drs-green/5",
                  )}
                >
                  {id}
                </button>
              );
            })}
          </div>
        )}
      </div>
    );
  }

  if (showLabelOnly && storeIds[0]) {
    return (
      <span className="text-sm text-drs-gray-light">
        Butik: <span className="font-medium text-drs-gray">{storeIds[0]}</span>
      </span>
    );
  }

  return null;
}

function ChevronDown() {
  return (
    <svg
      aria-hidden
      width="14"
      height="14"
      viewBox="0 0 24 24"
      fill="none"
      stroke="currentColor"
      strokeWidth="2"
      strokeLinecap="round"
      strokeLinejoin="round"
    >
      <polyline points="6 9 12 15 18 9" />
    </svg>
  );
}
