const SESSION_KEY = "fm-market-session";

function readSession() {
  try {
    const raw = localStorage.getItem(SESSION_KEY);
    const data = raw ? JSON.parse(raw) : null;
    return data && typeof data.name === "string" ? data : null;
  } catch {
    return null;
  }
}

const listeners = new Set();
let session = readSession();

export function getSession() {
  return session;
}

export function subscribeSession(listener) {
  listeners.add(listener);
  return () => listeners.delete(listener);
}

export function signIn(name) {
  session = { name: name.trim() || "Diretor", since: new Date().toISOString() };
  localStorage.setItem(SESSION_KEY, JSON.stringify(session));
  listeners.forEach((listener) => listener());
}

export function signOut() {
  session = null;
  localStorage.removeItem(SESSION_KEY);
  listeners.forEach((listener) => listener());
}
