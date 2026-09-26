import { useEffect, useRef } from "react";
import { formatBrDate } from "../lib/dates.js";
import { clubName, feeLabel } from "../lib/labels.js";

export default function MovementDialog({ movement, onClose }) {
  const ref = useRef(null);

  useEffect(() => {
    const dialog = ref.current;
    if (movement && !dialog.open) dialog.showModal();
    if (!movement && dialog.open) dialog.close();
  }, [movement]);

  return (
    <dialog
      ref={ref}
      className="sheet"
      aria-labelledby="movement-title"
      onClose={onClose}
      onClick={(event) => {
        if (event.target === ref.current) onClose();
      }}
    >
      {movement ? (
        <div className="sheet-body">
          <header className="sheet-head">
            <div>
              <p className="kicker">{movement.type || "Movimento"} · {formatBrDate(movement.date)}</p>
              <h2 id="movement-title">{movement.player}</h2>
            </div>
            <button type="button" className="btn btn-ghost" onClick={onClose}>Fechar</button>
          </header>
          <p className="route">
            <span className="route-from">{clubName(movement.from)}</span>
            <span className="route-arrow" aria-hidden="true">→</span>
            <span className="route-to">{clubName(movement.to)}</span>
          </p>
          <dl className="facts">
            <div><dt>Tipo</dt><dd>{movement.type || "Não classificado"}</dd></div>
            <div><dt>Valor</dt><dd>{feeLabel(movement)}</dd></div>
            <div><dt>Prazo do contrato</dt><dd>{movement.contract || "Não informado neste feed."}</dd></div>
            <div><dt>Competição</dt><dd>{movement.league || "Não indicada neste feed."}</dd></div>
          </dl>
        </div>
      ) : null}
    </dialog>
  );
}
