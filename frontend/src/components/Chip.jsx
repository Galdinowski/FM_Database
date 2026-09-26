export default function Chip({ tone = "muted", children }) {
  return <span className={`chip chip-${tone}`}>{children}</span>;
}
