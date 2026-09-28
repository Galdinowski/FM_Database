import { useEffect, useRef, useState } from "react";
import FilterBar, { EMPTY_FILTER, FILTER_FIELDS, sameFilter, trimmed } from "../components/FilterBar.jsx";
import { BusyRegion, Skeleton } from "../components/Loading.jsx";
import Notice from "../components/Notice.jsx";
import { api } from "../lib/api.js";
import { formatBrDate } from "../lib/dates.js";
import { scopeLabel } from "../lib/reviews.js";

const MAX_SAVED = 5;
const COUNT = new Intl.NumberFormat("pt-BR");

const REASONS = {
  "sem-origem": "Falta o clube de origem",
  "sem-destino": "Falta o clube de destino",
  "sem-clubes": "Faltam os dois clubes",
  "sem-jogador": "Falta o nome do jogador"
};

export default function ReviewPage() {
  const [filter, setFilter] = useState(EMPTY_FILTER);
  const [applied, setApplied] = useState(EMPTY_FILTER);
  const [lane, setLane] = useState("xml");
  const [pages, setPages] = useState({ xml: 1, incomplete: 1 });
  const [preview, setPreview] = useState(null);
  const [saved, setSaved] = useState([]);
  const [error, setError] = useState("");
  const [loading, setLoading] = useState(false);
  const [saving, setSaving] = useState(false);
  const [deleting, setDeleting] = useState(0);
  const [confirmId, setConfirmId] = useState(0);
  const [justSaved, setJustSaved] = useState(0);
  const request = useRef(0);

  useEffect(() => {
    api("/reviews").then(setSaved).catch((ex) => setError(ex.message));
  }, []);

  useEffect(() => {
    const next = trimmed(filter);
    if (sameFilter(next, applied)) return undefined;
    const timer = setTimeout(() => {
      setApplied(next);
      setPages({ xml: 1, incomplete: 1 });
    }, 350);
    return () => clearTimeout(timer);
  }, [filter, applied]);

  useEffect(() => {
    const id = ++request.current;
    const query = new URLSearchParams({ xmlPage: String(pages.xml), incompletePage: String(pages.incomplete) });
    for (const [key, value] of Object.entries(applied)) if (value) query.set(key, value);
    setLoading(true);
    setError("");
    api(`/reviews/preview?${query}`)
      .then((data) => {
        if (id !== request.current) return;
        setPreview(data);
      })
      .catch((ex) => {
        if (id !== request.current) return;
        setPreview(null);
        setError(ex.message);
      })
      .finally(() => {
        if (id === request.current) setLoading(false);
      });
  }, [applied, pages]);

  function patch(key, value) {
    setJustSaved(0);
    setFilter((current) => ({ ...current, [key]: value }));
  }

  function applyNow(next = filter) {
    const clean = trimmed(next);
    setFilter(clean);
    setApplied(clean);
    setPages({ xml: 1, incomplete: 1 });
  }

  async function saveReview() {
    setError("");
    setSaving(true);
    try {
      const review = await api("/reviews", { method: "POST", body: JSON.stringify(applied) });
      setSaved(await api("/reviews"));
      setJustSaved(review.id);
    } catch (ex) {
      setError(ex.message);
    } finally {
      setSaving(false);
    }
  }

  async function removeReview(id) {
    setError("");
    setDeleting(id);
    try {
      await api(`/reviews/${id}`, { method: "DELETE" });
      setSaved(await api("/reviews"));
      setConfirmId(0);
    } catch (ex) {
      setError(ex.message);
    } finally {
      setDeleting(0);
    }
  }

  const total = preview ? preview.xmlCount + preview.incompleteCount : 0;
  const full = saved.length >= MAX_SAVED;
  const typing = !sameFilter(trimmed(filter), applied);
  const duplicate = saved.find((item) => sameFilter(savedFilter(item), applied)
    && preview && item.xmlCount === preview.xmlCount && item.incompleteCount === preview.incompleteCount);
  const activeFilters = FILTER_FIELDS.filter((field) => applied[field.key]);

  return (
    <div className="review">
      <FilterBar
        filter={filter}
        applied={applied}
        typing={typing}
        idleNote="Sem filtro: a lista mostra todo o resultado gravado no mercado. O filtro aplica sozinho enquanto você digita."
        onChange={patch}
        onApply={applyNow}
      />

      {error ? <Notice tone="error">{error}</Notice> : null}

      {!preview && loading ? (
        <Skeleton variant="ledger" count={6} label="Separando o resultado gravado" />
      ) : preview ? (
        <>
          <Gate
            preview={preview}
            lane={lane}
            onLane={setLane}
          />

          <BusyRegion busy={loading} label="Atualizando a lista">
            {lane === "incomplete" && preview.incompleteCount > 0 ? (
              <ReasonStrip reasons={preview.reasons ?? {}} />
            ) : null}
            <MoveList
              lane={lane}
              items={lane === "xml" ? preview.xmlItems : preview.incompleteItems}
              page={lane === "xml" ? preview.xmlPage : preview.incompletePage}
              pageCount={lane === "xml" ? preview.xmlPageCount : preview.incompletePageCount}
              count={lane === "xml" ? preview.xmlCount : preview.incompleteCount}
              pageSize={preview.pageSize}
              filtered={activeFilters.length > 0}
              onPage={(next) => setPages((current) => ({ ...current, [lane]: next }))}
            />
          </BusyRegion>

          <SaveDock
            total={total}
            preview={preview}
            full={full}
            typing={typing || loading}
            saving={saving}
            duplicate={duplicate}
            justSaved={justSaved}
            onSave={saveReview}
          />
        </>
      ) : null}

      <SavedSlots
        saved={saved}
        applied={applied}
        confirmId={confirmId}
        deleting={deleting}
        justSaved={justSaved}
        onUse={(item) => {
          const next = savedFilter(item);
          setJustSaved(0);
          applyNow(next);
        }}
        onAskDelete={setConfirmId}
        onDelete={removeReview}
      />
    </div>
  );
}

