export const EMPTY_FILTER = { team: "", league: "", player: "" };

export const FILTER_FIELDS = [
  { key: "team", label: "Time", placeholder: "São Paulo" },
  { key: "league", label: "Liga", placeholder: "Brasileirão" },
  { key: "player", label: "Jogador", placeholder: "Pedro Lima" }
];

export function trimmed(filter) {
  return { team: filter.team.trim(), league: filter.league.trim(), player: filter.player.trim() };
}

export function sameFilter(left, right) {
  return left.team === right.team && left.league === right.league && left.player === right.player;
}

export default function FilterBar({ filter, applied, typing, idleNote, onChange, onApply }) {
  const active = FILTER_FIELDS.filter((field) => applied[field.key]);
  return (
    <form
      className="review-filter"
      role="search"
      onSubmit={(event) => {
        event.preventDefault();
        onApply(filter);
      }}
    >
      {FILTER_FIELDS.map((field) => (
        <label key={field.key} className={filter[field.key] ? "review-input has-value" : "review-input"}>
          <span>{field.label}</span>
          <input
            type="search"
            value={filter[field.key]}
            placeholder={field.placeholder}
            onChange={(event) => onChange(field.key, event.target.value)}
            onKeyDown={(event) => {
              if (event.key === "Escape" && filter[field.key]) {
                event.preventDefault();
                onApply({ ...filter, [field.key]: "" });
              }
            }}
          />
        </label>
      ))}
      <p className="review-filter-note hint" aria-live="polite">
        {typing ? "Filtrando…" : active.length
          ? <>Filtrado por {active.map((field, index) => (
              <span key={field.key}>
                {index ? ", " : ""}
                <button type="button" className="filter-pill" onClick={() => onApply({ ...filter, [field.key]: "" })} title={`Tirar o filtro de ${field.label.toLowerCase()}`}>
                  {field.label.toLowerCase()}: {applied[field.key]} <span aria-hidden="true">×</span>
                </button>
              </span>
            ))}</>
          : idleNote}
      </p>
    </form>
  );
}
