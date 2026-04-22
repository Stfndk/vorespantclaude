"use client";

import { useEffect, useState } from "react";
import { useRouter } from "next/navigation";
import { bootstrapKioskDevice } from "@/lib/kiosk/kiosk-api";
import { writeKioskToken, readKioskToken } from "@/lib/kiosk/kiosk-auth";

/**
 * Kiosk activation screen — SCR-112 (implicit: referenced in TASK-007
 * spec as the "first-boot flow"). A technician enters the one-time
 * activation code printed on the setup sheet; the API exchanges it for
 * a long-lived device-bound token that's persisted to localStorage.
 *
 * This is deliberately a simple, unstyled-adjacent page — it's only
 * seen once per tablet. Keeping it visually distinct from the live
 * dashboard makes it obvious when a tablet is still in setup mode.
 *
 * Guardrails:
 *   - If a valid token already exists for the current `storeId`, we
 *     push straight back to the dashboard (catches the case where
 *     a curious staffer taps the activation URL).
 *   - Invalid / expired codes surface an inline error in Danish.
 *   - Success redirects to `/kiosk/[storeId]` which hydrates from the
 *     cache and kicks off the first live fetch.
 */
export default function KioskActivatePage({
  params,
}: {
  params: { storeId: string };
}): JSX.Element {
  const router = useRouter();
  const [code, setCode] = useState("");
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<string | null>(null);

  useEffect(() => {
    const existing = readKioskToken();
    if (existing && existing.storeId === params.storeId) {
      const expiresAt = Date.parse(existing.expiresUtc);
      if (Number.isFinite(expiresAt) && expiresAt > Date.now()) {
        router.replace(`/kiosk/${params.storeId}`);
      }
    }
  }, [params.storeId, router]);

  async function submit(e: React.FormEvent): Promise<void> {
    e.preventDefault();
    setError(null);
    const trimmed = code.trim();
    if (trimmed.length < 6) {
      setError("Koden skal indeholde mindst 6 tegn.");
      return;
    }
    setBusy(true);
    try {
      const token = await bootstrapKioskDevice(trimmed);
      if (token.storeId !== params.storeId) {
        setError(
          "Koden tilhører en anden butik. Kontakt DRS Service Desk for at få en ny.",
        );
        return;
      }
      writeKioskToken(token);
      router.replace(`/kiosk/${params.storeId}`);
    } catch (err) {
      const msg = err instanceof Error ? err.message : "Aktivering mislykkedes.";
      setError(msg);
    } finally {
      setBusy(false);
    }
  }

  return (
    <main className="mx-auto flex min-h-screen max-w-lg flex-col items-center justify-center px-6 py-16">
      <div className="w-full rounded-xl bg-white p-8 shadow-lg ring-1 ring-drs-gray-light/80">
        <p className="text-xs uppercase tracking-widest text-drs-gray/70">
          Vores Pant · Kiosk-opsætning
        </p>
        <h1 className="mt-2 font-display text-3xl font-bold text-drs-gray">
          Aktivér tabletten
        </h1>
        <p className="mt-2 text-sm text-drs-gray/80">
          Indtast den 6–8 cifrede aktiveringskode, som står på opsætnings­arket.
          Butik: <span className="font-semibold">{params.storeId}</span>.
        </p>

        <form onSubmit={submit} className="mt-6 flex flex-col gap-4">
          <label className="text-sm font-medium text-drs-gray">
            Aktiveringskode
            <input
              autoFocus
              inputMode="numeric"
              autoComplete="one-time-code"
              className={[
                "mt-1 w-full rounded-lg border border-drs-gray-light px-3 py-2 text-lg tabular-nums",
                "focus:border-drs-green-dark focus:outline-none focus:ring-2 focus:ring-drs-green-dark/40",
              ].join(" ")}
              value={code}
              onChange={(e) => setCode(e.target.value)}
              disabled={busy}
              aria-invalid={error ? "true" : "false"}
              aria-describedby={error ? "activation-error" : undefined}
            />
          </label>

          {error ? (
            <p
              id="activation-error"
              role="alert"
              className="text-sm font-medium text-[#c0392b]"
            >
              {error}
            </p>
          ) : null}

          <button
            type="submit"
            disabled={busy}
            className={[
              "mt-2 rounded-lg bg-drs-green-dark px-4 py-3 font-display text-base font-semibold text-white",
              "hover:bg-drs-green focus:outline-none focus:ring-2 focus:ring-drs-green",
              "disabled:cursor-not-allowed disabled:bg-drs-gray/40",
            ].join(" ")}
          >
            {busy ? "Aktiverer…" : "Aktivér tablet"}
          </button>
        </form>

        <p className="mt-6 text-xs text-drs-gray/70">
          Har du ingen kode? Kontakt DRS Service Desk på 43 32 32 32 — så
          sender de en ny.
        </p>
      </div>
    </main>
  );
}
