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
    <main>
      <h1>FM26 Market Updater</h1>
      <nav>
        <button className={tab === "review" ? "active" : ""} onClick={() => setTab("review")}>
          Revisão de matches
        </button>
        <button className={tab === "xml" ? "active" : ""} onClick={() => setTab("xml")}>
          Gerar XML
        </button>
      </nav>
      {tab === "review" ? <ReviewPage /> : <XmlPage />}
    </main>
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
      {selected ? <p className="warn">{selected.freeTierNote}</p> : null}
    </>
  );
}

function ReviewPage() {
  const { providers, source, setSource, selected, error: providerError } = useProviders();
  const [teamId, setTeamId] = useState("50");
  const [playerApiId, setPlayerApiId] = useState("");
  const [fmId, setFmId] = useState("");
  const [items, setItems] = useState([]);
  const [error, setError] = useState("");

  async function load() {
    setError("");
    try {
      const body = playerApiId
        ? { source, playerId: playerApiId }
        : { source, teamId };
      const data = await api("/export/from-transfers", {
        method: "POST",
        body: JSON.stringify(body)
      });
      setItems(data.items ?? []);
    } catch (ex) {
      setError(ex.message);
    }
  }

  async function linkIdentity(apiId, name) {
    if (!fmId) {
      setError("Informa o Unique ID do FM (número curto, ex. 48043873).");
      return;
    }
    await api("/identities", {
      method: "POST",
      body: JSON.stringify({
        source,
        externalPlayerId: String(apiId),
        fmPlayerShortId: Number(fmId),
        displayName: name
      })
    });
    await load();
  }

  return (
    <section>
      <p>Busca transferências na fonte escolhida (só planos gratuitos / trial), mapeia clubes com o JSON do FMME e só exporta quem tiver UID do FM gravado.</p>
      <SourcePicker providers={providers} source={source} setSource={setSource} selected={selected} />
      <div className="row">
        <input value={teamId} onChange={(e) => setTeamId(e.target.value)} placeholder="teamId da fonte" />
        <input value={playerApiId} onChange={(e) => setPlayerApiId(e.target.value)} placeholder="playerId (opcional)" />
        <input value={fmId} onChange={(e) => setFmId(e.target.value)} placeholder="FM Unique ID para vincular" />
        <button onClick={load}>Carregar</button>
      </div>
      {providerError || error ? <p className="err">{providerError || error}</p> : null}
      <table>
        <thead>
          <tr>
            <th>Fonte</th>
            <th>Jogador</th>
            <th>De → Para (API)</th>
            <th>Clubes FM</th>
            <th>Match</th>
            <th></th>
          </tr>
        </thead>
        <tbody>
          {items.map((item) => (
            <tr key={`${item.source}-${item.playerApiId}-${item.date}-${item.toApi}`}>
              <td>{item.source}</td>
              <td>{item.player} ({item.playerApiId})</td>
              <td>{item.fromApi} → {item.toApi}</td>
              <td>
                {item.fromFmId ?? "?"} → {item.toFmId ?? "?"}
                <div>{item.fromFm} → {item.toFm}</div>
              </td>
              <td className={item.willExport ? "ok" : "warn"}>
                {item.matchStatus} ({item.matchScore})
                {item.factors?.map((f) => (
                  <div key={f.name}>{f.name}: {f.detail}</div>
                ))}
              </td>
              <td>
                <button onClick={() => linkIdentity(item.playerApiId, item.player)}>Vincular FM UID</button>
              </td>
            </tr>
          ))}
        </tbody>
      </table>
    </section>
  );
}

function XmlPage() {
  const { providers, source, setSource, selected, error: providerError } = useProviders();
  const [teamId, setTeamId] = useState("50");
  const [result, setResult] = useState(null);
  const [error, setError] = useState("");
  const xmlCount = useMemo(
    () => result?.xml?.match(/<record>/g)?.length ?? 0,
    [result]
  );

  async function generate() {
    setError("");
    try {
      const data = await api("/export/from-transfers", {
        method: "POST",
        body: JSON.stringify({ source, teamId })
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
      <p>Gera o XML só com jogadores já vinculados (identities) e clubes resolvidos no mapping FMME.</p>
      <SourcePicker providers={providers} source={source} setSource={setSource} selected={selected} />
      <div className="row">
        <input value={teamId} onChange={(e) => setTeamId(e.target.value)} placeholder="teamId da fonte" />
        <button onClick={generate}>Gerar</button>
        <button onClick={download} disabled={!result?.xml}>Descarregar XML</button>
      </div>
      {providerError || error ? <p className="err">{providerError || error}</p> : null}
      {result ? (
        <p>
          Exportáveis: <span className="ok">{result.exported}</span> ·
          Revisão/sem UID: <span className="warn">{result.skipped}</span> ·
          Tags record: {xmlCount}
        </p>
      ) : null}
      {result?.xml ? <pre>{result.xml}</pre> : <p className="warn">Nada para exportar. Vincula UIDs no outro ecrã.</p>}
    </section>
  );
}
