import { useEffect, useMemo, useState } from "react";
import ChangeTable from "../components/ChangeTable.jsx";
import { BusyRegion, Skeleton } from "../components/Loading.jsx";
import Notice from "../components/Notice.jsx";
import SourcePicker from "../components/SourcePicker.jsx";
import Stats from "../components/Stats.jsx";
import { useProviders } from "../hooks/useProviders.js";
import { api } from "../lib/api.js";
import { downloadXml } from "../lib/download.js";

export default function XmlPage() {
  const { providers, source, setSource, selected, error: providerError } = useProviders();
  const [result, setResult] = useState(null);
  const [pathInfo, setPathInfo] = useState(null);
  const [error, setError] = useState("");
  const [busy, setBusy] = useState(false);
  const xmlCount = useMemo(() => result?.xml?.match(/<record>/g)?.length ?? 0, [result]);
  const rows = useMemo(
    () =>
      (result?.items ?? []).map((item) => ({
        key: item.matchKey ?? `${item.playerApiId}-${item.date}`,
        player: item.player,
        uid: item.fmPlayerId,
        from: item.fromFm,
        to: item.toFm,
        state: item.willExport ? "No XML" : item.matchStatus
      })),
    [result]
  );

  useEffect(() => {
    api("/paths").then(setPathInfo).catch(() => {});
  }, []);

  async function generate() {
    setError("");
    setBusy(true);
    try {
      const data = await api("/export/confirmed", {
        method: "POST",
        body: JSON.stringify({ source })
      });
      setResult(data);
    } catch (ex) {
      setError(ex.message);
    } finally {
      setBusy(false);
    }
  }

  return (
    <div className="stack">
      <section className="panel filters" aria-label="Exportação">
        <SourcePicker providers={providers} source={source} setSource={setSource} selected={selected} />
        <div className="filters-actions">
          <button type="button" className="btn btn-primary" onClick={generate} disabled={busy}>
            {busy ? "Gerando…" : "Gerar XML dos confirmados"}
          </button>
          <button type="button" className="btn" onClick={() => downloadXml(result?.xml, "fm26-transfers.xml")} disabled={!result?.xml}>
            Baixar XML
          </button>
        </div>
      </section>

      {pathInfo?.suggested ? (
        <Notice>
          Pasta de editor data {pathInfo.suggestedExists ? "encontrada" : "sugerida"}:{" "}
          <span className="mono">{pathInfo.suggested}</span>
        </Notice>
      ) : null}
      {providerError || error ? <Notice tone="error">{providerError || error}</Notice> : null}

      {busy && !result ? (
        <Skeleton variant="table" count={5} label="Gerando o XML dos movimentos confirmados" />
      ) : result ? (
        <BusyRegion busy={busy} label="Gerando o XML dos movimentos confirmados">
          <Stats
            items={[
              { label: "Exportáveis", value: result.exported, tone: "ok" },
              { label: "Fora do XML", value: result.skipped, tone: "warn" },
              { label: "Registros no XML", value: xmlCount }
            ]}
          />
          {rows.length ? <ChangeTable uidLabel="UID FM" rows={rows} /> : null}
          {result.xml ? (
            <pre className="xml">{result.xml}</pre>
          ) : (
            <p className="empty">Nada confirmado para exportar. Confirme movimentos na Revisão e gere de novo.</p>
          )}
        </BusyRegion>
      ) : (
        <p className="empty">Gere o XML para ver o que entra no changeset. Só entram movimentos confirmados na Revisão.</p>
      )}
    </div>
  );
}
