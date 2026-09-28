import { useEffect, useState } from "react";
import CopyButton from "../components/CopyButton.jsx";
import { BusyRegion, Skeleton } from "../components/Loading.jsx";
import Notice from "../components/Notice.jsx";
import Pager from "../components/Pager.jsx";
import { DatabaseChoice } from "../components/Setup.jsx";
import { api } from "../lib/api.js";

const COUNT = new Intl.NumberFormat("pt-BR");

export default function BrowsePage() {
  const [databases, setDatabases] = useState(null);
  const [databaseId, setDatabaseId] = useState("");
  const [kind, setKind] = useState("players");
  const [query, setQuery] = useState("");
  const [submitted, setSubmitted] = useState("");
  const [squad, setSquad] = useState(null);
  const [page, setPage] = useState(1);
  const [result, setResult] = useState(null);
  const [error, setError] = useState("");
  const [busy, setBusy] = useState(false);

  useEffect(() => {
    api("/databases")
      .then((copies) => {
        setDatabases(copies);
        if (copies[0]) setDatabaseId(String(copies[0].id));
      })
      .catch((ex) => setError(ex.message));
  }, []);

  useEffect(() => {
    const next = query.trim();
    if (next === submitted) return undefined;
    const timer = setTimeout(() => {
      setSubmitted(next);
      setPage(1);
    }, 300);
    return () => clearTimeout(timer);
  }, [query, submitted]);

  useEffect(() => {
    if (!databaseId) return undefined;
    const controller = new AbortController();
    const params = new URLSearchParams({ kind, page: String(page) });
    if (submitted) params.set("q", submitted);
    setBusy(true);
    setError("");
    api(`/databases/${databaseId}/browse?${params}`, { signal: controller.signal })
      .then((data) => {
        setResult(data);
        if (data.page && data.page !== page) setPage(data.page);
      })
      .catch((ex) => {
        if (ex.name !== "AbortError") setError(ex.message);
      })
      .finally(() => {
        if (!controller.signal.aborted) setBusy(false);
      });
    return () => controller.abort();
  }, [databaseId, kind, page, submitted]);

  function search(next, nextSquad = null) {
    setQuery(next);
    setSubmitted(next);
    setSquad(nextSquad);
    setPage(1);
  }

  function showKind(next) {
    if (next === kind) return;
    setKind(next);
    setPage(1);
    setSquad(null);
  }

  function openSquad(club) {
    setKind("players");
    search(String(club.uid), club.name);
  }

  const selected = databases?.find((item) => String(item.id) === databaseId);
  const typing = query.trim() !== submitted;

  if (databases === null) {
    return error ? <Notice tone="error">{error}</Notice> : <Skeleton variant="card" count={2} label="Lendo as databases salvas" />;
  }

  return (
    <div className="stack">
      <DatabaseChoice
        databases={databases}
        value={databaseId}
        onChange={(id) => {
          setDatabaseId(id);
          setPage(1);
        }}
      />

      {error ? <Notice tone="error">{error}</Notice> : null}

      {selected ? (
        <section className="browse" aria-label="Consulta da database">
          <header className="browse-bar">
            <div className="mode-switch browse-kind" role="tablist" aria-label="O que mostrar">
              <button type="button" role="tab" aria-selected={kind === "players"} onClick={() => showKind("players")}>
                Jogadores <span className="mono">{COUNT.format(selected.playerCount)}</span>
              </button>
              <button type="button" role="tab" aria-selected={kind === "clubs"} onClick={() => showKind("clubs")}>
                Times <span className="mono">{COUNT.format(selected.clubCount)}</span>
              </button>
            </div>
            <label className={query ? "review-input browse-search has-value" : "review-input browse-search"}>
              <span>Busca</span>
              <input
                type="search"
                value={query}
                placeholder={kind === "clubs" ? "Nome, sigla ou UID do time" : "Nome, UID do jogador ou do time"}
                onChange={(event) => {
                  setQuery(event.target.value);
                  setSquad(null);
                }}
                onKeyDown={(event) => {
                  if (event.key === "Escape" && query) {
                    event.preventDefault();
                    search("");
                  }
                }}
              />
            </label>
          </header>

          <p className="hint browse-note" aria-live="polite">
            {typing ? "Buscando…" : submitted ? (
              <>
                {squad ? <>Elenco de <strong>{squad}</strong>: </> : <>Busca por “{submitted}”: </>}
                {result ? `${COUNT.format(result.total)} ${result.kind === "clubs" ? "times" : "jogadores"}` : "…"}
                {" "}
                <button type="button" className="filter-pill" onClick={() => search("")}>Limpar <span aria-hidden="true">×</span></button>
              </>
            ) : "Clique num UID para copiar. Em Times, “Ver elenco” lista os jogadores do time."}
          </p>

          {!result ? (
            <Skeleton variant="table" count={8} label="Lendo a database salva" />
          ) : (
            <BusyRegion busy={busy} label="Lendo a database salva">
              {result.kind === "clubs" ? (
                <ClubTable rows={result.clubs ?? []} onSquad={openSquad} />
              ) : (
                <PlayerTable rows={result.players ?? []} onClub={openSquad} />
              )}
              <Pager
                page={result.page}
                pageCount={result.pageCount}
                pageSize={result.pageSize}
                shown={(result.kind === "clubs" ? result.clubs : result.players)?.length ?? 0}
                total={result.total}
                onPage={setPage}
              />
            </BusyRegion>
          )}
        </section>
      ) : null}
    </div>
  );
}

