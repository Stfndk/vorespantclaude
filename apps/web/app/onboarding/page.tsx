import { redirect } from "next/navigation";

/**
 * `/onboarding` — lands the user on the first step by default.
 *
 * We keep the canonical route structure `/onboarding/cvr` so the step is
 * identifiable from the URL; this redirect keeps bare `/onboarding` working
 * in case a deep link or old email survives.
 */
export default function OnboardingIndexPage() {
  redirect("/onboarding/cvr");
}
