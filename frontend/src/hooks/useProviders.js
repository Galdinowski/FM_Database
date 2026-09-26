import { useEffect, useState } from "react";
import { api } from "../lib/api.js";

export function useProviders({ preferLatest = false, preferredSource } = {}) {
  const [providers, setProviders] = useState([]);
  const [source, setSource] = useState("");
  const [error, setError] = useState("");

  useEffect(() => {
    api("/providers")
      .then((data) => {
        const list = data.providers ?? [];
        const preferred = list.find((p) => p.source === preferredSource && p.configured);
        const ordered = preferred
          ? [preferred, ...list.filter((p) => p !== preferred)]
          : list;
        setProviders(ordered);
        const latest = ordered.find((p) => p.configured && p.supportsLatestTransfers)?.source;
        const firstConfigured = ordered.find((p) => p.configured)?.source;
        setSource(
          preferred?.source ||
            (preferLatest
              ? latest || data.defaultLatestSource || firstConfigured || data.defaultSource || ""
              : firstConfigured || data.defaultSource || "")
        );
      })
      .catch((ex) => setError(ex.message));
  }, [preferLatest, preferredSource]);

  const selected = providers.find((p) => p.source === source);
  return { providers, source, setSource, selected, error };
}
