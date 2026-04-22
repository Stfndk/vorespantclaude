"use client";

import type { KioskMessage } from "@/types/kiosk";

/**
 * SCR-110 "Beskeder" card — pinned messages from DRS or the retail
 * group (e.g. "Nye åbningstider i påsken"). The backend tags each
 * message as `info` (purely informational) or `ack` (requires staff to
 * acknowledge in the staff portal); the latter is visually emphasised.
 */
export function MessageCard({
  messages,
}: {
  messages: KioskMessage[];
}): JSX.Element {
  if (messages.length === 0) {
    return (
      <article className="rounded-lg border border-drs-gray-light bg-white p-5">
        <h3 className="font-display text-xl font-bold text-drs-gray">
          Beskeder
        </h3>
        <p className="mt-2 text-sm text-drs-gray/70">
          Ingen nye beskeder.
        </p>
      </article>
    );
  }

  return (
    <article className="rounded-lg border border-drs-gray-light bg-white p-5">
      <h3 className="font-display text-xl font-bold text-drs-gray">
        Beskeder
      </h3>
      <ul className="mt-3 flex flex-col gap-4">
        {messages.map((m) => {
          const isAck = m.kind === "ack";
          return (
            <li
              key={m.id}
              className={[
                "border-t border-drs-gray-light/60 pt-4 first:border-t-0 first:pt-0",
                isAck ? "rounded-md bg-drs-blue/5 -mx-2 px-2" : "",
              ].join(" ")}
            >
              <div className="flex items-start gap-2">
                {isAck ? (
                  <span
                    className="inline-flex items-center rounded-full bg-drs-blue/15 px-2 py-0.5 text-[10px] font-bold uppercase tracking-wide text-drs-blue ring-1 ring-drs-blue/30"
                    aria-label="Kræver bekræftelse"
                  >
                    Bekræft
                  </span>
                ) : null}
                <p className="flex-1 text-sm font-semibold text-drs-gray">
                  {m.title}
                </p>
              </div>
              {m.body ? (
                <p className="mt-1 text-sm leading-relaxed text-drs-gray/90">
                  {m.body}
                </p>
              ) : null}
              {m.from ? (
                <p className="mt-1.5 text-xs uppercase tracking-wide text-drs-gray/60">
                  Fra {m.from}
                </p>
              ) : null}
            </li>
          );
        })}
      </ul>
    </article>
  );
}
