import { useEffect, useMemo, useState } from "react";
import CopyButton from "../components/CopyButton.jsx";
import { BusyRegion, Skeleton } from "../components/Loading.jsx";
import Notice from "../components/Notice.jsx";
import Pager from "../components/Pager.jsx";
import { DatabaseChoice, ReviewChoice, SetupStep } from "../components/Setup.jsx";
import XmlViewer from "../components/XmlViewer.jsx";
import { api } from "../lib/api.js";
import { formatBrDate } from "../lib/dates.js";
import { scopeLabel } from "../lib/reviews.js";

const MAX_SAVED = 5;
const PAGE_SIZE = 40;
const COUNT = new Intl.NumberFormat("pt-BR");
const EXTRACT_LABEL = "Lendo o fm.exe e gravando a database (cerca de um minuto)";
const MAP_LABEL = "Cruzando a revisão com a database salva";
const OUTCOMES = [
  { value: "exportado", label: "No XML", tone: "ok" },
  { value: "nome ambíguo na database", label: "Nome ambíguo", tone: "warn" },
  { value: "sem jogador na database", label: "Sem jogador", tone: "warn" },
  { value: "clube FM não resolvido", label: "Clube a resolver", tone: "warn" },
  { value: "mesmo clube na database", label: "Mesmo clube", tone: "muted" },
  { value: "já coberto por transferência mais recente", label: "Movimento anterior", tone: "muted" }
];
const EMPTY_FILTER = { player: "", club: "", league: "", dateFrom: "", dateTo: "" };

