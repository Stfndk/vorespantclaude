"use client";

import { useLogout, useTokenClaims } from "@/lib/auth/use-auth";

/**
 * Landing for users who are signed in but not yet provisioned.
 *
 * Two shapes of user arrive here:
 *
 *   - **Staff** — signed into the DRS workforce tenant but not yet a member
 *     of any `DRS_VorespPant_*` group. The token has zero roles, so every
 *     API call would 403. Rather than dump a cryptic error on a blank page,
 *     we explain what's missing and point them at the DRS-IT service desk.
 *   - **Store** — signed up through External ID but the profile completion
 *     flow hasn't finished — no `store_ids` / `role` custom claims. They
 *     need to finish profile setup (future task SCR-050/051).
 *
 * We detect which shape by inspecting the persona on the claims. Both get a
 * "log out" escape hatch because re-logging with a different identity is
 * often the fix (e.g. accidentally picked the wrong persona chip).
 */
export default function OnboardingRequiredPage() {
  const claims = useTokenClaims();
  const logout = useLogout();

  const isStaff = claims?.persona === "staff";
  const username = claims?.preferredUsername ?? claims?.name ?? "din konto";

  return (
    <main className="mx-auto max-w-lg px-6 py-16" aria-labelledby="onboarding-heading">
      <div className="rounded-drs bg-white p-8 shadow-md">
        <h1 id="onboarding-heading" className="font-display text-2xl text-drs-green-dark">
          Næsten klar
        </h1>

        {isStaff ? (
          <>
            <p className="mt-3 text-drs-gray">
              Du er logget ind som <strong>{username}</strong>, men din konto mangler
              adgang til Vores Pant. Du skal tilføjes til en af grupperne
              <span className="mx-1 inline-block rounded bg-drs-gray-light/30 px-1.5 font-mono text-sm">
                DRS_VorespPant_KS
              </span>
              ,
              <span className="mx-1 inline-block rounded bg-drs-gray-light/30 px-1.5 font-mono text-sm">
                DRS_VorespPant_TSG
              </span>
              ,
              <span className="mx-1 inline-block rounded bg-drs-gray-light/30 px-1.5 font-mono text-sm">
                DRS_VorespPant_Finance
              </span>
              eller
              <span className="mx-1 inline-block rounded bg-drs-gray-light/30 px-1.5 font-mono text-sm">
                DRS_VorespPant_IT
              </span>
              .
            </p>
            <p className="mt-3 text-drs-gray">
              Kontakt DRS IT via ServiceNow for at få tildelt rettigheder. Når
              gruppen er tilføjet skal du logge ud og ind igen, så der udstedes
              et nyt token.
            </p>
          </>
        ) : (
          <>
            <p className="mt-3 text-drs-gray">
              Vi mangler lidt flere oplysninger om din butik, før du kan tage
              Vores Pant i brug. Din butikschef eller købmand skal godkende din
              adgang og tilknytte dig én eller flere butikker.
            </p>
            <p className="mt-3 text-drs-gray">
              Du modtager en mail, så snart din konto er klar. Du kan også tage
              kontakt til DRS Kundeservice, hvis det tager længere end et par
              minutter.
            </p>
          </>
        )}

        <div className="mt-8 flex flex-col gap-3 sm:flex-row">
          <button
            type="button"
            onClick={() => logout()}
            className="rounded-drs bg-drs-green px-6 py-3 text-white transition hover:bg-drs-green-dark"
          >
            Log ud
          </button>
          <a
            href="mailto:kundeservice@dansk-retursystem.dk"
            className="rounded-drs border border-drs-green-dark bg-white px-6 py-3 text-center text-drs-green-dark transition hover:bg-drs-green/10"
          >
            Kontakt Kundeservice
          </a>
        </div>
      </div>
    </main>
  );
}