function Gate({ preview, lane, onLane }) {
  const total = preview.xmlCount + preview.incompleteCount;
  const share = total ? preview.xmlCount / total : 0;
  return (
    <section className="gate" aria-label="Separação do resultado" style={{ "--share": share }}>
      <header className="gate-head">
        <p className="kicker">Resultado gravado no mercado</p>
        <p className="gate-period mono">
          {preview.dateFrom ? `${formatBrDate(preview.dateFrom)} – ${formatBrDate(preview.dateTo)}` : "sem período"}
          <span> · {COUNT.format(total)} {total === 1 ? "movimento" : "movimentos"}</span>
        </p>
      </header>
      <div className="gate-bar" role="tablist" aria-label="Grupo">
        <GateSide
          id="xml"
          lane={lane}
          count={preview.xmlCount}
          title="Vão para o XML"
          detail="Clube de origem e de destino conhecidos. Saída para sem clube também entra."
          onLane={onLane}
        />
        <GateSide
          id="incomplete"
          lane={lane}
          count={preview.incompleteCount}
          title="Ficam de fora"
          detail="Falta um clube ou o jogador. Não entram no XML."
          onLane={onLane}
        />
      </div>
      <div className="gate-meter" aria-hidden="true">
        <span className="gate-fill" />
      </div>
    </section>
  );
}

function GateSide({ id, lane, count, title, detail, onLane }) {
  return (
    <button
      type="button"
      role="tab"
      className={`gate-side gate-${id}`}
      aria-selected={lane === id}
      onClick={() => onLane(id)}
    >
      <strong className="gate-count">{COUNT.format(count)}</strong>
      <span className="gate-title">{title}</span>
      <span className="gate-detail">{detail}</span>
    </button>
  );
}

function ReasonStrip({ reasons }) {
  const entries = Object.entries(reasons).sort((left, right) => right[1] - left[1]);
  if (!entries.length) return null;
  return (
    <ul className="reason-strip" aria-label="Por que ficaram de fora">
      {entries.map(([key, count]) => (
        <li key={key}>
          <span className="reason-count mono">{COUNT.format(count)}</span>
          {REASONS[key] ?? key}
        </li>
      ))}
    </ul>
  );
}

