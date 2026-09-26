export default function SourcePicker({ providers, source, setSource, selected }) {
  return (
    <div className="source-picker">
      <label className="field">
        <span>Fonte de dados</span>
        <select value={source} onChange={(e) => setSource(e.target.value)}>
          {providers.length === 0 ? <option value="">Nenhuma fonte</option> : null}
          {providers.map((p) => (
            <option key={p.source} value={p.source} disabled={!p.configured}>
              {p.displayName}{p.configured ? "" : " (sem chave)"}
            </option>
          ))}
        </select>
      </label>
      {selected?.freeTierNote ? <p className="hint">{selected.freeTierNote}</p> : null}
    </div>
  );
}
