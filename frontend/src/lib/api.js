const REQUEST_LABELS = [
  ["/transfers", "Buscando transferências"],
  ["/sync", "Sincronizando movimentos"],
  ["/matches", "Salvando decisão"],
  ["/export", "Gerando XML"],
  ["/editor/roster", "Lendo o elenco na memória"],
  ["/editor/players", "Gravando o jogador no fm.exe"],
  ["/database", "Lendo o fm.exe e as transferências"],
  ["/integrations", "Testando as integrações"],
  ["/providers", "Carregando fontes"],
  ["/paths", "Procurando a pasta do editor"]
];

const OFFLINE_MESSAGE = "O backend não está respondendo. Inicie a API e tente de novo.";

function createStore(initial) {
  let value = initial;
  const listeners = new Set();
  return {
    get: () => value,
    set(next) {
      if (Object.is(next, value)) return;
      value = next;
      listeners.forEach((listener) => listener());
    },
    subscribe(listener) {
      listeners.add(listener);
      return () => listeners.delete(listener);
    }
  };
}

const pending = new Map();
const requestStore = createStore([]);
const connectionStore = createStore("unknown");
let nextId = 0;

export const subscribeRequests = requestStore.subscribe;
export const getRequests = requestStore.get;
export const subscribeConnection = connectionStore.subscribe;
export const getConnection = connectionStore.get;

function syncRequests() {
  requestStore.set([...pending.values()]);
}

function labelFor(path) {
  return REQUEST_LABELS.find(([prefix]) => path.startsWith(prefix))?.[1] ?? "Consultando a API";
}

function offlineError() {
  const error = new Error(OFFLINE_MESSAGE);
  error.code = "offline";
  return error;
}

// Vite's dev proxy answers an empty 500 when the backend refuses the connection.
function isProxyFailure(response, text) {
  return [502, 503, 504].includes(response.status) || (response.status === 500 && !text);
}

export async function api(path, { silent = false, probe = false, ...options } = {}) {
  if (!probe && connectionStore.get() === "offline") throw offlineError();

  const id = nextId++;
  if (!silent) {
    pending.set(id, { id, label: labelFor(path), startedAt: Date.now() });
    syncRequests();
  }
  try {
    let response;
    try {
      response = await fetch(path, {
        ...options,
        headers: { "Content-Type": "application/json", ...(options.headers ?? {}) }
      });
    } catch (ex) {
      if (ex.name === "AbortError") throw ex;
      connectionStore.set("offline");
      throw offlineError();
    }
    const text = await response.text();
    if (isProxyFailure(response, text)) {
      connectionStore.set("offline");
      throw offlineError();
    }
    connectionStore.set("online");
    const data = text ? JSON.parse(text) : null;
    if (!response.ok) {
      const error = new Error(data?.error ?? text ?? response.statusText);
      error.code = data?.code;
      throw error;
    }
    return data;
  } finally {
    if (pending.delete(id)) syncRequests();
  }
}
