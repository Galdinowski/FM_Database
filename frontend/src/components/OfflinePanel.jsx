const START_COMMAND = "dotnet run --project src/FmMarketUpdater.Api --launch-profile http";

export default function OfflinePanel({ checking, onRetry }) {
  return (
    <section className="offline" role="alert" aria-live="assertive">
      <p className="kicker">Sem conexão</p>
      <h2>O backend não está respondendo</h2>
      <p>
        A interface não conseguiu falar com a API em <span className="mono">localhost:5107</span>. Nenhuma consulta foi
        enviada. Inicie a API na raiz do projeto:
      </p>
      <pre className="offline-command">{START_COMMAND}</pre>
      <div className="offline-actions">
        <button type="button" className="btn btn-primary" onClick={onRetry} disabled={checking}>
          {checking ? "Verificando…" : "Tentar de novo"}
        </button>
        <p className="hint">A página volta sozinha assim que a API responder.</p>
      </div>
    </section>
  );
}
