import { useMemo, useState } from "react";
import { downloadXml } from "../lib/download.js";
import CopyButton from "./CopyButton.jsx";

const COUNT = new Intl.NumberFormat("pt-BR");
const SIZE = new Intl.NumberFormat("pt-BR", { maximumFractionDigits: 1 });

export default function XmlViewer({ xml, fileName, folder, emptyText }) {
  const [open, setOpen] = useState(false);
  const facts = useMemo(() => {
    if (!xml) return null;
    return {
      changes: xml.match(/^\t\t<record>\r?$/gm)?.length ?? 0,
      lines: xml.split("\n").length,
      kb: new Blob([xml]).size / 1024
    };
  }, [xml]);

  if (!xml) return <p className="empty">{emptyText}</p>;

  return (
    <section className="xml-viewer" aria-label="XML do editor">
      <header className="xml-head">
        <div className="xml-title">
          <h2>{fileName}</h2>
          <p className="mono">
            {COUNT.format(facts.changes)} {facts.changes === 1 ? "alteração" : "alterações"} · {COUNT.format(facts.lines)} linhas · {SIZE.format(facts.kb)} KB
          </p>
        </div>
        <div className="toolbar">
          <CopyButton value={xml}>Copiar</CopyButton>
          <button type="button" className="btn" aria-expanded={open} onClick={() => setOpen(!open)}>
            {open ? "Recolher" : "Expandir"}
          </button>
          <button type="button" className="btn btn-primary" onClick={() => downloadXml(xml, fileName)}>Baixar XML</button>
        </div>
      </header>
      {folder ? (
        <p className="xml-folder">
          Salve em{" "}
          <CopyButton value={folder} className="copy-value mono" title="Copiar a pasta">{folder}</CopyButton>
          {" "}e carregue no editor do FM.
        </p>
      ) : null}
      <pre className={open ? "xml is-open" : "xml"}>{xml}</pre>
    </section>
  );
}
