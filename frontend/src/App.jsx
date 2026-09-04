import { useEffect, useMemo, useState } from "react";

async function api(path, options) {
  const response = await fetch(path, {
    headers: { "Content-Type": "application/json", ...(options?.headers ?? {}) },
    ...options
  });
  const text = await response.text();
  const data = text ? JSON.parse(text) : null;
  if (!response.ok) throw new Error(data?.error ?? text ?? response.statusText);
  return data;
}

export default function App() {
  const [tab, setTab] = useState("review");
  return (
    <div className="app">
      <header className="masthead">
        <div>
          <p className="eyebrow">Pre-game editor · DB 2620</p>
          <h1>FM26 Market Updater</h1>
        </div>
        <nav className="tabs">
          <button className={tab === "review" ? "active" : ""} onClick={() => setTab("review")}>
            Revisão
          </button>
          <button className={tab === "xml" ? "active" : ""} onClick={() => setTab("xml")}>
            Gerar XML
          </button>
        </nav>
      </header>
      {tab === "review" ? <ReviewPage /> : <XmlPage />}
    </div>
  );
}

function useProviders() {
  const [providers, setProviders] = useState([]);
  const [source, setSource] = useState("");
  const [error, setError] = useState("");

  useEffect(() => {
    api("/providers")
      .then((data) => {
        const list = data.providers ?? [];
        setProviders(list);
        const firstConfigured = list.find((p) => p.configured)?.source ?? data.defaultSource ?? "";
        setSource(firstConfigured);
      })
      .catch((ex) => setError(ex.message));
  }, []);

  const selected = providers.find((p) => p.source === source);
  return { providers, source, setSource, selected, error };
}

function SourcePicker({ providers, source, setSource, selected }) {
  return (
    <>
      <select value={source} onChange={(e) => setSource(e.target.value)}>
        {providers.length === 0 ? <option value="">Nenhuma fonte</option> : null}
        {providers.map((p) => (
          <option key={p.source} value={p.source} disabled={!p.configured}>
            {p.displayName}{p.configured ? "" : " (sem chave)"}
          </option>
        ))}
      </select>
      {selected ? <p className="note warn">{selected.freeTierNote}</p> : null}
    </>
  );
}

function stampClass(status) {
  const key = (status ?? "").toLowerCase();
  if (key === "confirmed") return "confirmed";
  if (key === "rejected") return "rejected";
  if (key === "nomatch") return "nomatch";
  return "review";
}

function stampLabel(status) {
  if (status === "Confirmed") return "Confirmado";
  if (status === "Rejected") return "Rejeitado";
  if (status === "NoMatch") return "Sem match";
  return "Revisão";
}

