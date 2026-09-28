const MATCH_STATUS = {
  Confirmed: { tone: "ok", label: "Confirmado" },
  Rejected: { tone: "bad", label: "Rejeitado" },
  NoMatch: { tone: "muted", label: "Sem match" }
};

export function matchStatus(status) {
  return MATCH_STATUS[status] ?? { tone: "warn", label: "Em revisão" };
}

const INTEGRATION_STATUS = {
  up: { tone: "ok", label: "No ar" },
  down: { tone: "bad", label: "Fora do ar" }
};

export function integrationStatus(status) {
  return INTEGRATION_STATUS[status] ?? { tone: "warn", label: "Falta chave" };
}

export function clubName(value) {
  const name = (value ?? "").trim();
  return name || "—";
}

export function knownFee(movement) {
  if (movement.fee && movement.fee !== "-" && movement.fee !== "Unknown") return movement.fee;
  if (movement.feeEur === 0) return "Sem custo";
  if (movement.feeEur > 0) return `${movement.feeEur} EUR`;
  return null;
}

export function feeLabel(movement) {
  return knownFee(movement) ?? "Não divulgado";
}
