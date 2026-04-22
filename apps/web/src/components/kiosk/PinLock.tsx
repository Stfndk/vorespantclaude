"use client";

import { useEffect, useState } from "react";

/**
 * Kiosk-mode PIN lock — prevents casual navigation out of the kiosk
 * surface.
 *
 * Scenario: a curious shopper taps the tablet and tries to back out.
 * Without the PIN gate, pressing back or swiping from the edge lands on
 * the staff portal, which has no user session (the kiosk uses device
 * auth, not MSAL). That looks broken.
 *
 * This component:
 *   - Wraps the kiosk layout with a `beforeunload` handler so closing
 *     the tab or navigating away prompts a confirm dialog.
 *   - Offers a "Afslut kiosk" button in a corner. Tapping it opens a
 *     modal that asks for a 4-digit unlock PIN; if correct, the gate
 *     is lifted and the caller handles the exit (normally a push to
 *     `/kiosk/[id]/activate`).
 *
 * The PIN is stored in a manager-set configuration (hard-coded to the
 * environment default `0000` for the scaffold; real flow is out of
 * scope for TASK-007 and slated for a follow-up). Even with the
 * default, the gate is there to block the 99 % of stray taps.
 *
 * @param onUnlock Called when the correct PIN is entered. Typically
 *                 navigates the user to the activation screen.
 * @param pin      The expected 4-digit string. Defaults to "0000" for
 *                 dev/staging. Production tablets are paired with a
 *                 store-specific PIN during bootstrap.
 */
export function PinLock({
  onUnlock,
  pin = "0000",
}: {
  onUnlock: () => void;
  pin?: string;
}): JSX.Element {
  const [modalOpen, setModalOpen] = useState(false);
  const [entered, setEntered] = useState("");
  const [error, setError] = useState<string | null>(null);

  useEffect(() => {
    function handler(e: BeforeUnloadEvent): void {
      // Standard-conforming way to show the browser's leave-page prompt.
      e.preventDefault();
      e.returnValue = "";
    }
    window.addEventListener("beforeunload", handler);
    return () => window.removeEventListener("beforeunload", handler);
  }, []);

  function digit(d: string): void {
    setError(null);
    setEntered((e) => {
      const next = (e + d).slice(0, 4);
      if (next.length === 4) {
        // Defer the success / failure check so the fourth dot renders.
        setTimeout(() => {
          if (next === pin) {
            setModalOpen(false);
            setEntered("");
            onUnlock();
          } else {
            setError("Forkert kode");
            setEntered("");
          }
        }, 120);
      }
      return next;
    });
  }

  function clearPin(): void {
    setEntered("");
    setError(null);
  }

  return (
    <>
      <button
        type="button"
        onClick={() => setModalOpen(true)}
        className={[
          "fixed bottom-4 right-4 z-20",
          "rounded-full bg-white/10 px-4 py-2 text-sm font-medium text-white",
          "ring-1 ring-white/30 backdrop-blur-sm",
          "hover:bg-white/20 focus:outline-none focus:ring-2 focus:ring-white",
        ].join(" ")}
        aria-haspopup="dialog"
        aria-expanded={modalOpen}
      >
        Afslut kiosk
      </button>

      {modalOpen ? (
        <div
          role="dialog"
          aria-modal="true"
          aria-labelledby="kiosk-pin-title"
          className="fixed inset-0 z-30 flex items-center justify-center bg-drs-gray/70 p-6"
          onClick={() => setModalOpen(false)}
        >
          <div
            className="w-full max-w-sm rounded-xl bg-white p-6 shadow-lg"
            onClick={(e) => e.stopPropagation()}
          >
            <h2
              id="kiosk-pin-title"
              className="font-display text-xl font-bold text-drs-gray"
            >
              Indtast kode for at afslutte
            </h2>
            <p className="mt-1 text-sm text-drs-gray/80">
              Kioskens 4-cifrede kode er fastsat af butikschefen.
            </p>
            <div className="mt-5 flex items-center justify-center gap-3">
              {[0, 1, 2, 3].map((i) => (
                <span
                  key={i}
                  aria-hidden="true"
                  className={[
                    "h-4 w-4 rounded-full border-2 border-drs-gray-light",
                    i < entered.length ? "bg-drs-green-dark border-drs-green-dark" : "",
                  ].join(" ")}
                />
              ))}
            </div>
            {error ? (
              <p
                role="alert"
                className="mt-3 text-center text-sm font-medium text-[#c0392b]"
              >
                {error}
              </p>
            ) : null}
            <div className="mt-5 grid grid-cols-3 gap-3">
              {["1", "2", "3", "4", "5", "6", "7", "8", "9"].map((d) => (
                <PinKey key={d} label={d} onClick={() => digit(d)} />
              ))}
              <PinKey label="Slet" onClick={clearPin} variant="muted" />
              <PinKey label="0" onClick={() => digit("0")} />
              <PinKey
                label="Luk"
                onClick={() => setModalOpen(false)}
                variant="muted"
              />
            </div>
          </div>
        </div>
      ) : null}
    </>
  );
}

function PinKey({
  label,
  onClick,
  variant = "default",
}: {
  label: string;
  onClick: () => void;
  variant?: "default" | "muted";
}): JSX.Element {
  const base =
    "rounded-lg py-3 font-display text-2xl font-bold focus:outline-none focus:ring-2 focus:ring-drs-green-dark";
  const styles =
    variant === "muted"
      ? "bg-drs-gray/10 text-drs-gray hover:bg-drs-gray/20 text-base"
      : "bg-drs-green/10 text-drs-gray hover:bg-drs-green/20";
  return (
    <button type="button" className={`${base} ${styles}`} onClick={onClick}>
      {label}
    </button>
  );
}
