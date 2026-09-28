const COUNT = new Intl.NumberFormat("pt-BR");

export default function Pager({ page, pageCount, pageSize, shown, total, onPage }) {
  if (!shown) return null;
  const first = (page - 1) * pageSize + 1;
  const last = first + shown - 1;
  return (
    <nav className="pager" aria-label="Páginas">
      <p className="mono">{COUNT.format(first)}–{COUNT.format(last)} de {COUNT.format(total)}</p>
      {pageCount > 1 ? (
        <div className="pager-buttons">
          <button type="button" className="btn" disabled={page <= 1} onClick={() => onPage(1)} aria-label="Primeira página">«</button>
          <button type="button" className="btn" disabled={page <= 1} onClick={() => onPage(page - 1)}>← Anterior</button>
          <span className="hint">Página <strong>{page}</strong> de {COUNT.format(pageCount)}</span>
          <button type="button" className="btn" disabled={page >= pageCount} onClick={() => onPage(page + 1)}>Próxima →</button>
          <button type="button" className="btn" disabled={page >= pageCount} onClick={() => onPage(pageCount)} aria-label="Última página">»</button>
        </div>
      ) : null}
    </nav>
  );
}
