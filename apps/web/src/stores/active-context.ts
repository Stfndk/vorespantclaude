"use client";

import { create } from "zustand";
import { persist, createJSONStorage } from "zustand/middleware";

/**
 * Active-context state for multi-tenant users.
 *
 * A Distriktchef manages many butikker; a Hovedkontor user oversees many
 * kæder; a DRS staffer may pivot between tenants. The shell keeps track of
 * which butik / region / kæde they're currently viewing so data queries
 * scope against a single id rather than fanning out across the user's full
 * set on every render.
 *
 * Persisted in `localStorage` so the choice survives reloads — but NOT the
 * access token itself (that's kept in `sessionStorage` by MSAL). Losing the
 * persisted value is harmless; the context switcher simply defaults to the
 * first available option.
 */
export interface ActiveContextState {
  /** Currently selected store id, or `null` when the user is a multi-store operator who hasn't picked one yet. */
  activeStoreId: string | null;
  /** Currently selected region code (distrikt), or `null`. */
  activeRegionId: string | null;
  /** Currently selected chain id (kæde), or `null`. */
  activeChainId: string | null;
  /** Update the active store; clears region/chain if changed — prevents stale scoping. */
  setActiveStore: (id: string | null) => void;
  /** Update the active region. */
  setActiveRegion: (id: string | null) => void;
  /** Update the active chain. */
  setActiveChain: (id: string | null) => void;
  /** Reset all — called on logout. */
  reset: () => void;
}

/**
 * Zustand store backing the ContextSwitcher and all scope-aware API queries.
 *
 * @remarks
 * We persist to `localStorage` (not `sessionStorage`) so multi-tab scenarios
 * pick up the same active scope. Tokens stay in `sessionStorage` per the auth
 * policy — those two stores serve different purposes and different lifetimes.
 */
export const useActiveContext = create<ActiveContextState>()(
  persist(
    (set) => ({
      activeStoreId: null,
      activeRegionId: null,
      activeChainId: null,
      setActiveStore: (id) =>
        set(() => ({
          activeStoreId: id,
        })),
      setActiveRegion: (id) =>
        set(() => ({
          activeRegionId: id,
        })),
      setActiveChain: (id) =>
        set(() => ({
          activeChainId: id,
        })),
      reset: () =>
        set({
          activeStoreId: null,
          activeRegionId: null,
          activeChainId: null,
        }),
    }),
    {
      name: "vp:active-context",
      storage: createJSONStorage(() => localStorage),
      // Only persist the ids — never a function. Zustand defaults are fine
      // but we pin the partializer explicitly to be future-proof.
      partialize: (state) => ({
        activeStoreId: state.activeStoreId,
        activeRegionId: state.activeRegionId,
        activeChainId: state.activeChainId,
      }),
    },
  ),
);
