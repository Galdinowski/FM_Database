import { useEffect, useRef, useState, useSyncExternalStore } from "react";
import FilterBar, { EMPTY_FILTER, FILTER_FIELDS, sameFilter, trimmed } from "../components/FilterBar.jsx";
import { BusyRegion, Skeleton } from "../components/Loading.jsx";
import MovementDialog from "../components/MovementDialog.jsx";
import Notice from "../components/Notice.jsx";
import { api } from "../lib/api.js";
import { formatBrDate, isoDaysAgo, isoToday } from "../lib/dates.js";
import { knownFee } from "../lib/labels.js";
import { getRole, setRole, subscribeRole } from "../lib/role.js";

const COUNT = new Intl.NumberFormat("pt-BR");
const PRESETS = [7, 30, 90, 180];
const MAX_SPAN_DAYS = 365;
const DAY_MS = 86_400_000;

export default function MarketPage() {
  const role = useSyncExternalStore(subscribeRole, getRole);
  const admin = role === "admin";
  const [state, setState] = useState(null);
  const [dateFrom, setDateFrom] = useState("");
  const [dateTo, setDateTo] = useState("");
  const [view, setView] = useState("published");
  const [filter, setFilter] = useState(EMPTY_FILTER);
  const [applied, setApplied] = useState(EMPTY_FILTER);
  const [page, setPage] = useState(1);
  const [result, setResult] = useState(null);
  const [loading, setLoading] = useState(false);
  const [listError, setListError] = useState("");
  const [action, setAction] = useState("");
  const [error, setError] = useState("");
  const [movement, setMovement] = useState(null);
  const [reload, setReload] = useState(0);
  const request = useRef(0);

  const ready = state !== null;
  const source = admin && view === "draft" && state?.stagingReady ? "draft" : "published";

  useEffect(() => {
    refreshState()
      .then((next) => {
        if (next.stagingReady) setView("draft");
      })
      .catch((ex) => setError(ex.message));
  }, []);

  useEffect(() => {
    const next = trimmed(filter);
    if (sameFilter(next, applied)) return undefined;
    const timer = setTimeout(() => {
      setApplied(next);
      setPage(1);
    }, 350);
    return () => clearTimeout(timer);
  }, [filter, applied]);

  useEffect(() => {
    if (!ready) return;
    const id = ++request.current;
    const query = new URLSearchParams({ page: String(page) });
    for (const [key, value] of Object.entries(applied)) if (value) query.set(key, value);
    setLoading(true);
    setListError("");
    api(`${source === "draft" ? "/window/draft" : "/window"}?${query}`)
      .then((data) => {
        if (id === request.current) setResult(data);
      })
      .catch((ex) => {
        if (id !== request.current) return;
        setResult(null);
        setListError(ex.message);
      })
      .finally(() => {
        if (id === request.current) setLoading(false);
      });
  }, [ready, source, applied, page, reload]);

  async function refreshState() {
    const data = await api("/window/state");
    setState(data);
    setDateFrom(data.periodFrom ?? data.suggestedFrom ?? isoDaysAgo(30));
    setDateTo(data.periodTo ?? data.suggestedTo ?? isoToday());
    return data;
  }

  function chooseRole(next) {
    setRole(next);
    setPage(1);
  }

  function showView(next) {
    setView(next);
    setPage(1);
  }

  function applyNow(next) {
    const clean = trimmed(next);
    setFilter(clean);
    setApplied(clean);
    setPage(1);
  }

  async function runAction(name, work) {
    setError("");
    setAction(name);
    try {
      await work();
    } catch (ex) {
      setError(ex.message);
    } finally {
      try {
        const next = await refreshState();
        showView(next.stagingReady ? "draft" : "published");
      } catch (ex) {
        setError((current) => current || ex.message);
      }
      setReload((count) => count + 1);
      setAction("");
    }
  }

  function search() {
    return runAction("fetch", async () => {
      await api("/window/period", { method: "PUT", body: JSON.stringify({ dateFrom, dateTo }) });
      await api("/window/fetch", { method: "POST" });
    });
  }

  function publish() {
    return runAction("save", () => api("/window/save", { method: "POST" }));
  }

  const typing = !sameFilter(trimmed(filter), applied);
  const filtered = FILTER_FIELDS.some((field) => applied[field.key]);

  return (
    <div className="market">
      <div className="market-bar">
        <PublishedSummary state={state} />
        <div className="mode-switch role-switch" role="tablist" aria-label="Ver a página como">
          <button type="button" role="tab" aria-selected={admin} onClick={() => chooseRole("admin")}>Admin</button>
          <button type="button" role="tab" aria-selected={!admin} onClick={() => chooseRole("user")}>Usuário</button>
        </div>
      </div>

      {admin ? (
        <UpdatePanel
          state={state}
          dateFrom={dateFrom}
          dateTo={dateTo}
          action={action}
          onDates={(from, to) => {
            setDateFrom(from);
            setDateTo(to);
          }}
          onSearch={search}
          onPublish={publish}
        />
      ) : null}

      {error ? <Notice tone="error">{error}</Notice> : null}

      <section className="market-results" aria-label="Movimentos">
        <header className="market-results-head">
          {admin && state?.stagingReady ? (
            <div className="mode-switch market-source" role="tablist" aria-label="Qual resultado mostrar">
              <button type="button" role="tab" aria-selected={source === "draft"} onClick={() => showView("draft")}>
                Pesquisa nova <span className="mono">{COUNT.format(state.stagingCount)}</span>
              </button>
              <button type="button" role="tab" aria-selected={source === "published"} onClick={() => showView("published")}>
                Publicado <span className="mono">{COUNT.format(state.storedCount)}</span>
              </button>
            </div>
          ) : (
            <h2>{admin ? "Publicado para o usuário" : "Mercado publicado"}</h2>
          )}
          {result?.dateFrom ? (
            <p className="mono market-period">{formatBrDate(result.dateFrom)} – {formatBrDate(result.dateTo)}</p>
          ) : null}
        </header>

        <FilterBar
          filter={filter}
          applied={applied}
          typing={typing}
          idleNote="Filtre por time, liga ou jogador. O filtro aplica sozinho enquanto você digita."
          onChange={(key, value) => setFilter((current) => ({ ...current, [key]: value }))}
          onApply={applyNow}
        />

        {source === "draft" ? (
          <Notice tone="warn">Esta é a pesquisa nova. O usuário ainda não vê estes movimentos: publique para trocar o que ele vê.</Notice>
        ) : null}

        {listError ? <Notice tone="error">{listError}</Notice> : null}

        {!result && (loading || !ready) ? (
          <Skeleton variant="ledger" count={8} label="Abrindo o mercado" />
        ) : result ? (
          <BusyRegion busy={loading} label="Atualizando a lista">
            <MarketList
              result={result}
              source={source}
              admin={admin}
              filtered={filtered}
              onOpen={setMovement}
              onClear={() => applyNow(EMPTY_FILTER)}
              onPage={setPage}
            />
          </BusyRegion>
        ) : null}
      </section>

      <MovementDialog movement={movement} onClose={() => setMovement(null)} />
    </div>
  );
}

