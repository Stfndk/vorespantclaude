import Link from "next/link";

export default function HomePage() {
  return (
    <main className="mx-auto max-w-3xl p-10">
      <h1 className="font-display text-3xl text-drs-green-dark">Vores Pant</h1>
      <p className="mt-3 text-drs-gray">
        Internal portal — select your entry point. Stub data is served when the DIS
        upstream is not configured.
      </p>
      <ul className="mt-8 grid grid-cols-1 gap-3 md:grid-cols-2">
        <li><Link className="block rounded-drs border p-4" href="/store">Butik (Shop)</Link></li>
        <li><Link className="block rounded-drs border p-4" href="/regional">Distrikt</Link></li>
        <li><Link className="block rounded-drs border p-4" href="/hq">Hovedkontor</Link></li>
        <li><Link className="block rounded-drs border p-4" href="/drs">DRS internal</Link></li>
      </ul>
    </main>
  );
}
