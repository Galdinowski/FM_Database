export default function ChangeTable({ uidLabel, rows, showDate = false, showLeague = false }) {
  return (
    <div className="table-wrap">
      <table className="table">
        <thead>
          <tr>
            {showDate ? <th scope="col">Data</th> : null}
            <th scope="col">Jogador</th>
            <th scope="col">{uidLabel}</th>
            <th scope="col">Clubes</th>
            {showLeague ? <th scope="col">Liga</th> : null}
            <th scope="col">Estado</th>
          </tr>
        </thead>
        <tbody>
          {rows.map((row) => (
            <tr key={row.key}>
              {showDate ? <td className="mono">{row.dateLabel ?? "—"}</td> : null}
              <td className="table-strong">{row.player}</td>
              <td className="mono">{row.uid ?? "—"}</td>
              <td>{row.from ?? "?"} <span className="route-arrow" aria-hidden="true">→</span> {row.to ?? "?"}</td>
              {showLeague ? <td>{row.league ?? "—"}</td> : null}
              <td>{row.state}</td>
            </tr>
          ))}
        </tbody>
      </table>
    </div>
  );
}
