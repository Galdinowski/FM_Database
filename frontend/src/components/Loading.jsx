import { useConnection } from "../hooks/useBackend.js";
import { formatElapsed, useElapsed } from "../hooks/useElapsed.js";

export function BusyLabel({ label, startedAt }) {
  const online = useConnection() === "online";
  return (
    <span className="busy-label" role="status">
      <span className="spinner" aria-hidden="true" />
      <span>{label}</span>
      {online ? <ElapsedTime startedAt={startedAt} /> : null}
    </span>
  );
}

function ElapsedTime({ startedAt }) {
  const seconds = useElapsed(startedAt);
  return seconds >= 2 ? <span className="busy-time">{formatElapsed(seconds)}</span> : null;
}

export function BusyRegion({ busy, label = "Atualizando…", children }) {
  return (
    <div className={busy ? "busy-region is-busy" : "busy-region"} aria-busy={busy}>
      {busy ? (
        <div className="busy-flag">
          <BusyLabel label={label} />
        </div>
      ) : null}
      <div className="busy-content stack">{children}</div>
    </div>
  );
}

export function Skeleton({ variant = "ledger", count = 6, label }) {
  return (
    <div className={`skeleton skeleton-${variant}`} aria-busy="true">
      {label ? <BusyLabel label={label} /> : null}
      <div className="skeleton-items" aria-hidden="true">
        {Array.from({ length: count }, (_, index) => (
          <div key={index} className="skeleton-item">
            <span className="bone bone-short" />
            <span className="bone bone-long" />
            <span className="bone" />
            <span className="bone" />
          </div>
        ))}
      </div>
    </div>
  );
}