function PublishedSummary({ state }) {
  if (!state) return <p className="market-summary hint">Carregando o mercado…</p>;
  if (!state.published) {
    return (
      <p className="market-summary">
        <span className="chip chip-muted">Nada publicado</span>
      </p>
    );
  }
  return (
    <p className="market-summary">
      <span className="chip chip-ok">Publicado</span>
      <strong>{COUNT.format(state.storedCount)}</strong> {state.storedCount === 1 ? "movimento" : "movimentos"}
      <span className="mono">{formatBrDate(state.publishedFrom)} – {formatBrDate(state.publishedTo)}</span>
    </p>
  );
}

function UpdatePanel({ state, dateFrom, dateTo, action, onDates, onSearch, onPublish }) {
  const busy = Boolean(action);
  const dateError = periodError(dateFrom, dateTo);
  const draft = Boolean(state?.stagingReady);
  const resume = state?.resumePages > 0;
  const paused = Boolean(state?.pauseReason) || resume;
  const changed = Boolean(state?.periodFrom) && (dateFrom !== state.periodFrom || dateTo !== state.periodTo);
  const today = isoToday();
  const upToDate = Boolean(state?.published) && state.publishedFrom === state.periodFrom && state.publishedTo === state.periodTo;

  const searchStep = changed ? "current" : draft || (upToDate && !paused) ? "done" : paused ? "warn" : "current";
  const publishStep = draft ? "current" : state?.published ? "done" : "idle";

  return (
    <section className="market-update" aria-label="Atualizar o mercado">
      <header className="market-update-head">
        <h2>Atualizar o mercado</h2>
        <p className="hint">Pesquise um período na Bzzoiro, confira a lista e publique. O usuário só vê o que foi publicado.</p>
      </header>

      <ol className="market-steps">
        <Step number={1} status={dateError ? "current" : "done"} title="Período">
          <div className="market-dates">
            <label className="field">
              <span>Desde</span>
              <input type="date" value={dateFrom} max={dateTo || today} onChange={(event) => onDates(event.target.value, dateTo)} />
            </label>
            <label className="field">
              <span>Até</span>
              <input type="date" value={dateTo} min={dateFrom} max={today} onChange={(event) => onDates(dateFrom, event.target.value)} />
            </label>
          </div>
          <div className="market-presets" role="group" aria-label="Atalhos de período">
            {PRESETS.map((days) => (
              <button
                key={days}
                type="button"
                className="preset"
                aria-pressed={dateTo === today && dateFrom === isoDaysAgo(days)}
                onClick={() => onDates(isoDaysAgo(days), today)}
              >
                {days} dias
              </button>
            ))}
          </div>
          {dateError ? <p className="market-step-note is-bad">{dateError}</p> : null}
        </Step>

        <Step number={2} status={searchStep} title="Pesquisar na API">
          <button type="button" className="btn btn-primary" disabled={busy || Boolean(dateError)} onClick={onSearch}>
            {action === "fetch" ? "Pesquisando…" : resume && !changed ? "Continuar pesquisa" : "Pesquisar"}
          </button>
          <p className={searchStep === "warn" ? "market-step-note is-warn" : "market-step-note"}>
            {searchNote({ state, draft, changed, resume, upToDate, dateFrom, dateTo })}
          </p>
        </Step>

        <Step number={3} status={publishStep} title="Publicar">
          <button type="button" className="btn btn-confirm" disabled={busy || !draft} onClick={onPublish}>
            {action === "save" ? "Publicando…" : "Publicar para o usuário"}
          </button>
          <p className="market-step-note">
            {draft
              ? `Troca o que o usuário vê por ${COUNT.format(state.stagingCount)} movimento(s) de ${formatBrDate(state.periodFrom)} a ${formatBrDate(state.periodTo)}. A revisão e o XML passam a usar esta lista.`
              : state?.published
                ? "Publicado e em dia. Faça uma pesquisa nova para atualizar."
                : "Disponível depois de uma pesquisa completa."}
          </p>
        </Step>
      </ol>
    </section>
  );
}

