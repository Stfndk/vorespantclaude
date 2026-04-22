"use client";

import Link from "next/link";
import { useMemo, useState } from "react";
import {
  useColumnCatalogue,
  useReportPreview,
  useRunReport,
} from "@/hooks/use-reports";
import type {
  ReportDataset,
  ReportDefinition,
  ReportFormat,
} from "@/types/reports";

/**
 * SCR-081 — Report builder.
 *
 * Two-pane layout:
 *
 *   - **Left pane** — title, dataset picker, column picker, filters,
 *     format radio, and the run button. Everything the user edits funnels
 *     through a single `definition` state object.
 *   - **Right pane** — live preview table + row count estimate. Updates
 *     on every state change via `useReportPreview`; `keepPreviousData`
 *     prevents the table from flashing empty while the user edits.
 *
 * The builder is intentionally small — filter UX is a single operator per
 * column for the MVP. Advanced operators (between / in-list) live behind
 * a data-entry textarea rather than a bespoke widget. The backend validates
 * everything, so "typed garbage" gets rejected with a friendly Danish error.
 */
const DATASET_LABELS: Record<ReportDataset, string> = {
  visits: "Afhentninger",
  "rvm-alarms": "RVM-alarmer",
  "rvm-resets": "Nulstillinger",
  "units-collected": "Enheder indsamlet",
  sla: "SLA",
  "finance-accruals": "Finans — periodisering",
};

const FORMAT_LABELS: Record<ReportFormat, string> = {
  csv: "CSV",
  xlsx: "Excel",
  pdf: "PDF",
};

