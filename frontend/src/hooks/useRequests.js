import { useSyncExternalStore } from "react";
import { getRequests, subscribeRequests } from "../lib/api.js";

export function useRequests() {
  return useSyncExternalStore(subscribeRequests, getRequests);
}
