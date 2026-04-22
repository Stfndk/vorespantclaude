"use client";

import type { OnboardingStep } from "@/lib/onboarding/store";

/**
 * Shared progress stepper for the four-step onboarding wizard
 * (SCR-050..053, JRN-006).
 *
 * Rendered at the top of every wizard screen so the user always sees where
 * they are in the flow. Matches the stepper layout in
 * `UI/designs/SCR-050-onboard-cvr.html` — a horizontal rail with the active
 * step in DRS green and completed steps in the darker variant.
 *
 * The stepper is a presentation-only component; step ordering and the
 * "is this step reachable?" rules live in `deriveOnboardingStep` inside the
 * Zustand store.
 */

const STEPS: { id: OnboardingStep; label: string; caption: string }[] = [
  { id: "cvr", label: "1", caption: "CVR-opslag" },
  { id: "profile", label: "2", caption: "Butiksprofil" },
  { id: "staff", label: "3", caption: "Inviter medarbejdere" },
  { id: "complete", label: "4", caption: "Afslut" },
];

export interface WizardStepperProps {
  /** The step currently visible on screen. */
  current: OnboardingStep;
}

export function WizardStepper({ current }: WizardStepperProps) {
  const currentIndex = STEPS.findIndex((s) => s.id === current);
  return (
    <nav aria-label="Trin i onboarding-guide" className="w-full">
      <ol className="flex items-start gap-2 md:gap-4">
        {STEPS.map((step, index) => {
          const state: StepState =
            index < currentIndex ? "done" : index === currentIndex ? "active" : "upcoming";
          return (
            <li key={step.id} className="flex flex-1 items-start gap-3">
              <Bubble state={state} label={step.label} />
              <div className="hidden min-w-0 flex-1 md:block">
                <p
                  className={[
                    "text-sm font-semibold",
                    state === "active"
                      ? "text-drs-green-dark"
                      : state === "done"
                        ? "text-drs-gray"
                        : "text-drs-gray-light",
                  ].join(" ")}
                >
                  {step.caption}
                </p>
                {index < STEPS.length - 1 && (
                  <div
                    aria-hidden
                    className={[
                      "mt-3 h-px w-full",
                      state === "done" ? "bg-drs-green-dark" : "bg-drs-gray-light/40",
                    ].join(" ")}
                  />
                )}
              </div>
            </li>
          );
        })}
      </ol>
    </nav>
  );
}

type StepState = "done" | "active" | "upcoming";

function Bubble({ state, label }: { state: StepState; label: string }) {
  const base =
    "flex h-9 w-9 shrink-0 items-center justify-center rounded-full border-2 text-sm font-bold transition-colors";
  const variant =
    state === "active"
      ? "border-drs-green bg-drs-green text-white shadow-md"
      : state === "done"
        ? "border-drs-green-dark bg-drs-green-dark text-white"
        : "border-drs-gray-light bg-white text-drs-gray-light";
  return (
    <span className={`${base} ${variant}`} aria-current={state === "active" ? "step" : undefined}>
      {state === "done" ? "✓" : label}
    </span>
  );
}
