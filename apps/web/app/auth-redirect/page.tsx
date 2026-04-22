"use client";

import { useEffect, useState } from "react";
import { useRouter } from "next/navigation";
import { useMsal } from "@azure/msal-react";
import { decodePersonaState } from "@/lib/auth/personas";

/**
 * Landing for the MSAL redirect flow (SCR-090 secondary).
 *
 * This path is registered as a redirect URI on both app registrations
 * (`vorespant-web` and `vorespant-web-staff`). When Entra returns from an
 * interactive login / MFA challenge, the URL contains the auth code in its
 * hash. MSAL's `handleRedirectPromise()` picks that up, exchanges it for
 * tokens, and returns an `AuthenticationResult` — which `AuthProvider`
 * already runs eagerly on mount.
 *
 * Our job here is:
 *   1. Wait for the MSAL provider to finish handleRedirect processing
 *      (it resolves very quickly; AuthProvider calls `initialize()` once).
 *   2. Pull the round-tripped `state` from the last cached token and
 *      send the user to `returnUrl`.
 *
 * If the state is missing or the URL is unsafe, land the user on `/` — the
 * router will then redirect based on role via per-route-group layouts.
 *
 * @remarks
 * We intentionally render a tiny spinner rather than `null` — the redirect
 * round-trip is fast but not instant, and a visibly-empty page confuses
 * users on slow networks.
 */
export default function AuthRedirectPage() {
  const { instance, inProgress } = useMsal();
  const router = useRouter();
  const [error, setError] = useState<string | null>(null);

  useEffect(() => {
    // `inProgress` transitions through `startup` → `handleRedirect` →
    // `none` during the MSAL post-redirect hydration. Wait for `none`
    // before navigating or we race the event callbacks in AuthProvider.
    if (inProgress !== "none") return;

    (async () => {
      try {
        // `handleRedirectPromise` is idempotent after AuthProvider's own call;
        // the second invocation returns `null` in the common path. It is
        // cheap and safe to call again so we can retrieve `state` without
        // reaching into internal MSAL storage.
        const result = await instance.handleRedirectPromise();
        const state = result?.state ?? null;
        const parsed = decodePersonaState(state);

        const target = isSafeReturnUrl(parsed?.returnUrl) ? parsed!.returnUrl! : "/";
        // Use `replace` so the redirect URL doesn't clutter history.
        router.replace(target);
      } catch (err) {
        setError((err as Error).message || "Kunne ikke fuldføre login. Prøv igen.");
      }
    })();
  }, [inProgress, instance, router]);

  if (error) {
    return (
      <main className="mx-auto max-w-md p-10">
        <h1 className="font-display text-2xl text-drs-green-dark">Login afbrudt</h1>
        <p role="alert" className="mt-2 text-drs-gray">
          {error}
        </p>
        <a
          href="/login"
          className="mt-6 inline-block rounded-drs bg-drs-green px-6 py-3 text-white hover:bg-drs-green-dark"
        >
          Tilbage til login
        </a>
      </main>
    );
  }

  return (
    <main
      role="status"
      aria-live="polite"
      className="flex min-h-screen items-center justify-center text-drs-gray"
    >
      <span>Logger ind…</span>
    </main>
  );
}

function isSafeReturnUrl(url: string | null | undefined): url is string {
  if (!url) return false;
  if (!url.startsWith("/")) return false;
  if (url.startsWith("//")) return false;
  return true;
}