export default function DatabasePage() {
  const [reviews, setReviews] = useState(null);
  const [databases, setDatabases] = useState(null);
  const [reviewId, setReviewId] = useState("");
  const [databaseId, setDatabaseId] = useState("live");
  const [result, setResult] = useState(null);
  const [error, setError] = useState("");
  const [mode, setMode] = useState("");
  const [deleting, setDeleting] = useState(0);
  const [filter, setFilter] = useState(EMPTY_FILTER);
  const [outcome, setOutcome] = useState("");
  const [page, setPage] = useState(1);
  const busy = Boolean(mode);

  useEffect(() => {
    Promise.all([api("/reviews"), api("/databases")])
      .then(([savedReviews, copies]) => {
        setReviews(savedReviews);
        if (savedReviews[0]) setReviewId(String(savedReviews[0].id));
        setDatabases(copies);
        if (copies[0]) setDatabaseId(String(copies[0].id));
      })
      .catch((ex) => setError(ex.message));
  }, []);

  const allRows = useMemo(() => result?.rows ?? [], [result]);
  const counts = useMemo(() => {
    const byOutcome = {};
    for (const row of allRows) byOutcome[row.outcome] = (byOutcome[row.outcome] ?? 0) + 1;
    return byOutcome;
  }, [allRows]);

  const filtered = useMemo(() => allRows.filter((row) =>
    (!outcome || row.outcome === outcome) &&
    includes(row.player, filter.player) &&
    (includes(row.fromClub, filter.club) || includes(row.toClub, filter.club)) &&
    includes(row.league, filter.league) &&
    inDates(row.date, filter.dateFrom, filter.dateTo)
  ), [allRows, outcome, filter]);

  const pageCount = Math.ceil(filtered.length / PAGE_SIZE);
  const safePage = pageCount === 0 ? 1 : Math.min(page, pageCount);
  const visible = filtered.slice((safePage - 1) * PAGE_SIZE, safePage * PAGE_SIZE);
  const narrowed = Boolean(outcome) || Object.values(filter).some(Boolean);

  async function run(nextMode, action) {
    setError("");
    setMode(nextMode);
    try {
      await action();
    } catch (ex) {
      setError(ex.message);
    } finally {
      setMode("");
    }
  }

  function chooseDatabase(id) {
    setDatabaseId(id);
    setResult(null);
  }

  function chooseReview(id) {
    setReviewId(id);
    setResult(null);
  }

  function extractDatabase() {
    return run("extract", async () => {
      const created = await api("/databases/extract", { method: "POST" });
      setDatabases(await api("/databases"));
      chooseDatabase(String(created.id));
    });
  }

  function removeDatabase(id) {
    setDeleting(id);
    return run("delete", async () => {
      await api(`/databases/${id}`, { method: "DELETE" });
      const copies = await api("/databases");
      setDatabases(copies);
      if (String(id) === databaseId) chooseDatabase(copies[0] ? String(copies[0].id) : "live");
    }).finally(() => setDeleting(0));
  }

  function mapDatabase() {
    const fromGame = databaseId === "live";
    return run(fromGame ? "live" : "map", async () => {
      const data = await api("/database/map", {
        method: "POST",
        body: JSON.stringify(fromGame
          ? { reviewId: Number(reviewId) }
          : { reviewId: Number(reviewId), databaseId: Number(databaseId) })
      });
      if (data.databaseId) {
        setDatabases(await api("/databases"));
        setDatabaseId(String(data.databaseId));
      }
      setResult(data);
      setFilter(EMPTY_FILTER);
      setOutcome("");
      setPage(1);
    });
  }

  function patchFilter(key, value) {
    setFilter((current) => ({ ...current, [key]: value }));
    setPage(1);
  }

  function chooseOutcome(value) {
    setOutcome(value);
    setPage(1);
  }

  if (reviews === null || databases === null) {
    return error ? <Notice tone="error">{error}</Notice> : <Skeleton variant="card" count={2} label="Lendo databases e revisões salvas" />;
  }

  const full = databases.length >= MAX_SAVED;
  const review = reviews.find((item) => String(item.id) === reviewId);
  const database = databases.find((item) => String(item.id) === databaseId);
  const mapping = mode === "map" || mode === "live";
  const busyLabel = mode === "extract" || mode === "live" ? EXTRACT_LABEL : MAP_LABEL;

  return (
    <div className="stack">
      <div className="setup">
        <SetupStep
          number={1}
          title="Database"
          aside={(
            <>
              <span className="mono hint">{databases.length} de {MAX_SAVED}</span>
              <button type="button" className="btn btn-small" onClick={extractDatabase} disabled={busy || full} title={full ? "Apague uma database para extrair outra" : undefined}>
                {mode === "extract" ? "Extraindo…" : "Extrair do fm.exe"}
              </button>
            </>
          )}
        >
          <DatabaseChoice
            live
            databases={databases}
            value={databaseId}
            onChange={chooseDatabase}
            disabled={busy}
            onDelete={removeDatabase}
            deleting={deleting}
          />
          {full ? <p className="hint">Há 5 databases salvas. Apague uma para extrair outra.</p> : null}
        </SetupStep>

        <SetupStep number={2} title="Revisão">
          <ReviewChoice reviews={reviews} value={reviewId} onChange={chooseReview} disabled={busy} />
        </SetupStep>
      </div>

      <div className="run-bar">
        <p className="run-note">
          {review ? (
            <>
              Cruza <strong>{scopeLabel(review)}</strong> ({COUNT.format(review.xmlCount)} no XML) com{" "}
              {database ? <>a database <strong className="mono">{database.fileVersion || "salva"}</strong>. O jogo pode ficar fechado.</> : <>o <strong>jogo aberto</strong>. Deixe o fm.exe rodando.</>}
            </>
          ) : "Escolha uma revisão salva para mapear."}
        </p>
        <button type="button" className="btn btn-primary" onClick={mapDatabase} disabled={busy || !reviewId}>
          {mapping ? "Mapeando…" : result ? "Mapear de novo" : "Mapear"}
        </button>
      </div>

      {error ? <Notice tone="error">{error}</Notice> : null}

      {mapping && !result ? (
        <Skeleton variant="table" count={6} label={busyLabel} />
      ) : result ? (
        <BusyRegion busy={mapping} label={busyLabel}>
          <header className="result-head">
            <p className="meta">
              Build <span className="mono">{result.fileVersion}</span>
              {result.dateFrom ? ` · transferências de ${formatBrDate(result.dateFrom)} a ${formatBrDate(result.dateTo)}` : ""}
            </p>
            <dl className="result-facts">
              <div><dt>Pessoas</dt><dd>{COUNT.format(result.persons)}</dd></div>
              <div><dt>Jogadores com nome</dt><dd>{COUNT.format(result.playersNamed)}</dd></div>
              <div><dt>Transferências</dt><dd>{COUNT.format(result.transfers)}</dd></div>
            </dl>
          </header>
          {result.transferError ? <Notice tone="error">{result.transferError}</Notice> : null}

          <OutcomeTabs total={allRows.length} counts={counts} value={outcome} onChange={chooseOutcome} />

          <form className="review-filter map-filter" role="search" onSubmit={(event) => event.preventDefault()}>
            <FilterInput label="Jogador" value={filter.player} placeholder="Nome" onChange={(value) => patchFilter("player", value)} />
            <FilterInput label="Clube" value={filter.club} placeholder="Origem ou destino" onChange={(value) => patchFilter("club", value)} />
            <FilterInput label="Liga" value={filter.league} placeholder="Premier League" onChange={(value) => patchFilter("league", value)} />
            <FilterInput type="date" label="Desde" value={filter.dateFrom} onChange={(value) => patchFilter("dateFrom", value)} />
            <FilterInput type="date" label="Até" value={filter.dateTo} onChange={(value) => patchFilter("dateTo", value)} />
            <p className="review-filter-note hint" aria-live="polite">
              <strong>{COUNT.format(filtered.length)}</strong> de {COUNT.format(allRows.length)} linhas.{" "}
              {narrowed ? (
                <button type="button" className="filter-pill" onClick={() => { setFilter(EMPTY_FILTER); chooseOutcome(""); }}>
                  Limpar filtros <span aria-hidden="true">×</span>
                </button>
              ) : "Os filtros só recortam a tabela. As contagens e o XML usam a revisão inteira."}
            </p>
          </form>

          {visible.length ? (
            <MapTable rows={visible} />
          ) : allRows.length ? (
            <p className="empty">Nenhuma linha com esses filtros.</p>
          ) : (
            <p className="empty">A revisão não tem transferências neste intervalo.</p>
          )}
          <Pager page={safePage} pageCount={pageCount} pageSize={PAGE_SIZE} shown={visible.length} total={filtered.length} onPage={setPage} />

          <XmlViewer xml={result.xml} fileName="fm26-database-map.xml" emptyText="Nenhum movimento entrou no XML." />
        </BusyRegion>
      ) : (
        <p className="empty">Escolha a database e a revisão e clique em Mapear. O resultado mostra quem entra no XML e por que o resto ficou de fora.</p>
      )}
    </div>
  );
}