export default function ReportBuilderPage() {
  const [definition, setDefinition] = useState<ReportDefinition>(() => ({
    id: null,
    title: "Ny rapport",
    dataset: "visits",
    columnIds: [],
    filters: [],
    groupByColumnIds: [],
    sorts: [],
    defaultFormat: "csv",
    scope: { regionIds: null, storeIds: null },
  }));

  const columnCatalogue = useColumnCatalogue(definition.dataset);

  // Stable hash for the preview cache key. We hash only the fields that
  // actually change the output rather than the whole object — flipping the
  // default format shouldn't refetch the preview.
  const definitionHash = useMemo(
    () =>
      JSON.stringify({
        d: definition.dataset,
        c: definition.columnIds,
        f: definition.filters,
        g: definition.groupByColumnIds,
        s: definition.sorts,
      }),
    [definition],
  );

  const preview = useReportPreview(
    definition.columnIds.length > 0 ? definition : null,
    definitionHash,
  );

  const run = useRunReport();

  const toggleColumn = (id: string) => {
    setDefinition((d) => ({
      ...d,
      columnIds: d.columnIds.includes(id)
        ? d.columnIds.filter((x) => x !== id)
        : [...d.columnIds, id],
    }));
  };

  const addFilter = () => {
    const firstColumn = columnCatalogue.data?.columns.find((c) => c.enabled);
    if (!firstColumn) return;
    setDefinition((d) => ({
      ...d,
      filters: [
        ...d.filters,
        { columnId: firstColumn.id, op: "equals", value: "" },
      ],
    }));
  };

  const updateFilter = (
    index: number,
    patch: Partial<ReportDefinition["filters"][number]>,
  ) => {
    setDefinition((d) => ({
      ...d,
      filters: d.filters.map((f, i) => (i === index ? { ...f, ...patch } : f)),
    }));
  };

  const removeFilter = (index: number) => {
    setDefinition((d) => ({
      ...d,
      filters: d.filters.filter((_, i) => i !== index),
    }));
  };

  const canRun = definition.title.trim().length > 0 && definition.columnIds.length > 0;

  return (
    <main className="mx-auto max-w-[1400px] px-4 py-6 md:px-8">
      <nav aria-label="Brødkrumme" className="mb-2 text-xs text-drs-gray-light">
        <Link href="/regional/reports" className="hover:underline">
          Rapporter
        </Link>
        <span className="mx-1">/</span>
        <span className="text-drs-gray">Byggeren</span>
      </nav>

      <header className="mb-4 flex flex-wrap items-end justify-between gap-3">
        <div>
          <h1 className="font-display text-2xl font-bold text-drs-green-dark">
            Rapport-bygger
          </h1>
          <p className="mt-1 text-sm text-drs-gray-light">
            Vælg datakilde og kolonner — forhåndsvisningen opdateres løbende.
          </p>
        </div>
      </header>

      <div className="grid gap-4 lg:grid-cols-[420px,1fr]">
        {/* LEFT PANE — builder controls */}
        <aside className="space-y-5 rounded-drs border border-drs-gray-light/30 bg-white p-4">
          {/* Title */}
          <label className="block">
            <span className="text-[11px] font-bold uppercase tracking-wider text-drs-gray-light">
              Titel
            </span>
            <input
              type="text"
              value={definition.title}
              onChange={(e) =>
                setDefinition((d) => ({ ...d, title: e.target.value }))
              }
              className="mt-1 block w-full rounded-md border border-drs-gray-light/50 bg-white px-3 py-1.5 text-sm text-drs-gray focus:border-drs-green focus:outline-none focus:ring-1 focus:ring-drs-green"
            />
          </label>

          {/* Dataset */}
          <label className="block">
            <span className="text-[11px] font-bold uppercase tracking-wider text-drs-gray-light">
              Datakilde
            </span>
            <select
              value={definition.dataset}
              onChange={(e) =>
                setDefinition((d) => ({
                  ...d,
                  dataset: e.target.value as ReportDataset,
                  // Reset columns & filters when dataset changes — the previous
                  // set may not exist on the new schema.
                  columnIds: [],
                  filters: [],
                  groupByColumnIds: [],
                  sorts: [],
                }))
              }
              className="mt-1 block w-full rounded-md border border-drs-gray-light/50 bg-white px-3 py-1.5 text-sm text-drs-gray focus:border-drs-green focus:outline-none focus:ring-1 focus:ring-drs-green"
            >
              {Object.entries(DATASET_LABELS).map(([k, v]) => (
                <option key={k} value={k}>
                  {v}
                </option>
              ))}
            </select>
          </label>

          {/* Columns */}
          <div>
            <span className="text-[11px] font-bold uppercase tracking-wider text-drs-gray-light">
              Kolonner ({definition.columnIds.length} valgt)
            </span>
            {columnCatalogue.isLoading ? (
              <div className="mt-2 h-24 animate-pulse rounded-md bg-drs-page" />
            ) : columnCatalogue.data ? (
              <div className="mt-2 max-h-64 space-y-1 overflow-y-auto rounded-md border border-drs-gray-light/30 p-2">
                {columnCatalogue.data.columns.map((c) => (
                  <label
                    key={c.id}
                    className={`flex items-center gap-2 rounded px-2 py-1 text-sm ${c.enabled ? "cursor-pointer text-drs-gray hover:bg-drs-page" : "cursor-not-allowed text-drs-gray-light"}`}
                  >
                    <input
                      type="checkbox"
                      disabled={!c.enabled}
                      checked={definition.columnIds.includes(c.id)}
                      onChange={() => toggleColumn(c.id)}
                      className="accent-drs-green"
                    />
                    <span className="flex-1">{c.label}</span>
                    <span className="text-[10px] uppercase text-drs-gray-light">
                      {c.type}
                    </span>
                  </label>
                ))}
              </div>
            ) : null}
          </div>

          {/* Filters */}
          <div>
            <div className="flex items-center justify-between">
              <span className="text-[11px] font-bold uppercase tracking-wider text-drs-gray-light">
                Filtre
              </span>
              <button
                type="button"
                onClick={addFilter}
                className="text-xs font-bold text-drs-green-dark hover:underline"
                disabled={!columnCatalogue.data}
              >
                + Tilføj filter
              </button>
            </div>
            <div className="mt-2 space-y-2">
              {definition.filters.length === 0 && (
                <p className="text-xs text-drs-gray-light">Ingen filtre.</p>
              )}
              {definition.filters.map((f, i) => (
                <div
                  key={i}
                  className="flex flex-wrap items-center gap-1 rounded-md border border-drs-gray-light/30 bg-drs-page/50 p-2 text-xs"
                >
                  <select
                    value={f.columnId}
                    onChange={(e) => updateFilter(i, { columnId: e.target.value })}
                    className="rounded border border-drs-gray-light/40 bg-white px-1.5 py-0.5"
                  >
                    {columnCatalogue.data?.columns
                      .filter((c) => c.enabled)
                      .map((c) => (
                        <option key={c.id} value={c.id}>
                          {c.label}
                        </option>
                      ))}
                  </select>
                  <select
                    value={f.op}
                    onChange={(e) =>
                      updateFilter(i, { op: e.target.value as typeof f.op })
                    }
                    className="rounded border border-drs-gray-light/40 bg-white px-1.5 py-0.5"
                  >
                    <option value="equals">=</option>
                    <option value="not-equals">≠</option>
                    <option value="greater-than">&gt;</option>
                    <option value="less-than">&lt;</option>
                    <option value="between">mellem</option>
                    <option value="in">i liste</option>
                  </select>
                  <input
                    type="text"
                    value={typeof f.value === "string" ? f.value : String(f.value)}
                    onChange={(e) => updateFilter(i, { value: e.target.value })}
                    className="flex-1 rounded border border-drs-gray-light/40 bg-white px-1.5 py-0.5"
                  />
                  <button
                    type="button"
                    onClick={() => removeFilter(i)}
                    className="rounded px-1 text-drs-gray-light hover:text-red-600"
                    aria-label="Fjern filter"
                  >
                    ×
                  </button>
                </div>
              ))}
            </div>
          </div>

          {/* Format */}
          <div>
            <span className="text-[11px] font-bold uppercase tracking-wider text-drs-gray-light">
              Eksportformat
            </span>
            <div
              role="radiogroup"
              aria-label="Eksportformat"
              className="mt-1 inline-flex rounded-drs bg-drs-page p-[3px]"
            >
              {(Object.keys(FORMAT_LABELS) as ReportFormat[]).map((fmt) => {
                const selected = definition.defaultFormat === fmt;
                return (
                  <button
                    key={fmt}
                    type="button"
                    role="radio"
                    aria-checked={selected}
                    onClick={() =>
                      setDefinition((d) => ({ ...d, defaultFormat: fmt }))
                    }
                    className={[
                      "rounded-md px-3 py-1 text-sm transition-colors",
                      selected
                        ? "bg-white font-bold text-drs-gray shadow-sm"
                        : "text-drs-gray hover:bg-white/60",
                    ].join(" ")}
                  >
                    {FORMAT_LABELS[fmt]}
                  </button>
                );
              })}
            </div>
          </div>

          {/* Run */}
          <div className="pt-2">
            <button
              type="button"
              disabled={!canRun || run.isPending}
              onClick={() =>
                run.mutate({ definition, format: definition.defaultFormat })
              }
              className="w-full rounded-drs bg-drs-green px-4 py-2 text-sm font-bold text-white shadow-sm transition-colors hover:bg-drs-green-dark disabled:cursor-not-allowed disabled:bg-drs-gray-light"
            >
              {run.isPending ? "Sender…" : `Kør rapport som ${FORMAT_LABELS[definition.defaultFormat]}`}
            </button>
            {run.isSuccess && (
              <p className="mt-2 text-xs text-drs-green-dark">
                Rapport i kø (jobId: {run.data.jobId}) — du får besked når den er klar.
              </p>
            )}
            {run.isError && (
              <p className="mt-2 text-xs text-red-600">
                Kunne ikke starte rapporten — prøv igen.
              </p>
            )}
          </div>
        </aside>

        {/* RIGHT PANE — live preview */}
        <section
          aria-labelledby="preview-heading"
          className="rounded-drs border border-drs-gray-light/30 bg-white p-4"
        >
          <div className="mb-3 flex items-center justify-between">
            <h2
              id="preview-heading"
              className="text-xs font-bold uppercase tracking-wider text-drs-gray-light"
            >
              Forhåndsvisning
            </h2>
            {preview.data && (
              <span className="text-xs text-drs-gray-light">
                {preview.data.rowCountEstimate.toLocaleString("da-DK")} rækker estimeret
                {preview.data.truncated ? " · viser første 50" : ""}
              </span>
            )}
          </div>

          {definition.columnIds.length === 0 ? (
            <p className="rounded-md border border-dashed border-drs-gray-light/60 bg-drs-page/50 p-6 text-center text-sm text-drs-gray">
              Vælg mindst én kolonne for at se en forhåndsvisning.
            </p>
          ) : preview.isLoading || preview.isFetching ? (
            <div className="h-64 animate-pulse rounded-md bg-drs-page" />
          ) : preview.isError ? (
            <p className="rounded-md border border-red-300 bg-red-50 p-4 text-sm text-red-700">
              Kunne ikke hente forhåndsvisning.
            </p>
          ) : preview.data ? (
            <div className="overflow-x-auto rounded-md border border-drs-gray-light/30">
              <table className="min-w-full text-xs">
                <thead className="bg-drs-page text-left text-[10px] font-bold uppercase tracking-wider text-drs-gray-light">
                  <tr>
                    {preview.data.columnLabels.map((label) => (
                      <th key={label} scope="col" className="px-2 py-1.5">
                        {label}
                      </th>
                    ))}
                  </tr>
                </thead>
                <tbody>
                  {preview.data.rows.length === 0 ? (
                    <tr>
                      <td
                        colSpan={preview.data.columnLabels.length}
                        className="px-2 py-4 text-center text-drs-gray-light"
                      >
                        Ingen rækker matcher de valgte filtre.
                      </td>
                    </tr>
                  ) : (
                    preview.data.rows.map((row, i) => (
                      <tr
                        key={i}
                        className="border-t border-drs-gray-light/20 odd:bg-drs-page/30"
                      >
                        {row.map((cell, j) => (
                          <td key={j} className="px-2 py-1 text-drs-gray">
                            {cell === null ? <span className="text-drs-gray-light">—</span> : String(cell)}
                          </td>
                        ))}
                      </tr>
                    ))
                  )}
                </tbody>
              </table>
            </div>
          ) : null}
        </section>
      </div>
    </main>
  );
}