function ReviewPage() {
  const { providers, source, setSource, selected, error: providerError } = useProviders();
  const [teamId, setTeamId] = useState("50");
  const [playerApiId, setPlayerApiId] = useState("");
  const [force, setForce] = useState(false);
  const [items, setItems] = useState([]);
  const [error, setError] = useState("");
  const [busy, setBusy] = useState(false);

  async function load() {
    setError("");
    setBusy(true);
    try {
      const body = playerApiId
        ? { source, playerId: playerApiId, force }
        : { source, teamId, force };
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
    <section>
      <p className="lede">
        Sincroniza transferências, pontua candidatos FM e deixa cada movimento em revisão.
        Nada entra no XML sem o carimbo de confirmar.
      </p>
      <div className="toolbar">
        <SourcePicker providers={providers} source={source} setSource={setSource} selected={selected} />
      </div>
      <div className="row">
        <input value={teamId} onChange={(e) => setTeamId(e.target.value)} placeholder="teamId da fonte" />
        <input value={playerApiId} onChange={(e) => setPlayerApiId(e.target.value)} placeholder="playerId (opcional)" />
        <label className="note">
          <input type="checkbox" checked={force} onChange={(e) => setForce(e.target.checked)} />
          {" "}Forçar pedido HTTP
        </label>
        <button onClick={load} disabled={busy}>{busy ? "A sincronizar…" : "Sincronizar"}</button>
      </div>
      {providerError || error ? <p className="err">{providerError || error}</p> : null}
      {items.length === 0 ? (
        <p className="empty">Ainda não há talões. Sincroniza um clube ou um jogador.</p>
      ) : (
        <div className="slips">
          {items.map((item) => (
            <MatchSlip key={item.matchKey} item={item} onDecide={decide} onError={setError} />
          ))}
        </div>
      )}
    </section>
  );
}

function MatchSlip({ item, onDecide, onError }) {
  const [fmId, setFmId] = useState(item.fmPlayerId ? String(item.fmPlayerId) : "");

  async function bind() {
    if (!fmId) {
      onError("Informa o Unique ID curto do FM neste talão.");
      return;
    }
    try {
      await onDecide("/matches/bind", {
        matchKey: item.matchKey,
        fmPlayerShortId: Number(fmId),
        displayName: item.player
      });
    } catch (ex) {
      onError(ex.message);
    }
  }

  return (
    <article className="slip">
      <div className="pane">
        <p className="kicker">{item.source} · {item.date ?? "sem data"}</p>
        <h2 className="player-name">{item.player}</h2>
        <p className="move">{item.fromApi ?? "?"} → {item.toApi ?? "?"}</p>
        <p className="meta">{item.type ?? "transfer"} · API {item.playerApiId}</p>
      </div>
      <div className="score">
        <strong>{item.matchScore}</strong>
        <span>{item.candidates?.length ?? 0} cand.</span>
        <span className={`stamp ${stampClass(item.matchStatus)}`}>{stampLabel(item.matchStatus)}</span>
      </div>
      <div className="pane fm">
        <p className="kicker">Lado FM</p>
        <p className="uid">UID {item.fmPlayerId ?? "—"} {item.fmPlayerName ? `· ${item.fmPlayerName}` : ""}</p>
        <p className="move">
          {item.fromFmId ?? "?"} → {item.toFmId ?? "?"}
          <br />
          {item.fromFm ?? "clube por resolver"} → {item.toFm ?? "clube por resolver"}
        </p>
        <ul className="factors">
          {(item.factors ?? []).map((f) => (
            <li key={`${f.name}-${f.detail}`}>{f.name}: {f.detail}</li>
          ))}
        </ul>
        {item.matchStatus !== "Confirmed" && item.matchStatus !== "Rejected" ? (
          <div className="actions">
            <input
              value={fmId}
              onChange={(e) => setFmId(e.target.value)}
              placeholder="FM Unique ID"
            />
            <button onClick={bind}>Vincular UID</button>
            <button className="confirm" onClick={() => onDecide("/matches/confirm", { matchKey: item.matchKey }).catch((ex) => onError(ex.message))}>
              Confirmar
            </button>
            <button className="reject" onClick={() => onDecide("/matches/reject", { matchKey: item.matchKey }).catch((ex) => onError(ex.message))}>
              Rejeitar
            </button>
          </div>
        ) : null}
      </div>
    </article>
  );
}

function XmlPage() {
  const { providers, source, setSource, selected, error: providerError } = useProviders();
  const [result, setResult] = useState(null);
  const [pathInfo, setPathInfo] = useState(null);
  const [error, setError] = useState("");
  const xmlCount = useMemo(
    () => result?.xml?.match(/<record>/g)?.length ?? 0,
    [result]
  );

  useEffect(() => {
    api("/paths").then(setPathInfo).catch(() => {});
  }, []);

  async function generate() {
    setError("");
    try {
      const data = await api("/export/confirmed", {
        method: "POST",
        body: JSON.stringify({ source })
      });
      setResult(data);
    } catch (ex) {
      setError(ex.message);
    }
  }

  function download() {
    if (!result?.xml) return;
    const blob = new Blob([result.xml], { type: "application/xml" });
    const url = URL.createObjectURL(blob);
    const a = document.createElement("a");
    a.href = url;
    a.download = "fm26-transfers.xml";
    a.click();
    URL.revokeObjectURL(url);
  }

  return (
    <section>
      <p className="lede">
        Só movimentos confirmados entram no changeset. Importa o XML no Pre-Game Editor, grava FMF e abre um save novo.
      </p>
      <div className="toolbar">
        <SourcePicker providers={providers} source={source} setSource={setSource} selected={selected} />
      </div>
      <div className="row">
        <button onClick={generate}>Gerar XML confirmado</button>
        <button onClick={download} disabled={!result?.xml}>Descarregar XML</button>
      </div>
      {pathInfo?.suggested ? (
        <p className="note">
          Pasta de editor data {pathInfo.suggestedExists ? "encontrada" : "sugerida"}:{" "}
          <span className="uid">{pathInfo.suggested}</span>
        </p>
      ) : null}
      {providerError || error ? <p className="err">{providerError || error}</p> : null}
      {result ? (
        <p className="note">
          Exportáveis: <span className="ok">{result.exported}</span> ·
          Fora do XML: <span className="warn">{result.skipped}</span> ·
          Tags record: {xmlCount}
        </p>
      ) : null}
      {result?.items?.length ? (
        <table className="changeset">
          <thead>
            <tr>
              <th>Jogador</th>
              <th>FM</th>
              <th>Clubes</th>
              <th>Estado</th>
            </tr>
          </thead>
          <tbody>
            {result.items.map((item) => (
              <tr key={item.matchKey ?? `${item.playerApiId}-${item.date}`}>
                <td>{item.player}</td>
                <td className="uid">{item.fmPlayerId ?? "—"}</td>
                <td>{item.fromFm ?? "?"} → {item.toFm ?? "?"}</td>
                <td>{item.willExport ? "no XML" : item.matchStatus}</td>
              </tr>
            ))}
          </tbody>
        </table>
      ) : null}
      {result?.xml ? <pre className="xml">{result.xml}</pre> : <p className="empty">Nada confirmado para exportar. Confirma talões no outro ecrã.</p>}
    </section>
  );
}