function Step({ number, status, title, children }) {
  return (
    <li className={`market-step is-${status}`}>
      <span className="market-step-num" aria-hidden="true">{status === "done" ? "✓" : number}</span>
      <div className="market-step-body">
        <h3>{title}</h3>
        {children}
      </div>
    </li>
  );
}

function searchNote({ state, draft, changed, resume, upToDate, dateFrom, dateTo }) {
  if (changed && draft) return "As datas mudaram. Pesquisar de novo descarta a pesquisa atual.";
  if (changed) return `Vai pesquisar de ${formatBrDate(dateFrom)} a ${formatBrDate(dateTo)}.`;
  if (draft) return `${COUNT.format(state.stagingCount)} movimento(s) encontrados. Confira a lista abaixo antes de publicar.`;
  if (resume || state?.pauseReason) {
    const parts = [];
    if (resume) parts.push(`${state.resumePages} página(s) já guardadas.`);
    if (state.pauseReason) parts.push(state.pauseReason);
    parts.push("Continue para completar a pesquisa.");
    return parts.join(" ");
  }
  if (upToDate) return "Este período já está publicado. Pesquise de novo para trazer movimentos recentes.";
  return "Busca os movimentos do período. Pode levar alguns segundos.";
}

function periodError(from, to) {
  if (!from || !to) return "Preencha as duas datas.";
  if (from > to) return "A data inicial está depois da final.";
  if ((Date.parse(to) - Date.parse(from)) / DAY_MS > MAX_SPAN_DAYS) return `O período não pode passar de ${MAX_SPAN_DAYS} dias.`;
  return "";
}

