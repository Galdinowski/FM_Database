export default function Stats({ items }) {
  return (
    <dl className="stats">
      {items.map(({ label, value, tone }) => (
        <div key={label} className={tone ? `stat stat-${tone}` : "stat"}>
          <dt>{label}</dt>
          <dd>{value ?? "—"}</dd>
        </div>
      ))}
    </dl>
  );
}
