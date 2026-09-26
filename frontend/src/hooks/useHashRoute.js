import { useEffect, useState } from "react";

function readHash(validIds, fallback) {
  const id = window.location.hash.slice(1);
  return validIds.includes(id) ? id : fallback;
}

export function useHashRoute(validIds, fallback) {
  const [route, setRoute] = useState(() => readHash(validIds, fallback));

  useEffect(() => {
    const sync = () => setRoute(readHash(validIds, fallback));
    window.addEventListener("hashchange", sync);
    return () => window.removeEventListener("hashchange", sync);
  }, [validIds, fallback]);

  return route;
}
