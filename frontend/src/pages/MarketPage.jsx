import { useEffect, useState } from "react";
import { BusyRegion, Skeleton } from "../components/Loading.jsx";
import MovementDialog from "../components/MovementDialog.jsx";
import Notice from "../components/Notice.jsx";
import SourcePicker from "../components/SourcePicker.jsx";
import { useProviders } from "../hooks/useProviders.js";
import { api } from "../lib/api.js";
import { clipIso, formatBrDate, isoDaysAgo, isoToday } from "../lib/dates.js";
import { clubName } from "../lib/labels.js";

const NO_GLOBAL_FEED =
  "Esta fonte não tem feed global. Escolha a Bzzoiro para o mercado ou informe teamId/playerId na Revisão.";
const NOTHING_STORED =
  "Nada salvo ainda. \"Atualizar da fonte\" busca a janela escolhida. Se a cota gratuita acabar, fica salvo até a última página que deu certo.";

export default function MarketPage() {
  const { providers, source, setSource, selected, error: providerError } = useProviders({ preferLatest: true });
  const canLatest = selected?.supportsLatestTransfers;
  const [team, setTeam] = useState("");
  const [league, setLeague] = useState("");
  const [player, setPlayer] = useState("");
  const [dateFrom, setDateFrom] = useState(() => isoDaysAgo(30));
  const [dateTo, setDateTo] = useState(() => isoToday());
  const [windows, setWindows] = useState([]);
  const [activeWindow, setActiveWindow] = useState("");
  const [page, setPage] = useState(1);
  const [feed, setFeed] = useState([]);
  const [pageSize, setPageSize] = useState(20);
  const [searched, setSearched] = useState(false);
  const [appliedFilters, setAppliedFilters] = useState({
    team: "",
    league: "",
    player: "",
    dateFrom: "",
    dateTo: "",
    total: 0,
    pageCount: 0
  });
  const [error, setError] = useState("");
  const [quotaWarning, setQuotaWarning] = useState("");
  const [fetchedAt, setFetchedAt] = useState("");
  const [stored, setStored] = useState(false);
  const [movement, setMovement] = useState(null);
  const [busy, setBusy] = useState(false);
  const [busyLabel, setBusyLabel] = useState("");

  useEffect(() => {
    api("/transfers/windows")
      .then((data) => setWindows(data.windows ?? []))
      .catch(() => setWindows([]));
  }, []);

  useEffect(() => {
    if (searched || activeWindow) return;
    const days = selected?.transferLookbackDays ?? 30;
    setDateFrom(isoDaysAgo(days));
    setDateTo(isoToday());
  }, [selected?.source, selected?.transferLookbackDays, searched, activeWindow]);

  async function loadMarket(override) {
    if (!source) {
      setError("Escolha uma fonte configurada.");
      return;
    }
    const refresh = Boolean(override?.refresh);
    if (refresh && !canLatest) {
      setError(NO_GLOBAL_FEED);
      return;
    }
    const from = override?.dateFrom ?? dateFrom;
    const to = override?.dateTo ?? dateTo;
    const nextPage = override?.page ?? 1;
    const teamText = team.trim();
    const leagueText = league.trim();
    const playerText = player.trim();
    const searchWholeSnapshot = !refresh && Boolean(teamText || leagueText || playerText);
    if (!searchWholeSnapshot && from && to && from > to) {
      setError("A data inicial não pode ser depois da data final.");
      return;
    }
    setError("");
    if (refresh) setQuotaWarning("");
    setBusyLabel(
      refresh
        ? `Consultando ${selected?.displayName ?? "a fonte"} de ${formatBrDate(from)} a ${formatBrDate(to)}`
        : override?.page
        ? `Carregando a página ${nextPage}`
        : searchWholeSnapshot
        ? "Buscando em todos os movimentos salvos"
        : "Filtrando os movimentos salvos"
    );
    setBusy(true);
    try {
      const params = new URLSearchParams({ source, page: String(nextPage) });
      if (teamText) params.set("team", teamText);
      if (leagueText) params.set("league", leagueText);
      if (playerText) params.set("player", playerText);
      if (!searchWholeSnapshot && from) params.set("dateFrom", from);
      if (!searchWholeSnapshot && to) params.set("dateTo", to);
      if (refresh) params.set("refresh", "true");
      const data = await api(`/transfers?${params}`);
      setFeed(data.items ?? []);
      setPageSize(data.pageSize ?? 20);
      setStored(Boolean(data.stored));
      setFetchedAt(data.fetchedAt ?? "");
      setAppliedFilters({
        team: teamText,
        league: leagueText,
        player: playerText,
        dateFrom: data.dateFrom ?? from,
        dateTo: data.dateTo ?? to,
        total: data.total ?? (data.items ?? []).length,
        pageCount: data.pageCount ?? 0
      });
      setPage(data.page ?? nextPage);
      setSearched(true);
      setMovement(null);
      setQuotaWarning(data.warning ?? "");
    } catch (ex) {
      if (ex.code === "quota") {
        setQuotaWarning(ex.message);
      } else {
        setError(ex.message);
        if (refresh) return;
        setFeed([]);
        setSearched(true);
      }
    } finally {
      setBusy(false);
    }
  }

  useEffect(() => {
    if (source !== "bzzoiro") return;
    loadMarket();
    // The stored snapshot is loaded once per source. Filters stay local until submit.
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [source]);

  function applyWindow(preset) {
    const from = preset.dateFrom;
    const to = clipIso(preset.dateTo);
    setDateFrom(from);
    setDateTo(to);
    setActiveWindow(preset.id);
    loadMarket({ dateFrom: from, dateTo: to, refresh: true });
  }

  const hasNameFilters = Boolean(appliedFilters.team || appliedFilters.league || appliedFilters.player);
  const typingNameFilter = Boolean(team.trim() || league.trim() || player.trim());
  const pageCount = appliedFilters.pageCount ?? 0;
  const safePage = pageCount === 0 ? 1 : Math.min(page, pageCount);
  const shownTotal = appliedFilters.total ?? feed.length;
  const minDay = isoDaysAgo(365);
  const maxDay = isoToday();

  return (
    <div className="stack">
      <section className="panel stack" aria-label="Fonte e filtros">
        <SourcePicker providers={providers} source={source} setSource={setSource} selected={selected} />

        {windows.length ? (
          <div className="windows" role="group" aria-label="Janelas de transferências">
            {windows.map((preset) => (
              <button
                key={preset.id}
                type="button"
                className="window"
                aria-pressed={activeWindow === preset.id}
                title={preset.note}
                disabled={busy || !source || !canLatest}
                onClick={() => applyWindow(preset)}
              >
                <strong>{preset.label}</strong>
                <span>{formatBrDate(preset.dateFrom)} – {formatBrDate(preset.dateTo)}</span>
              </button>
            ))}
          </div>
        ) : null}

        <form
          className="filters"
          onSubmit={(event) => {
            event.preventDefault();
            loadMarket();
          }}
        >
          <label className="field">
            <span>Time</span>
            <input value={team} onChange={(e) => setTeam(e.target.value)} placeholder="Barcelona" />
          </label>
          <label className="field">
            <span>Liga</span>
            <input value={league} onChange={(e) => setLeague(e.target.value)} placeholder="Premier League" />
          </label>
          <label className="field">
            <span>Jogador</span>
            <input value={player} onChange={(e) => setPlayer(e.target.value)} placeholder="Nome do jogador" />
          </label>
          <label className={typingNameFilter ? "field is-inactive" : "field"}>
            <span>Desde</span>
            <input
              type="date"
              value={dateFrom}
              min={minDay}
              max={maxDay}
              onChange={(e) => { setActiveWindow(""); setDateFrom(e.target.value); }}
            />
          </label>
          <label className={typingNameFilter ? "field is-inactive" : "field"}>
            <span>Até</span>
            <input
              type="date"
              value={dateTo}
              min={minDay}
              max={maxDay}
              onChange={(e) => { setActiveWindow(""); setDateTo(e.target.value); }}
            />
          </label>
          {typingNameFilter ? (
            <p className="hint filters-hint">
              Com time, liga ou jogador preenchidos, a busca cobre todos os movimentos salvos e ignora Desde/Até.
            </p>
          ) : null}
          <div className="filters-actions">
            <button type="submit" className="btn btn-primary" disabled={busy || !source}>
              {busy && !stored ? "Carregando…" : "Filtrar"}
            </button>
            <button
              type="button"
              className="btn"
              disabled={busy || !source || !canLatest}
              onClick={() => loadMarket({ refresh: true })}
            >
              {busy ? "Atualizando…" : "Atualizar da fonte"}
            </button>
          </div>
        </form>
      </section>

      {selected && !selected.supportsLatestTransfers ? <Notice tone="warn">{NO_GLOBAL_FEED}</Notice> : null}
      {selected && !selected.supportsLeagueFilter && league.trim() ? (
        <Notice tone="warn">
          Esta fonte pode não trazer o nome da competição em todas as linhas. O filtro de liga só encontra as que tiverem.
        </Notice>
      ) : null}
      {selected && !selected.supportsTransferWindow ? (
        <Notice tone="warn">Esta fonte não aceita intervalo na API. Desde/Até só recortam o que já veio no feed.</Notice>
      ) : null}
      {quotaWarning ? <Notice tone="warn">{quotaWarning}</Notice> : null}
      {providerError || error ? <Notice tone="error">{providerError || error}</Notice> : null}
      {stored && fetchedAt ? (
        <Notice>
          Última atualização salva em {formatBrDate(String(fetchedAt).slice(0, 10))}. Filtrar não consulta a fonte de novo.
        </Notice>
      ) : null}

      {busy && feed.length === 0 ? (
        <Skeleton variant="ledger" count={8} label={busyLabel} />
      ) : !searched ? (
        <p className="empty">{NOTHING_STORED}</p>
      ) : feed.length === 0 ? (
        <p className="empty">
          {!stored && source === "bzzoiro"
            ? NOTHING_STORED
            : hasNameFilters
            ? "Nenhum movimento salvo com esse time, liga ou jogador. Confira a grafia ou atualize da fonte com uma janela maior."
            : "O feed veio vazio neste intervalo."}
        </p>
      ) : (
        <BusyRegion busy={busy} label={busyLabel}>
          <div className="ledger-meta">
            <span><strong>{shownTotal}</strong> {hasNameFilters ? "encontrados em todo o snapshot" : "no snapshot"}</span>
            <span>{formatBrDate(appliedFilters.dateFrom)} – {formatBrDate(appliedFilters.dateTo)}</span>
            <span>{pageSize} por página</span>
          </div>
          <div className="ledger">
            <div className="ledger-head" aria-hidden="true">
              <span>Data</span>
              <span>Jogador</span>
              <span>De</span>
              <span>Para</span>
              <span>Tipo</span>
            </div>
            <ol>
              {feed.map((item) => (
                <li key={`${item.playerId}-${item.date}-${item.fromId}-${item.toId}`}>
                  <button type="button" className="move-row" onClick={() => setMovement(item)}>
                    <time dateTime={item.date ?? undefined}>{formatBrDate(item.date)}</time>
                    <strong>{item.player}</strong>
                    <span className="club from">{clubName(item.from)}</span>
                    <span className="club to">{clubName(item.to)}</span>
                    <span className="league">{item.type ?? item.league ?? "transfer"}</span>
                  </button>
                </li>
              ))}
            </ol>
          </div>
          <nav className="pager" aria-label="Paginação">
            <button
              type="button"
              className="btn"
              disabled={safePage <= 1 || busy}
              onClick={() => loadMarket({ page: safePage - 1 })}
            >
              ← Anterior
            </button>
            <p>Página <strong>{safePage}</strong> de {pageCount}</p>
            <button
              type="button"
              className="btn"
              disabled={safePage >= pageCount || busy}
              onClick={() => loadMarket({ page: safePage + 1 })}
            >
              Próxima →
            </button>
          </nav>
        </BusyRegion>
      )}

      <MovementDialog movement={movement} onClose={() => setMovement(null)} />
    </div>
  );
}
