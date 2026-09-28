import { useState } from "react";
import { formatBrDate } from "../lib/dates.js";
import { scopeLabel } from "../lib/reviews.js";

const COUNT = new Intl.NumberFormat("pt-BR");
const WHEN = new Intl.DateTimeFormat("pt-BR", { dateStyle: "short", timeStyle: "short" });

export function SetupStep({ number, title, aside, children }) {
  return (
    <section className="setup-step" aria-label={title}>
      <header className="setup-head">
        <span className="setup-num" aria-hidden="true">{number}</span>
        <h2>{title}</h2>
        {aside ? <div className="setup-aside">{aside}</div> : null}
      </header>
      {children}
    </section>
  );
}

export function DatabaseChoice({ databases, value, onChange, live = false, disabled = false, onDelete, deleting = 0 }) {
  const [asking, setAsking] = useState(0);
  if (!live && databases.length === 0) {
    return (
      <p className="choice-empty">
        Nenhuma database salva. Extraia uma com o jogo aberto em <a href="#database">Mapear database</a>.
      </p>
    );
  }
  return (
    <ul className="choices" aria-label="Databases">
      {live ? (
        <li className="choice">
          <button type="button" className="choice-pick" aria-pressed={value === "live"} disabled={disabled} onClick={() => onChange("live")}>
            <span className="choice-title">Jogo aberto</span>
            <span className="choice-meta">Lê o fm.exe agora · cerca de um minuto</span>
            <span className="choice-counts">{databases.length ? "Precisa do jogo aberto" : "Grava uma database para as próximas"}</span>
          </button>
        </li>
      ) : null}
      {databases.map((item) => {
        const id = String(item.id);
        return (
          <li key={item.id} className="choice">
            <button type="button" className="choice-pick" aria-pressed={value === id} disabled={disabled} onClick={() => onChange(id)}>
              <span className="choice-title mono">{item.fileVersion || item.productVersion || "fm.exe"}</span>
              <span className="choice-meta">Salva em {WHEN.format(new Date(item.createdAt))}</span>
              <span className="choice-counts">
                <span>{COUNT.format(item.playerCount)} jogadores</span>
                <span>{COUNT.format(item.clubCount)} clubes</span>
              </span>
            </button>
            {onDelete ? (
              asking === item.id ? (
                <div className="choice-confirm">
                  <button type="button" className="btn btn-reject" disabled={deleting === item.id} onClick={() => onDelete(item.id)}>
                    {deleting === item.id ? "Apagando…" : "Apagar mesmo"}
                  </button>
                  <button type="button" className="btn btn-ghost" onClick={() => setAsking(0)}>Manter</button>
                </div>
              ) : (
                <button type="button" className="btn btn-ghost choice-delete" disabled={disabled} onClick={() => setAsking(item.id)}>
                  Apagar
                </button>
              )
            ) : null}
          </li>
        );
      })}
    </ul>
  );
}

export function ReviewChoice({ reviews, value, onChange, disabled = false }) {
  if (reviews.length === 0) {
    return (
      <p className="choice-empty">
        Nenhuma revisão salva. Salve uma lista em <a href="#review">Revisão</a>.
      </p>
    );
  }
  return (
    <ul className="choices" aria-label="Revisões salvas">
      {reviews.map((item) => {
        const id = String(item.id);
        return (
          <li key={item.id} className="choice">
            <button type="button" className="choice-pick" aria-pressed={value === id} disabled={disabled} onClick={() => onChange(id)}>
              <span className="choice-title">{scopeLabel(item)}</span>
              <span className="choice-meta mono">{formatBrDate(item.dateFrom)} – {formatBrDate(item.dateTo)}</span>
              <span className="choice-counts">
                <span className="is-in">{COUNT.format(item.xmlCount)} no XML</span>
                <span className="is-out">{COUNT.format(item.incompleteCount)} de fora</span>
              </span>
            </button>
          </li>
        );
      })}
    </ul>
  );
}