function PlayerTable({ rows, onClub }) {
  if (!rows.length) return <p className="empty">Nenhum jogador com essa busca.</p>;
  return (
    <div className="table-wrap">
      <table className="table">
        <thead>
          <tr>
            <th scope="col">Jogador</th>
            <th scope="col">Tipo</th>
            <th scope="col">UID</th>
            <th scope="col">UID longo</th>
            <th scope="col">Time</th>
          </tr>
        </thead>
        <tbody>
          {rows.map((row, index) => (
            <tr key={`${row.uid}-${index}`}>
              <td>
                <span className="cell-main">{row.name || "Sem nome"}</span>
                {row.commonName && row.commonName !== row.name ? <span className="cell-sub">{row.commonName}</span> : null}
              </td>
              <td><span className="chip chip-muted">{row.kind}</span></td>
              <td><Uid value={row.uid} /></td>
              <td><Uid value={row.longUid} /></td>
              <td>
                {row.club ? (
                  <button type="button" className="cell-link" title="Ver o elenco deste time" onClick={() => onClub({ uid: row.clubUid, name: row.club })}>
                    {row.club}
                  </button>
                ) : <span className="cell-sub">sem time</span>}
                {row.clubUid ? <span className="cell-sub mono">{row.clubUid}</span> : null}
              </td>
            </tr>
          ))}
        </tbody>
      </table>
    </div>
  );
}

function ClubTable({ rows, onSquad }) {
  if (!rows.length) return <p className="empty">Nenhum time com essa busca.</p>;
  return (
    <div className="table-wrap">
      <table className="table">
        <thead>
          <tr>
            <th scope="col">Time</th>
            <th scope="col">UID</th>
            <th scope="col">UID longo</th>
            <th scope="col" className="is-num">Reputação</th>
            <th scope="col">Elenco</th>
            <th scope="col"><span className="visually-hidden">Ações</span></th>
          </tr>
        </thead>
        <tbody>
          {rows.map((row, index) => (
            <tr key={`${row.uid}-${index}`}>
              <td>
                <span className="cell-main">{row.name}</span>
                {row.shortName && row.shortName !== row.name ? <span className="cell-sub">{row.shortName}</span> : null}
              </td>
              <td><Uid value={row.uid} /></td>
              <td><Uid value={row.longUid} /></td>
              <td className="is-num mono">{COUNT.format(row.reputation)}</td>
              <td><span className={row.women ? "chip chip-warn" : "chip chip-muted"}>{row.women ? "Feminino" : "Masculino"}</span></td>
              <td className="is-end">
                <button type="button" className="btn btn-ghost btn-small" onClick={() => onSquad(row)}>Ver elenco →</button>
              </td>
            </tr>
          ))}
        </tbody>
      </table>
    </div>
  );
}

function Uid({ value }) {
  if (!value) return <span className="cell-sub">—</span>;
  return <CopyButton value={value} className="copy-value mono" title="Copiar">{value}</CopyButton>;
}