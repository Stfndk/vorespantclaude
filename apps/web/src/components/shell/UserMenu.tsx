"use client";

import { useEffect, useRef, useState } from "react";
import clsx from "clsx";
import { useActiveAccount, useLogout, useTokenClaims } from "@/lib/auth/use-auth";
import { useActiveContext } from "@/stores/active-context";

/**
 * Header user menu — avatar + name + sign-out.
 *
 * Renders a circular initials avatar with the signed-in user's display name
 * beside it. Clicking the avatar opens a small dropdown with a "Log ud"
 * button. The dropdown:
 *   - Closes on outside-click (document mousedown listener).
 *   - Closes on Escape.
 *   - Returns focus to the toggle button when closed via keyboard.
 *
 * Rendered only when signed-in; the shell parent guards with `RequireAuth`
 * so we can assume an active account here.
 */
export function UserMenu() {
  const account = useActiveAccount();
  const claims = useTokenClaims();
  const logout = useLogout();
  const reset = useActiveContext((s) => s.reset);
  const [open, setOpen] = useState(false);
  const buttonRef = useRef<HTMLButtonElement>(null);
  const menuRef = useRef<HTMLDivElement>(null);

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

  if (!account) return null;

  const displayName = claims?.name ?? account.name ?? account.username ?? "Bruger";
  const initials = initialsOf(displayName);
  const subtitle = claims?.persona === "staff" ? roleSubtitle(claims.roles) : claims?.storeRole ?? null;

  async function handleLogout() {
    setOpen(false);
    // Clear the active scope before MSAL redirects away — avoids stale state
    // showing briefly on the post-login return.
    reset();
    await logout();
  }

  return (
    <div className="relative">
      <button
        ref={buttonRef}
        type="button"
        onClick={() => setOpen((v) => !v)}
        aria-haspopup="menu"
        aria-expanded={open}
        aria-label={`Brugermenu for ${displayName}`}
        className="flex items-center gap-2 rounded-drs border border-transparent px-2 py-1 transition hover:border-drs-gray-light focus:outline-none focus-visible:ring-2 focus-visible:ring-drs-green"
      >
        <span
          aria-hidden
          className="flex h-9 w-9 items-center justify-center rounded-full bg-drs-green text-sm font-medium text-white"
        >
          {initials}
        </span>
        <span className="hidden flex-col items-start text-left sm:flex">
          <span className="max-w-[160px] truncate text-sm font-medium text-drs-gray">{displayName}</span>
          {subtitle && (
            <span className="max-w-[160px] truncate text-xs text-drs-gray-light">{subtitle}</span>
          )}
        </span>
      </button>

      {open && (
        <div
          ref={menuRef}
          role="menu"
          aria-label="Brugermenu"
          className="absolute right-0 z-50 mt-2 w-60 rounded-drs border border-drs-gray-light bg-white p-1 shadow-lg"
        >
          <div className="px-3 py-2">
            <p className="truncate text-sm font-medium text-drs-gray">{displayName}</p>
            <p className="truncate text-xs text-drs-gray-light">{account.username}</p>
          </div>
          <div className="my-1 h-px bg-drs-gray-light/40" />
          <button
            type="button"
            role="menuitem"
            onClick={handleLogout}
            className={clsx(
              "block w-full rounded px-3 py-2 text-left text-sm text-drs-gray transition",
              "hover:bg-drs-green/10 focus:outline-none focus-visible:bg-drs-green/10",
            )}
          >
            Log ud
          </button>
        </div>
      )}
    </div>
  );
}

function initialsOf(name: string): string {
  const parts = name.trim().split(/\s+/).filter(Boolean);
  if (parts.length === 0) return "?";
  if (parts.length === 1) return parts[0].slice(0, 2).toUpperCase();
  return (parts[0][0] + parts[parts.length - 1][0]).toUpperCase();
}

function roleSubtitle(roles: readonly string[]): string | null {
  if (roles.length === 0) return null;
  if (roles.length === 1) return roles[0];
  return `${roles.length} roller`;
}
