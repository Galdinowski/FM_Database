import { useState } from "react";
import Chip from "../components/Chip.jsx";
import ClubField from "../components/ClubField.jsx";
import { BusyRegion, Skeleton } from "../components/Loading.jsx";
import Notice from "../components/Notice.jsx";
import SourcePicker from "../components/SourcePicker.jsx";
import { useProviders } from "../hooks/useProviders.js";
import { api } from "../lib/api.js";
import { formatBrDate } from "../lib/dates.js";
import { matchStatus } from "../lib/labels.js";

export default function ReviewPage() {
  const { providers, source, setSource, selected, error: providerError } = useProviders({
    preferredSource: "bzzoiro"
  });
  const [teamId, setTeamId] = useState("");
  const [playerApiId, setPlayerApiId] = useState("");
  const [force, setForce] = useState(false);
  const [items, setItems] = useState([]);
  const [onlyIncomplete, setOnlyIncomplete] = useState(false);
  const [error, setError] = useState("");
  const [busy, setBusy] = useState(false);
  const canLatest = selected?.supportsLatestTransfers;
  const canSync = Boolean(source) && (canLatest || teamId || playerApiId);
  const scoped = Boolean(teamId || playerApiId);
  const incompleteCount = items.filter(isIncomplete).length;
  const visible = onlyIncomplete ? items.filter(isIncomplete) : items;
  const syncLabel = playerApiId
    ? `Sincronizando o jogador ${playerApiId} e pontuando candidatos`
    : teamId
    ? `Sincronizando o clube ${teamId} e pontuando candidatos`
    : "Sincronizando o mercado atual e pontuando candidatos";

  async function load() {
    setError("");
    setBusy(true);
    try {
      const body = { source, force };
      if (playerApiId) body.playerId = playerApiId;
      else if (teamId) body.teamId = teamId;
      const data = await api("/sync/transfers", {
        method: "POST",
        body: JSON.stringify(body)
      });
      setItems(data.items ?? []);
    } catch (ex) {
      setError(ex.message);
    } finally {
      setBusy(false);
    }
  }

  async function decide(path, body) {
    setError("");
    const updated = await api(path, { method: "POST", body: JSON.stringify(body) });
    setItems((current) => current.map((item) => (item.matchKey === updated.matchKey ? updated : item)));
  }

  return (
    <div className="stack">
      <form
        className="panel filters"
        onSubmit={(event) => {
          event.preventDefault();
          load();
        }}
      >
        <SourcePicker providers={providers} source={source} setSource={setSource} selected={selected} />
        <label className="field">
          <span>teamId</span>
          <input value={teamId} onChange={(e) => setTeamId(e.target.value)} placeholder="Opcional" inputMode="numeric" />
        </label>
        <label className="field">
          <span>playerId</span>
          <input value={playerApiId} onChange={(e) => setPlayerApiId(e.target.value)} placeholder="Opcional" inputMode="numeric" />
        </label>
        <label className="check">
          <input type="checkbox" checked={force} onChange={(e) => setForce(e.target.checked)} />
          Ignorar cache e consultar a API
        </label>
        <div className="filters-actions">
          <button type="submit" className="btn btn-primary" disabled={busy || !canSync}>
            {busy ? "Sincronizando…" : canLatest && !scoped ? "Sincronizar mercado atual" : "Sincronizar"}
          </button>
        </div>
      </form>

      {selected?.supportsLatestTransfers && !scoped ? (
        <Notice>Sem teamId ou playerId, sincroniza as transferências atuais da fonte.</Notice>
      ) : null}
      {selected && !selected.supportsLatestTransfers && !scoped ? (
        <Notice tone="warn">Esta fonte não tem feed global. Informe teamId ou playerId.</Notice>
      ) : null}
      {providerError || error ? <Notice tone="error">{providerError || error}</Notice> : null}

      {items.length > 0 ? (
        <div className="toolbar" role="group" aria-label="Filtro da revisão">
          <button type="button" className="btn" aria-pressed={!onlyIncomplete} onClick={() => setOnlyIncomplete(false)}>
            Todos ({items.length})
          </button>
          <button type="button" className="btn" aria-pressed={onlyIncomplete} onClick={() => setOnlyIncomplete(true)}>
            Incompletos ({incompleteCount})
          </button>
          <p className="hint">Incompleto ainda não tem o jogador do FM ou os dois clubes da database.</p>
        </div>
      ) : null}

      {busy && items.length === 0 ? (
        <Skeleton variant="slip" count={3} label={syncLabel} />
      ) : items.length === 0 ? (
        <p className="empty">Nenhum movimento para revisar. Sincronize o mercado atual, um clube ou um jogador.</p>
      ) : visible.length === 0 ? (
        <p className="empty">Nenhum incompleto nesta sincronização. Todos os movimentos já têm jogador e os dois clubes.</p>
      ) : (
        <BusyRegion busy={busy} label={syncLabel}>
          <div className="slips">
            {visible.map((item) => (
              <MatchSlip key={item.matchKey} item={item} onDecide={decide} onError={setError} />
            ))}
          </div>
        </BusyRegion>
      )}
    </div>
  );
}

