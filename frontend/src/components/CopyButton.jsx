import { useEffect, useState } from "react";

export default function CopyButton({ value, className = "btn", title = "Copiar", children }) {
  const [state, setState] = useState("idle");

  useEffect(() => {
    if (state === "idle") return undefined;
    const timer = setTimeout(() => setState("idle"), 1400);
    return () => clearTimeout(timer);
  }, [state]);

  async function copy(event) {
    event.stopPropagation();
    try {
      await navigator.clipboard.writeText(String(value));
      setState("copied");
    } catch {
      setState("failed");
    }
  }

  return (
    <button type="button" className={className} title={title} data-copy={state} onClick={copy}>
      {children}
      <span className="copy-flag" role="status">
        {state === "copied" ? "Copiado" : state === "failed" ? "Sem acesso à área de transferência" : ""}
      </span>
    </button>
  );
}
