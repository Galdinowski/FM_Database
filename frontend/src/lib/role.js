const ROLE_KEY = "fm-market-role";

function readRole() {
  return localStorage.getItem(ROLE_KEY) === "user" ? "user" : "admin";
}

const listeners = new Set();
let role = readRole();

export function getRole() {
  return role;
}

export function subscribeRole(listener) {
  listeners.add(listener);
  return () => listeners.delete(listener);
}

export function setRole(next) {
  const value = next === "user" ? "user" : "admin";
  localStorage.setItem(ROLE_KEY, value);
  if (value === role) return;
  role = value;
  listeners.forEach((listener) => listener());
}
