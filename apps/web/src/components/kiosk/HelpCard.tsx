"use client";

/**
 * SCR-111 "Hvad gør jeg nu?" card. Renders the offline help script for
 * store staff — what to do if the kiosk can't reach Vores Pant:
 *
 *   1. Check network (store Wi-Fi, router LED)
 *   2. Restart the tablet
 *   3. Call DRS service desk
 *
 * The card intentionally always shows phone + email so staff can act
 * without digging through menus. The copy is in Danish because that's
 * the operator's language.
 */
export function HelpCard(): JSX.Element {
  return (
    <article className="rounded-lg border-2 border-drs-orange/50 bg-drs-orange/5 p-5">
      <h3 className="font-display text-xl font-bold text-drs-orange">
        Hvad gør jeg nu?
      </h3>
      <ol className="mt-3 flex flex-col gap-3 text-sm leading-relaxed text-drs-gray">
        <li>
          <span className="mr-2 inline-flex h-5 w-5 items-center justify-center rounded-full bg-drs-orange text-xs font-bold text-white">
            1
          </span>
          Tjek butikkens netværk — er routeren tændt, blinker den grønt?
        </li>
        <li>
          <span className="mr-2 inline-flex h-5 w-5 items-center justify-center rounded-full bg-drs-orange text-xs font-bold text-white">
            2
          </span>
          Genstart tabletten ved at holde tænd/sluk nede i 10 sekunder.
        </li>
        <li>
          <span className="mr-2 inline-flex h-5 w-5 items-center justify-center rounded-full bg-drs-orange text-xs font-bold text-white">
            3
          </span>
          Ring til DRS Service Desk hvis forbindelsen ikke kommer tilbage.
        </li>
      </ol>
      <div className="mt-4 border-t border-drs-orange/30 pt-4 text-sm">
        <p className="text-drs-gray">
          <span className="font-semibold">Telefon:</span>{" "}
          <a
            href="tel:+4543323232"
            className="text-drs-blue underline-offset-2 hover:underline"
          >
            43 32 32 32
          </a>
        </p>
        <p className="mt-1 text-drs-gray">
          <span className="font-semibold">E-mail:</span>{" "}
          <a
            href="mailto:service@dansk-retursystem.dk"
            className="text-drs-blue underline-offset-2 hover:underline"
          >
            service@dansk-retursystem.dk
          </a>
        </p>
      </div>
    </article>
  );
}