function OutcomeTabs({ total, counts, value, onChange }) {
  const known = new Set(OUTCOMES.map((item) => item.value));
  const extra = Object.keys(counts).filter((key) => !known.has(key)).map((key) => ({ value: key, label: key, tone: "muted" }));
  return (
    <div className="outcomes" role="group" aria-label="Filtrar por estado">
      <button type="button" className="outcome" aria-pressed={!value} onClick={() => onChange("")}>
        <strong>{COUNT.format(total)}</strong>
        <span>Todos</span>
      </button>
      {[...OUTCOMES, ...extra].map((item) => {
        const count = counts[item.value] ?? 0;
        return (
          <button
            key={item.value}
            type="button"
            className={`outcome is-${item.tone}`}
            aria-pressed={value === item.value}
            disabled={!count && value !== item.value}
            onClick={() => onChange(value === item.value ? "" : item.value)}
          >
            <strong>{COUNT.format(count)}</strong>
            <span>{item.label}</span>
          </button>
        );
      })}
    </div>
  );
}

function FilterInput({ label, value, onChange, type = "search", placeholder }) {
  return (
    <label className={value ? "review-input has-value" : "review-input"}>
      <span>{label}</span>
      <input
        type={type}
        value={value}
        placeholder={placeholder}
        onChange={(event) => onChange(event.target.value)}
        onKeyDown={(event) => {
          if (event.key === "Escape" && value) {
            event.preventDefault();
            onChange("");
          }
        }}
      />
    </label>
  );
}

function MapTable({ rows }) {
  return (
    <div className="table-wrap">
      <table className="table">
        <thead>
          <tr>
            <th scope="col">Data</th>
            <th scope="col">Jogador</th>
            <th scope="col">UID</th>
            <th scope="col">Movimento</th>
            <th scope="col">Estado</th>
          </tr>
        </thead>
        <tbody>
          {rows.map((row, index) => {
            const state = OUTCOMES.find((item) => item.value === row.outcome);
            return (
              <tr key={`${index}-${row.date ?? ""}-${row.fmUid ?? row.player}-${row.fromClub}-${row.toClub}-${row.outcome}`}>
                <td className="mono cell-sub">{formatBrDate(row.date)}</td>
                <td>
                  <span className="cell-main">{row.player}</span>
                  {row.league ? <span className="cell-sub">{row.league}</span> : null}
                </td>
                <td>
                  {row.fmUid ? <CopyButton value={row.fmUid} className="copy-value mono" title="Copiar">{row.fmUid}</CopyButton> : <span className="cell-sub">—</span>}
                </td>
                <td>
                  <span className="move-path">
                    <span className="club-tag">{row.fromClub || "?"}</span>
                    <span className="move-arrow" aria-hidden="true">→</span>
                    <span className="club-tag is-to">{row.toClub || "?"}</span>
                  </span>
                </td>
                <td><span className={`chip chip-${state?.tone ?? "muted"}`}>{state?.label ?? row.outcome}</span></td>
              </tr>
            );
          })}
        </tbody>
      </table>
    </div>
  );
}

function includes(haystack, needle) {
  const query = fold(needle);
  if (!query) return true;
  return fold(haystack).includes(query);
}

function inDates(value, from, to) {
  if (!from && !to) return true;
  if (!value) return true;
  const day = String(value).slice(0, 10);
  if (from && day < from) return false;
  if (to && day > to) return false;
  return true;
}

function fold(value) {
  return String(value ?? "")
    .normalize("NFD")
    .replace(/\p{M}/gu, "")
    .toLowerCase()
    .trim();
}
