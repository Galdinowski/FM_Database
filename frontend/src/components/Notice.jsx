export default function Notice({ tone = "info", children }) {
  return (
    <p className={`notice notice-${tone}`} role={tone === "error" || tone === "warn" ? "alert" : undefined}>
      {children}
    </p>
  );
}
