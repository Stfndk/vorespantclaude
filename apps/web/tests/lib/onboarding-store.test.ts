import { beforeEach, describe, expect, it } from "vitest";
import {
  deriveOnboardingStep,
  useOnboardingStore,
} from "@/lib/onboarding/store";
import type {
  CvrLookupResult,
  OnboardingState,
  StaffInviteDraft,
  StoreProfileDraft,
} from "@/types/onboarding";

/**
 * onboarding-store — Zustand wizard state for JRN-006 (SCR-050..053).
 *
 * The store is the only truth for wizard progress — every screen reads
 * and writes it. Regressions here would silently break the "refresh
 * doesn't lose progress" invariant, so each pure state transition is
 * covered plus the step-derivation matrix.
 */

const sampleCvr: CvrLookupResult = {
  cvr: "12345678",
  name: "Testbutik ApS",
  activeSince: "2019-01-01",
  address: "Testvej 1, 2100 København Ø",
  industry: "Dagligvarer",
  employeeCount: 12,
  navisionCustomerId: "NAV-42",
};

const sampleProfile: StoreProfileDraft = {
  displayName: "Testbutik Nørrebro",
  chainId: "coop",
  chainLabel: "Coop",
  phone: "12345678",
  contactEmail: "butik@example.dk",
  openingHours: "man–fre 8–20, lør–søn 9–18",
  rvmModels: ["T9", "T63"],
};

const sampleInvite: StaffInviteDraft = {
  id: "invite-1",
  name: "Mette Hansen",
  email: "mette@example.dk",
  role: "Butikspersonale",
};

describe("useOnboardingStore", () => {
  beforeEach(() => {
    // Reset between tests — the Zustand store module is a singleton.
    useOnboardingStore.getState().reset();
  });

  it("starts with empty state", () => {
    const state = useOnboardingStore.getState();
    expect(state.cvrResult).toBeNull();
    expect(state.profile).toBeNull();
    expect(state.invites).toEqual([]);
    expect(state.completed).toBe(false);
    expect(state.startedUtc).toBeNull();
  });

  it("setCvrResult records a startedUtc the first time", () => {
    useOnboardingStore.getState().setCvrResult(sampleCvr);
    const state = useOnboardingStore.getState();
    expect(state.cvrResult).toEqual(sampleCvr);
    expect(state.startedUtc).not.toBeNull();
    // Roughly now (within 5 seconds)
    expect(Date.now() - new Date(state.startedUtc!).getTime()).toBeLessThan(
      5_000,
    );
  });

  it("setCvrResult does not overwrite startedUtc on subsequent confirmations", () => {
    useOnboardingStore.getState().setCvrResult(sampleCvr);
    const firstStart = useOnboardingStore.getState().startedUtc;

    // Mutate again with a different CVR
    useOnboardingStore.getState().setCvrResult({ ...sampleCvr, cvr: "87654321" });
    expect(useOnboardingStore.getState().startedUtc).toBe(firstStart);
  });

  it("setCvrResult(null) while startedUtc is set leaves the timestamp intact", () => {
    useOnboardingStore.getState().setCvrResult(sampleCvr);
    const firstStart = useOnboardingStore.getState().startedUtc;
    useOnboardingStore.getState().setCvrResult(null);
    expect(useOnboardingStore.getState().cvrResult).toBeNull();
    expect(useOnboardingStore.getState().startedUtc).toBe(firstStart);
  });

  it("setProfile writes and clears the profile slice", () => {
    useOnboardingStore.getState().setProfile(sampleProfile);
    expect(useOnboardingStore.getState().profile).toEqual(sampleProfile);
    useOnboardingStore.getState().setProfile(null);
    expect(useOnboardingStore.getState().profile).toBeNull();
  });

  it("addInvite / removeInvite maintain the list", () => {
    const second: StaffInviteDraft = { ...sampleInvite, id: "invite-2", email: "ali@example.dk" };
    useOnboardingStore.getState().addInvite(sampleInvite);
    useOnboardingStore.getState().addInvite(second);
    expect(useOnboardingStore.getState().invites).toHaveLength(2);

    useOnboardingStore.getState().removeInvite("invite-1");
    expect(useOnboardingStore.getState().invites).toEqual([second]);
  });

  it("setInvites replaces the list wholesale", () => {
    useOnboardingStore.getState().addInvite(sampleInvite);
    useOnboardingStore.getState().setInvites([]);
    expect(useOnboardingStore.getState().invites).toEqual([]);
  });

  it("markCompleted flips the completed flag", () => {
    useOnboardingStore.getState().markCompleted();
    expect(useOnboardingStore.getState().completed).toBe(true);
  });

  it("reset wipes every slice back to the initial state", () => {
    useOnboardingStore.getState().setCvrResult(sampleCvr);
    useOnboardingStore.getState().setProfile(sampleProfile);
    useOnboardingStore.getState().addInvite(sampleInvite);
    useOnboardingStore.getState().markCompleted();

    useOnboardingStore.getState().reset();

    const state = useOnboardingStore.getState();
    expect(state.cvrResult).toBeNull();
    expect(state.profile).toBeNull();
    expect(state.invites).toEqual([]);
    expect(state.completed).toBe(false);
    expect(state.startedUtc).toBeNull();
  });
});

describe("deriveOnboardingStep", () => {
  const empty: OnboardingState = {
    cvrResult: null,
    profile: null,
    invites: [],
    completed: false,
    startedUtc: null,
  };

  it("returns 'cvr' for a fresh state", () => {
    expect(deriveOnboardingStep(empty)).toBe("cvr");
  });

  it("returns 'profile' once CVR is confirmed", () => {
    expect(
      deriveOnboardingStep({ ...empty, cvrResult: sampleCvr }),
    ).toBe("profile");
  });

  it("returns 'staff' once CVR + profile are filled", () => {
    expect(
      deriveOnboardingStep({
        ...empty,
        cvrResult: sampleCvr,
        profile: sampleProfile,
      }),
    ).toBe("staff");
  });

  it("returns 'complete' once completed flag is set, regardless of earlier slices", () => {
    expect(
      deriveOnboardingStep({ ...empty, completed: true }),
    ).toBe("complete");
    expect(
      deriveOnboardingStep({
        cvrResult: sampleCvr,
        profile: sampleProfile,
        invites: [sampleInvite],
        completed: true,
        startedUtc: new Date().toISOString(),
      }),
    ).toBe("complete");
  });
});