function MarketList({ result, source, admin, filtered, onOpen, onClear, onPage }) {
  const items = result.items ?? [];
  if (!items.length) {
    return (
      <div className="empty market-empty">
        <p>{emptyText({ result, source, admin, filtered })}</p>
        {filtered ? <button type="button" className="btn" onClick={onClear}>Limpar filtros</button> : null}
      </div>
    );
  }

  const first = (result.page - 1) * result.pageSize + 1;
  const last = first + items.length - 1;
  return (
    <div className="moves">
      <ol className="moves-list market-list">
        {items.map((item) => {
          const fee = knownFee(item);
          return (
            <li key={`${item.playerId}-${item.date}-${item.fromId}-${item.toId}`}>
              <button type="button" className="move market-move" onClick={() => onOpen(item)}>
                <time className="move-date mono" dateTime={item.date ?? undefined}>{formatBrDate(item.date)}</time>
                <span className="move-who">
                  <strong>{item.player || "Sem nome"}</strong>
                  <span className="move-meta">{[item.league, item.type].filter(Boolean).join(" · ") || "sem liga"}</span>
                </span>
                <span className="move-path">
                  <span className="club-tag">{item.from || "sem clube"}</span>
                  <span className="move-arrow" aria-hidden="true">→</span>
                  <span className="club-tag is-to">{item.to || "sem clube"}</span>
                </span>
                <span className={fee ? "market-fee" : "market-fee is-unknown"}>{fee ?? "—"}</span>
              </button>
            </li>
          );
        })}
      </ol>
      <nav className="pager" aria-label="Páginas">
        <p className="mono">{COUNT.format(first)}–{COUNT.format(last)} de {COUNT.format(result.total)}</p>
        {result.pageCount > 1 ? (
          <div className="pager-buttons">
            <button type="button" className="btn" disabled={result.page <= 1} onClick={() => onPage(result.page - 1)}>← Anterior</button>
            <span className="hint">Página <strong>{result.page}</strong> de {result.pageCount}</span>
            <button type="button" className="btn" disabled={result.page >= result.pageCount} onClick={() => onPage(result.page + 1)}>Próxima →</button>
          </div>
        ) : null}
      </nav>
    </div>
  );
}

function emptyText({ result, source, admin, filtered }) {
  if (filtered) return "Nenhum movimento com esse filtro.";
  if (source === "draft") return "A pesquisa não encontrou movimentos neste período.";
  if (!result.published) {
    return admin
      ? "Nada publicado ainda. Escolha um período, pesquise e publique."
      : "O admin ainda não publicou o mercado.";
  }
  return "O resultado publicado não tem movimentos.";
}