function isIncomplete(item) {
  return !item.fmPlayerId || !item.fromFmId || !item.toFmId;
}

function MatchSlip({ item, onDecide, onError }) {
  const [fmId, setFmId] = useState(item.fmPlayerId ? String(item.fmPlayerId) : "");
  const status = matchStatus(item.matchStatus);
  const open = item.matchStatus !== "Confirmed" && item.matchStatus !== "Rejected";
  const candidates = item.candidates?.length ?? 0;
  const [pending, setPending] = useState("");

  function run(action, path, body) {
    setPending(action);
    return onDecide(path, body)
      .catch((ex) => {
        onError(ex.message);
        throw ex;
      })
      .finally(() => setPending(""));
  }

  function bind() {
    if (!fmId) {
      onError("Informe o Unique ID curto do FM neste movimento.");
      return;
    }
    run("bind", "/matches/bind", { matchKey: item.matchKey, fmPlayerShortId: Number(fmId), displayName: item.player });
  }

  return (
    <article className={`slip slip-${status.tone}${pending ? " is-pending" : ""}`} aria-busy={Boolean(pending)}>
      <section className="slip-side">
        <p className="kicker">{item.source} · {formatBrDate(item.date)}</p>
        <h2 className="slip-player">{item.player}</h2>
        <p className="route">
          <span className="route-from">{item.fromApi ?? "?"}</span>
          <span className="route-arrow" aria-hidden="true">→</span>
          <span className="route-to">{item.toApi ?? "?"}</span>
        </p>
        <p className="meta">{item.type ?? "transfer"} · API <span className="mono">{item.playerApiId}</span></p>
      </section>

      <div className="slip-score">
        <strong aria-label={`Pontuação ${item.matchScore}`}>{item.matchScore}</strong>
        <span>{candidates} {candidates === 1 ? "candidato" : "candidatos"}</span>
        <Chip tone={status.tone}>{status.label}</Chip>
      </div>

      <section className="slip-side slip-fm">
        <p className="kicker">No Football Manager</p>
        <p className="mono">
          UID {item.fmPlayerId ?? "—"}{item.fmPlayerName ? ` · ${item.fmPlayerName}` : ""}
        </p>
        <p className="route">
          <span className="route-from">{item.fromFm ?? "clube a resolver"}</span>
          <span className="route-arrow" aria-hidden="true">→</span>
          <span className="route-to">{item.toFm ?? "clube a resolver"}</span>
        </p>
        <p className="meta mono">{item.fromFmId ?? "?"} → {item.toFmId ?? "?"}</p>
        {open ? (
          <div className="club-fields">
            <ClubField
              label="Origem na database"
              apiName={item.fromApi}
              clubName={item.fromFm}
              missing={!item.fromFmId}
              disabled={Boolean(pending)}
              onError={onError}
              onPick={(club) => run("from", "/matches/clubs", { matchKey: item.matchKey, fromClubId: club.shortId })}
            />
            <ClubField
              label="Destino na database"
              apiName={item.toApi}
              clubName={item.toFm}
              missing={!item.toFmId}
              disabled={Boolean(pending)}
              onError={onError}
              onPick={(club) => run("to", "/matches/clubs", { matchKey: item.matchKey, toClubId: club.shortId })}
            />
          </div>
        ) : null}
        {item.factors?.length ? (
          <ul className="factors">
            {item.factors.map((f) => (
              <li key={`${f.name}-${f.detail}`}><strong>{f.name}</strong> {f.detail}</li>
            ))}
          </ul>
        ) : null}
        {open ? (
          <div className="actions">
            <input
              value={fmId}
              onChange={(e) => setFmId(e.target.value)}
              placeholder="FM Unique ID"
              aria-label="FM Unique ID"
              inputMode="numeric"
            />
            <button type="button" className="btn" disabled={Boolean(pending)} onClick={bind}>
              {pending === "bind" ? "Vinculando…" : "Vincular UID"}
            </button>
            <button
              type="button"
              className="btn btn-confirm"
              disabled={Boolean(pending)}
              onClick={() => run("confirm", "/matches/confirm", { matchKey: item.matchKey })}
            >
              {pending === "confirm" ? "Confirmando…" : "Confirmar"}
            </button>
            <button
              type="button"
              className="btn btn-reject"
              disabled={Boolean(pending)}
              onClick={() => run("reject", "/matches/reject", { matchKey: item.matchKey })}
            >
              {pending === "reject" ? "Rejeitando…" : "Rejeitar"}
            </button>
          </div>
        ) : null}
      </section>
    </article>
  );
}