function MoveList({ lane, items, page, pageCount, count, pageSize, filtered, onPage }) {
  if (!items?.length) {
    return (
      <p className="empty">
        {lane === "xml"
          ? filtered ? "Nenhum movimento com esse filtro vai para o XML." : "Nenhum movimento vai para o XML neste resultado."
          : filtered ? "Nada ficou de fora com esse filtro." : "Nada ficou de fora. Tudo vai para o XML."}
      </p>
    );
  }

  const first = (page - 1) * pageSize + 1;
  const last = first + items.length - 1;
  return (
    <div className="moves">
      <ol className="moves-list">
        {items.map((item) => (
          <li key={`${item.playerId}-${item.date}-${item.from}-${item.to}`} className={item.reason ? "move is-out" : "move"}>
            <time className="move-date mono" dateTime={item.date ?? undefined}>{formatBrDate(item.date)}</time>
            <div className="move-who">
              <strong>{item.player || "Sem nome"}</strong>
              <span className="move-meta">{[item.league, item.type].filter(Boolean).join(" · ") || "sem liga"}</span>
            </div>
            <div className="move-path">
              <Club name={item.from} missing={item.reason === "sem-origem" || item.reason === "sem-clubes"} role="origem" />
              <span className="move-arrow" aria-hidden="true">→</span>
              <Club name={item.to} missing={item.reason === "sem-destino" || item.reason === "sem-clubes"} role="destino" />
            </div>
            {item.reason ? <span className="move-reason">{REASONS[item.reason] ?? "Incompleto"}</span> : null}
          </li>
        ))}
      </ol>
      <nav className="pager" aria-label="Páginas">
        <p className="mono">{COUNT.format(first)}–{COUNT.format(last)} de {COUNT.format(count)}</p>
        {pageCount > 1 ? (
          <div className="pager-buttons">
            <button type="button" className="btn" disabled={page <= 1} onClick={() => onPage(page - 1)}>← Anterior</button>
            <span className="hint">Página <strong>{page}</strong> de {pageCount}</span>
            <button type="button" className="btn" disabled={page >= pageCount} onClick={() => onPage(page + 1)}>Próxima →</button>
          </div>
        ) : null}
      </nav>
    </div>
  );
}

function Club({ name, missing, role }) {
  if (missing) return <span className="club-tag is-missing">sem {role}</span>;
  return <span className={role === "destino" ? "club-tag is-to" : "club-tag"}>{name || "sem clube"}</span>;
}

function SaveDock({ total, preview, full, typing, saving, duplicate, justSaved, onSave }) {
  let note = `Salva esta lista como está: ${COUNT.format(preview.xmlCount)} no XML e ${COUNT.format(preview.incompleteCount)} de fora. É ela que segue para Gerar XML.`;
  if (full) note = "Já há 5 revisões salvas. Apague uma abaixo para guardar esta.";
  else if (total === 0) note = "Nada para salvar com esse filtro.";
  else if (justSaved) note = "Revisão salva. Já aparece em Gerar XML.";
  else if (duplicate) note = "Já existe uma revisão salva igual a esta.";

  return (
    <div className={justSaved ? "save-dock is-done" : "save-dock"}>
      <p className="save-dock-note" role="status">{note}</p>
      <button
        type="button"
        className="btn btn-primary"
        disabled={saving || typing || full || total === 0 || Boolean(duplicate)}
        onClick={onSave}
      >
        {saving ? "Salvando…" : "Salvar revisão"}
      </button>
    </div>
  );
}

function SavedSlots({ saved, applied, confirmId, deleting, justSaved, onUse, onAskDelete, onDelete }) {
  const empty = Math.max(0, MAX_SAVED - saved.length);
  return (
    <section className="slots" aria-label="Revisões salvas">
      <header className="slots-head">
        <h2>Revisões salvas</h2>
        <span className="mono">{saved.length} de {MAX_SAVED}</span>
      </header>
      <ul className="slots-list">
        {saved.map((item) => {
          const current = sameFilter(savedFilter(item), applied);
          const asking = confirmId === item.id;
          return (
            <li key={item.id} className={`slot${current ? " is-current" : ""}${justSaved === item.id ? " is-new" : ""}`}>
              <button type="button" className="slot-open" onClick={() => onUse(item)} title="Mostrar a lista com o filtro desta revisão">
                <span className="slot-scope">{scopeLabel(item)}</span>
                <span className="slot-period mono">{formatBrDate(item.dateFrom)} – {formatBrDate(item.dateTo)}</span>
                <span className="slot-counts">
                  <span className="slot-in">{COUNT.format(item.xmlCount)} no XML</span>
                  <span className="slot-out">{COUNT.format(item.incompleteCount)} de fora</span>
                </span>
              </button>
              {asking ? (
                <div className="slot-confirm">
                  <button type="button" className="btn btn-reject" disabled={deleting === item.id} onClick={() => onDelete(item.id)}>
                    {deleting === item.id ? "Apagando…" : "Apagar mesmo"}
                  </button>
                  <button type="button" className="btn btn-ghost" onClick={() => onAskDelete(0)}>Manter</button>
                </div>
              ) : (
                <button type="button" className="btn btn-ghost slot-delete" onClick={() => onAskDelete(item.id)} aria-label={`Apagar ${scopeLabel(item)}`}>
                  Apagar
                </button>
              )}
            </li>
          );
        })}
        {Array.from({ length: empty }, (_, index) => (
          <li key={`free-${index}`} className="slot is-free" aria-hidden="true">
            <span>Espaço livre</span>
          </li>
        ))}
      </ul>
    </section>
  );
}

function savedFilter(item) {
  return { team: item.team ?? "", league: item.league ?? "", player: item.player ?? "" };
}