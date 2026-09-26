import { useEffect, useMemo, useState } from "react";
import ChangeTable from "../components/ChangeTable.jsx";
import { BusyRegion, Skeleton } from "../components/Loading.jsx";
import Notice from "../components/Notice.jsx";
import SourcePicker from "../components/SourcePicker.jsx";
import Stats from "../components/Stats.jsx";
import { useProviders } from "../hooks/useProviders.js";
import { api } from "../lib/api.js";
import { formatBrDate } from "../lib/dates.js";
import { downloadXml } from "../lib/download.js";

const MAP_LABEL = "Lendo o fm.exe e o mercado salvo (cerca de um minuto)";
const PAGE_SIZE = 40;
const OUTCOMES = [
  ["", "Todos os estados"],
  ["exportado", "Exportado"],
  ["nome ambíguo na database", "Nome ambíguo"],
  ["sem jogador na database", "Sem jogador"],
  ["clube FM não resolvido", "Clube a resolver"],
  ["já coberto por transferência mais recente", "Movimento anterior"]
];

let pendingMapRequest = null;

export default function DatabasePage() {
  const { providers, source, setSource, selected, error: providerError } = useProviders({ preferLatest: true });
  const [result, setResult] = useState(null);
  const [error, setError] = useState("");
  const [busy, setBusy] = useState(false);
  const [player, setPlayer] = useState("");
  const [club, setClub] = useState("");
  const [league, setLeague] = useState("");
  const [outcome, setOutcome] = useState("");
  const [dateFrom, setDateFrom] = useState("");
  const [dateTo, setDateTo] = useState("");
  const [page, setPage] = useState(1);

  const filtered = useMemo(() => {
    const rows = result?.rows ?? [];
    return rows.filter((row) =>
      includes(row.player, player) &&
      (includes(row.fromClub, club) || includes(row.toClub, club)) &&
      includes(row.league, league) &&
      (!outcome || row.outcome === outcome) &&
      inDates(row.date, dateFrom, dateTo)
    );
  }, [result, player, club, league, outcome, dateFrom, dateTo]);

  const pageCount = filtered.length === 0 ? 0 : Math.ceil(filtered.length / PAGE_SIZE);
  const safePage = pageCount === 0 ? 1 : Math.min(page, pageCount);
  const visible = filtered.slice((safePage - 1) * PAGE_SIZE, safePage * PAGE_SIZE);
  const rows = visible.map((row, index) => ({
    key: `${safePage}-${index}-${row.date ?? ""}-${row.fmUid ?? row.player}-${row.fromClub}-${row.toClub}-${row.outcome}`,
    player: row.player,
    uid: row.fmUid,
    from: row.fromClub,
    to: row.toClub,
    league: row.league,
    dateLabel: formatBrDate(row.date),
    state: row.outcome
  }));

  function changeFilter(setter) {
    return (event) => {
      setter(event.target.value);
      setPage(1);
    };
  }

  async function mapDatabase(selectedSource, { reuse = false } = {}) {
    setError("");
    setBusy(true);
    try {
      if (reuse && pendingMapRequest) {
        setResult(await pendingMapRequest);
        return;
      }
      const request = api("/database/map", {
        method: "POST",
        body: JSON.stringify({ source: selectedSource || source })
      });
      if (reuse) pendingMapRequest = request;
      try {
        setResult(await request);
        setPage(1);
      } finally {
        if (pendingMapRequest === request) pendingMapRequest = null;
      }
    } catch (ex) {
      setError(ex.message);
    } finally {
      setBusy(false);
    }
  }

  useEffect(() => {
    if (!source) return;
    mapDatabase(source, { reuse: true });
    // Starts once per visit when the latest source is known. A second StrictMode mount reuses the same request.
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [source]);

  return (
    <div className="stack">
      <section className="panel filters" aria-label="Mapeamento">
        <SourcePicker providers={providers} source={source} setSource={setSource} selected={selected} />
        <div className="filters-actions">
          <button type="button" className="btn btn-primary" onClick={() => mapDatabase(source)} disabled={busy || !source}>
            {busy ? "Mapeando…" : "Mapear de novo"}
          </button>
          <button type="button" className="btn" onClick={() => downloadXml(result?.xml, "fm26-database-map.xml")} disabled={!result?.xml}>
            Baixar XML
          </button>
        </div>
      </section>

      {providerError || error ? <Notice tone="error">{providerError || error}</Notice> : null}
      {busy && !result ? (
        <Skeleton variant="table" count={6} label={MAP_LABEL} />
      ) : result ? (
        <BusyRegion busy={busy} label={MAP_LABEL}>
          <p className="meta">
            Build <span className="mono">{result.fileVersion}</span>
            {result.dateFrom ? ` · transferências de ${formatBrDate(result.dateFrom)} a ${formatBrDate(result.dateTo)}` : ""}
          </p>
          <Stats
            items={[
              { label: "Pessoas", value: result.persons },
              { label: "Jogadores com nome", value: result.playersNamed },
              { label: "Transferências", value: result.transfers },
              { label: "No XML", value: result.exported, tone: "ok" },
              { label: "Ambíguos", value: result.ambiguous, tone: "warn" },
              { label: "Sem jogador", value: result.unmatched },
              { label: "Clube a resolver", value: result.clubsUnresolved }
            ]}
          />
          {result.transferError ? <Notice tone="error">{result.transferError}</Notice> : null}

          <form
            className="panel filters"
            aria-label="Busca na tabela"
            onSubmit={(event) => event.preventDefault()}
          >
            <label className="field">
              <span>Jogador</span>
              <input value={player} onChange={changeFilter(setPlayer)} placeholder="Nome" />
            </label>
            <label className="field">
              <span>Clube</span>
              <input value={club} onChange={changeFilter(setClub)} placeholder="Origem ou destino" />
            </label>
            <label className="field">
              <span>Liga</span>
              <input value={league} onChange={changeFilter(setLeague)} placeholder="Premier League" />
            </label>
            <label className="field">
              <span>Estado</span>
              <select value={outcome} onChange={changeFilter(setOutcome)}>
                {OUTCOMES.map(([value, label]) => (
                  <option key={value || "all"} value={value}>{label}</option>
                ))}
              </select>
            </label>
            <label className="field">
              <span>Desde</span>
              <input type="date" value={dateFrom} onChange={changeFilter(setDateFrom)} />
            </label>
            <label className="field">
              <span>Até</span>
              <input type="date" value={dateTo} onChange={changeFilter(setDateTo)} />
            </label>
            <p className="hint filters-hint">
              Os filtros só recortam esta tabela. As contagens e o XML usam o mercado inteiro salvo.
            </p>
          </form>

          <div className="ledger-meta">
            <span><strong>{filtered.length}</strong> de {result.rows?.length ?? 0} linhas</span>
            <span>{PAGE_SIZE} por página</span>
          </div>
          {rows.length ? (
            <ChangeTable uidLabel="UID" rows={rows} showDate showLeague />
          ) : (result.rows?.length ?? 0) > 0 ? (
            <p className="empty">Nenhuma linha com esses filtros.</p>
          ) : (
            <p className="empty">O mercado salvo não tem transferências neste intervalo.</p>
          )}
          {pageCount > 1 ? (
            <nav className="pager" aria-label="Paginação">
              <button type="button" className="btn" disabled={safePage <= 1} onClick={() => setPage(safePage - 1)}>
                ← Anterior
              </button>
              <p>Página <strong>{safePage}</strong> de {pageCount}</p>
              <button type="button" className="btn" disabled={safePage >= pageCount} onClick={() => setPage(safePage + 1)}>
                Próxima →
              </button>
            </nav>
          ) : null}
          {result.xml ? <pre className="xml">{result.xml}</pre> : <p className="empty">Nenhum movimento entrou no XML.</p>}
        </BusyRegion>
      ) : null}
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
