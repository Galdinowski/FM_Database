import { useEffect, useState } from "react";
import { BusyRegion, Skeleton } from "../components/Loading.jsx";
import Notice from "../components/Notice.jsx";
import { DatabaseChoice, ReviewChoice, SetupStep } from "../components/Setup.jsx";
import Stats from "../components/Stats.jsx";
import XmlViewer from "../components/XmlViewer.jsx";
import { api } from "../lib/api.js";
import { scopeLabel } from "../lib/reviews.js";

const COUNT = new Intl.NumberFormat("pt-BR");
const LIVE_LABEL = "Lendo o fm.exe e gerando o XML (cerca de um minuto)";
const SAVED_LABEL = "Gerando o XML com a database salva";

export default function XmlPage() {
  const [reviews, setReviews] = useState(null);
  const [databases, setDatabases] = useState(null);
  const [reviewId, setReviewId] = useState("");
  const [source, setSource] = useState("live");
  const [result, setResult] = useState(null);
  const [pathInfo, setPathInfo] = useState(null);
  const [error, setError] = useState("");
  const [busy, setBusy] = useState(false);
  const fromGame = source === "live";
  const busyLabel = fromGame ? LIVE_LABEL : SAVED_LABEL;

  useEffect(() => {
    Promise.all([api("/reviews"), api("/databases")])
      .then(([savedReviews, copies]) => {
        setReviews(savedReviews);
        if (savedReviews[0]) setReviewId(String(savedReviews[0].id));
        setDatabases(copies);
        if (copies[0]) setSource(String(copies[0].id));
      })
      .catch((ex) => setError(ex.message));
    api("/paths").then(setPathInfo).catch(() => {});
  }, []);

  async function generate() {
    setError("");
    setBusy(true);
    try {
      const data = await api(`/reviews/${reviewId}/xml`, {
        method: "POST",
        body: JSON.stringify(fromGame ? {} : { databaseId: Number(source) })
      });
      if (data.savedDatabaseId) {
        setDatabases(await api("/databases"));
        setSource(String(data.savedDatabaseId));
      }
      setResult(data);
    } catch (ex) {
      setError(ex.message);
    } finally {
      setBusy(false);
    }
  }

  if (reviews === null || databases === null) {
    return error ? <Notice tone="error">{error}</Notice> : <Skeleton variant="card" count={2} label="Lendo revisões e databases salvas" />;
  }

  const review = reviews.find((item) => String(item.id) === reviewId);
  const database = databases.find((item) => String(item.id) === source);
  const missed = result ? Math.max(0, result.xmlLane - result.exported) : 0;

  return (
    <div className="stack">
      <div className="setup">
        <SetupStep number={1} title="Revisão">
          <ReviewChoice reviews={reviews} value={reviewId} onChange={(id) => { setReviewId(id); setResult(null); }} disabled={busy} />
        </SetupStep>
        <SetupStep number={2} title="Origem dos UIDs">
          <DatabaseChoice live databases={databases} value={source} onChange={(id) => { setSource(id); setResult(null); }} disabled={busy} />
        </SetupStep>
      </div>

      <div className="run-bar">
        <p className="run-note">
          {review ? (
            <>
              Gera <strong>{COUNT.format(review.xmlCount)}</strong> {review.xmlCount === 1 ? "movimento" : "movimentos"} de <strong>{scopeLabel(review)}</strong> com os UIDs{" "}
              {database ? <>da database <strong className="mono">{database.fileVersion || "salva"}</strong>.</> : <>do <strong>jogo aberto</strong>. Deixe o fm.exe rodando.</>}
              {review.incompleteCount
                ? ` ${COUNT.format(review.incompleteCount)} ${review.incompleteCount === 1 ? "incompleto fica" : "incompletos ficam"} de fora.`
                : ""}
            </>
          ) : "Escolha uma revisão salva para gerar o XML."}
        </p>
        <button type="button" className="btn btn-primary" onClick={generate} disabled={busy || !reviewId}>
          {busy ? "Gerando…" : result ? "Gerar de novo" : "Gerar XML"}
        </button>
      </div>

      {error ? <Notice tone="error">{error}</Notice> : null}
      {result?.error ? <Notice tone="warn">{result.error}</Notice> : null}

      {busy && !result ? (
        <Skeleton variant="table" count={5} label={busyLabel} />
      ) : result ? (
        <BusyRegion busy={busy} label={busyLabel}>
          <Stats
            items={[
              { label: "Na revisão para o XML", value: COUNT.format(result.xmlLane) },
              { label: "Exportados", value: COUNT.format(result.exported), tone: "ok" },
              { label: "Não entraram", value: COUNT.format(missed), tone: missed ? "warn" : undefined },
              { label: "Incompletos fora", value: COUNT.format(result.incomplete) }
            ]}
          />
          {missed ? (
            <p className="hint">
              {COUNT.format(missed)} {missed === 1 ? "movimento da revisão não entrou" : "movimentos da revisão não entraram"} no XML:
              nome ambíguo, jogador ou clube sem par na database, ou coberto por uma transferência mais recente.
              Veja o motivo de cada um em <a href="#database">Mapear database</a>.
            </p>
          ) : null}
          {result.savedDatabaseLabel ? <p className="meta">Database gravada nesta leitura: {result.savedDatabaseLabel}</p> : null}
          <XmlViewer
            xml={result.xml}
            fileName="fm26-transfers.xml"
            folder={pathInfo?.suggested}
            emptyText="Nenhum movimento desta revisão entrou no XML."
          />
        </BusyRegion>
      ) : (
        <p className="empty">Escolha a revisão e a origem dos UIDs e clique em Gerar XML.</p>
      )}
    </div>
  );
}
