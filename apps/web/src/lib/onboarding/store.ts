"use client";

import { create } from "zustand";
import { persist, createJSONStorage } from "zustand/middleware";
import type {
  CvrLookupResult,
  OnboardingState,
  StaffInviteDraft,
  StoreProfileDraft,
} from "@/types/onboarding";

/**
 * Zustand store powering the JRN-006 onboarding wizard (SCR-050..053).
 *
 * State lives in sessionStorage so a refresh in the middle of the flow
 * doesn't lose progress, but closing the tab fully wipes it — onboarding
 * is a one-shot flow, not a resumable-across-sessions form. If the backend
 * finally returns 200 from `POST /api/v1/profile/onboarding` (unblocks when
 * COMP-007 TASK-002 lands the Graph invite adapter), the `completed` flag
 * stays true so the wizard never replays.
 *
 * We intentionally do not pull the wizard state into URL search params —
 * CVR numbers and staff emails shouldn't survive being copy-pasted from the
 * address bar.
 */

/** Mutations we expose to the wizard screens. Pure state transitions; no network here. */
export interface OnboardingActions {
  setCvrResult: (result: CvrLookupResult | null) => void;
  setProfile: (profile: StoreProfileDraft | null) => void;
  setInvites: (invites: StaffInviteDraft[]) => void;
  addInvite: (invite: StaffInviteDraft) => void;
  removeInvite: (id: string) => void;
  markCompleted: () => void;
  reset: () => void;
}

const initialState: OnboardingState = {
  cvrResult: null,
  profile: null,
  invites: [],
  completed: false,
  startedUtc: null,
};

export const useOnboardingStore = create<OnboardingState & OnboardingActions>()(
  persist(
    (set) => ({
      ...initialState,

      setCvrResult: (cvrResult) =>
        set((state) => ({
          cvrResult,
          // Record the start timestamp the moment the user confirms a CVR —
          // used for the "opretter butik siden X" copy on SCR-053.
          startedUtc:
            state.startedUtc ??
            (cvrResult ? new Date().toISOString() : null),
        })),

      setProfile: (profile) => set({ profile }),

      setInvites: (invites) => set({ invites }),

      addInvite: (invite) =>
        set((state) => ({ invites: [...state.invites, invite] })),

      removeInvite: (id) =>
        set((state) => ({ invites: state.invites.filter((i) => i.id !== id) })),

      markCompleted: () => set({ completed: true }),

      reset: () => set({ ...initialState }),
    }),
    {
      name: "vorespant.onboarding.v1",
      // sessionStorage, not localStorage — preview note above.
      storage: createJSONStorage(() =>
        typeof window !== "undefined"
          ? window.sessionStorage
          : // SSR shim so Next.js can import this module during render; the
            // hydration mismatch protection below swaps back in real storage.
            ({
              getItem: () => null,
              setItem: () => undefined,
              removeItem: () => undefined,
            }),
      ),
      // Only persist state, never functions.
      partialize: (state): OnboardingState => ({
        cvrResult: state.cvrResult,
        profile: state.profile,
        invites: state.invites,
        completed: state.completed,
        startedUtc: state.startedUtc,
      }),
      // When storage format changes we'd bump the `name` suffix rather than
      // migrating — onboarding is a one-shot flow; cross-version migration is
      // not worth the complexity.
    },
  ),
);

/** Which step to surface next based on current state — centralised so every screen agrees. */
export type OnboardingStep = "cvr" | "profile" | "staff" | "complete";

/**
 * Compute the user's current onboarding step from the store state.
 *
 * `cvr` — no CVR confirmed yet.
 * `profile` — CVR confirmed, profile not filled.
 * `staff` — profile filled, still on invites step.
 * `complete` — onboarding submitted (or 501'd gracefully).
 */
export function deriveOnboardingStep(state: OnboardingState): OnboardingStep {
  if (state.completed) return "complete";
  if (!state.cvrResult) return "cvr";
  if (!state.profile) return "profile";
  return "staff";
}
