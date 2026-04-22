"use client";

import { useSearchParams } from "next/navigation";
import { useEffect, useState } from "react";
import { useLogin } from "@/lib/auth/use-auth";
import { useIsAuthenticated } from "@azure/msal-react";
import type { Persona } from "@/lib/auth/personas";

/**
 * Login screen (SCR-090).
 *
 * Two chips — "Butik" (store users, External ID) and "DRS-medarbejder"
 * (workforce SSO). Picking a chip kicks off `msal.loginRedirect` with the
 * persona + returnUrl encoded into the MSAL `state` parameter so the
 * `/auth-redirect` landing can send the user back to where they started.
 *
 * If the user lands here already signed in (e.g. a direct link after session
 * restore), we follow the `returnUrl` immediately rather than forcing another
 * login round-trip.
 */
export default function LoginPage() {
  const search = useSearchParams();
  const returnUrl = search?.get("returnUrl") ?? null;
  const login = useLogin();
  const isAuthed = useIsAuthenticated();
  const [submitting, setSubmitting] = useState<Persona | null>(null);
  const [error, setError] = useState<string | null>(null);

  useEffect(() => {
    if (isAuthed) {
      const safe = isSafeReturnUrl(returnUrl) ? returnUrl : "/";
      window.location.assign(safe);
    }
  }, [isAuthed, returnUrl]);

  async function go(persona: Persona) {
    setSubmitting(persona);
    setError(null);
    try {
      await login(persona, returnUrl);
    } catch (err) {
      setError((err as Error).message || "Login afbrudt. Prøv igen.");
      setSubmitting(null);
    }
  }

  return (
    <main
      className="mx-auto flex min-h-screen max-w-md flex-col justify-center px-6 py-12"
      aria-labelledby="login-heading"
    >
      <div className="rounded-drs bg-white p-8 shadow-md">
        <h1 id="login-heading" className="font-display text-3xl text-drs-green-dark">
          Log ind på Vores Pant
        </h1>
        <p className="mt-2 text-drs-gray">
          Vælg hvem du logger ind som. Dansk Retursystem-medarbejdere bruger deres
          DRS-konto; butikker bruger deres Vores Pant-konto.
        </p>

        <div className="mt-8 flex flex-col gap-3">
          <button
            type="button"
            aria-label="Log ind som butik"
            disabled={submitting !== null}
            onClick={() => go("store")}
            className="rounded-drs bg-drs-green px-6 py-3 text-white transition hover:bg-drs-green-dark disabled:cursor-not-allowed disabled:opacity-60"
          >
            {submitting === "store" ? "Viderestiller…" : "Fortsæt som butik"}
          </button>
          <button
            type="button"
            aria-label="Log ind som DRS-medarbejder"
            disabled={submitting !== null}
            onClick={() => go("staff")}
            className="rounded-drs border border-drs-green-dark bg-white px-6 py-3 text-drs-green-dark transition hover:bg-drs-green/10 disabled:cursor-not-allowed disabled:opacity-60"
          >
            {submitting === "staff" ? "Viderestiller…" : "Fortsæt som DRS-medarbejder"}
          </button>
        </div>

        {error && (
          <p
            role="alert"
            className="mt-6 rounded-drs border border-[color:var(--color-error,#c0392b)] bg-red-50 px-4 py-3 text-sm text-[color:var(--color-error,#c0392b)]"
          >
            {error}
          </p>
        )}

        <p className="mt-8 text-xs text-drs-gray-light">
          Har du problemer med at logge ind? Kontakt DRS Kundeservice på{" "}
          <a className="underline" href="mailto:kundeservice@dansk-retursystem.dk">
            kundeservice@dansk-retursystem.dk
          </a>
          .
        </p>
      </div>
    </main>
  );
}

/**
 * Reject absolute URLs and protocol-relative URLs to avoid open-redirect
 * vulnerabilities — only allow internal paths starting with `/`.
 */
function isSafeReturnUrl(url: string | null): url is string {
  if (!url) return false;
  if (!url.startsWith("/")) return false;
  if (url.startsWith("//")) return false;
  return true;
}
