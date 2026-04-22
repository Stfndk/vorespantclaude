"use client";

import { useMutation } from "@tanstack/react-query";
import type {
  CvrLookupResult,
  StaffInviteDraft,
  StoreProfileDraft,
} from "@/types/onboarding";
import { useOnboardingStore } from "@/lib/onboarding/store";
import {
  inviteStaff,
  lookupCvr,
  submitOnboarding,
} from "@/lib/onboarding/onboarding-api";

/**
 * React Query hooks for the onboarding wizard (JRN-006 / SCR-050..053).
 *
 * The wizard mutates Zustand-backed local state for CVR, profile, and
 * invites; these hooks are thin wrappers that call the backend stubs and
 * funnel results into the store.
 *
 * We deliberately don't cache CVR lookups — the user rarely re-looks up the
 * same CVR inside one session, and the DIS adapter is cheap.
 */

/**
 * Look up a Danish CVR number. On success, writes the result into the
 * wizard store so SCR-050 can pre-fill SCR-051.
 */
export function useCvrLookup() {
  const setCvrResult = useOnboardingStore((s) => s.setCvrResult);
  return useMutation<CvrLookupResult, Error, string>({
    mutationFn: (cvr) => lookupCvr(cvr),
    onSuccess: (result) => setCvrResult(result),
  });
}

/**
 * Submit the full wizard payload on SCR-052 ("Afslut og opret"). The hook
 * marks the store completed both on a real 200 AND on the "not implemented"
 * synthetic success — from the user's perspective the wizard is done
 * either way; the backend will backfill real state once Graph invites land.
 */
export interface SubmitOnboardingInput {
  cvr: CvrLookupResult;
  profile: StoreProfileDraft;
  invites: StaffInviteDraft[];
}

export function useSubmitOnboarding() {
  const markCompleted = useOnboardingStore((s) => s.markCompleted);
  return useMutation({
    mutationFn: (input: SubmitOnboardingInput) => submitOnboarding(input),
    onSuccess: (result) => {
      if (result.accepted) markCompleted();
    },
  });
}

/**
 * Invite a single colleague from SCR-052. Parallel to form add/remove; the
 * server can still 501 so callers check `notImplemented` to decide whether
 * to show a warning toast.
 */
export function useInviteStaff() {
  return useMutation({
    mutationFn: (invite: StaffInviteDraft) => inviteStaff(invite),
  });
}
