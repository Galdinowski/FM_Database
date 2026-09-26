import { useCallback, useEffect, useState, useSyncExternalStore } from "react";
import { api, getConnection, subscribeConnection } from "../lib/api.js";

const RETRY_MS = 4000;

export function useConnection() {
  return useSyncExternalStore(subscribeConnection, getConnection);
}

export function useBackend() {
  const status = useConnection();
  const [checking, setChecking] = useState(false);

  const check = useCallback(() => {
    setChecking(true);
    return api("/health", { silent: true, probe: true })
      .catch(() => {})
      .finally(() => setChecking(false));
  }, []);

  useEffect(() => {
    if (status === "unknown") check();
    if (status !== "offline") return undefined;
    const timer = setInterval(check, RETRY_MS);
    return () => clearInterval(timer);
  }, [status, check]);

  return { status, checking, retry: check };
}
