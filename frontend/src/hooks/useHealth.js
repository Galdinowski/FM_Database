import { useEffect, useState } from "react";
import { api } from "../lib/api.js";

export function useHealth(refreshKey) {
  const [health, setHealth] = useState(null);

  useEffect(() => {
    let active = true;
    api("/health", { silent: true })
      .then((data) => {
        if (active) setHealth(data);
      })
      .catch(() => {});
    return () => {
      active = false;
    };
  }, [refreshKey]);

  return health;
}
