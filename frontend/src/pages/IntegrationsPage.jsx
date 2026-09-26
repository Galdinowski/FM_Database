import { useEffect, useState } from "react";
import Chip from "../components/Chip.jsx";
import { BusyRegion, Skeleton } from "../components/Loading.jsx";
import Notice from "../components/Notice.jsx";
import { api } from "../lib/api.js";
import { integrationStatus } from "../lib/labels.js";

const SETUP_KEYS = {
  "api-football": "ApiFootball__ApiKey",
  bzzoiro: "Bzzoiro__ApiToken",
  transfermarkt: "Transfermarkt__Enabled=true"
};

export default function IntegrationsPage() {
  const [providers, setProviders] = useState([]);
  const [error, setError] = useState("");
  const [busy, setBusy] = useState(true);

  function load() {
    setBusy(true);
    setError("");
    api("/integrations")
      .then((data) => setProviders(data.providers ?? []))
      .catch((ex) => setError(ex.message))
      .finally(() => setBusy(false));
  }

  useEffect(() => {
    load();
  }, []);

  return (
    <div className="stack">
      <div className="toolbar">
        <button type="button" className="btn btn-primary" onClick={load} disabled={busy}>
          {busy ? "Verificando…" : "Verificar de novo"}
        </button>
      </div>
      {error ? <Notice tone="error">{error}</Notice> : null}
      {busy && providers.length === 0 ? (
        <Skeleton variant="card" count={3} label="Testando cada integração" />
      ) : (
        <BusyRegion busy={busy} label="Testando cada integração">
          <div className="cards">
            {providers.map((provider) => {
              const status = integrationStatus(provider.status);
              return (
                <article key={provider.source} className={`card card-${status.tone}`}>
                  <header className="card-head">
                    <div>
                      <p className="kicker">{provider.officialApi ? "API oficial" : "Wrapper gratuito"}</p>
                      <h2>{provider.displayName}</h2>
                    </div>
                    <Chip tone={status.tone}>{status.label}</Chip>
                  </header>
                  <p className="card-limit mono">{provider.freeTierNote}</p>
                  <p className="card-detail">{provider.detail}</p>
                  <p className="card-setup">
                    Configuração <span className="mono">{SETUP_KEYS[provider.source] ?? provider.source}</span>
                  </p>
                </article>
              );
            })}
          </div>
        </BusyRegion>
      )}
    </div>
  );
}
