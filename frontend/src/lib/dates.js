function isoFromParts(year, month, day) {
  return `${year}-${String(month).padStart(2, "0")}-${String(day).padStart(2, "0")}`;
}

export function isoToday() {
  const now = new Date();
  return isoFromParts(now.getFullYear(), now.getMonth() + 1, now.getDate());
}

export function isoDaysAgo(days) {
  const now = new Date();
  const then = new Date(now.getFullYear(), now.getMonth(), now.getDate() - days);
  return isoFromParts(then.getFullYear(), then.getMonth() + 1, then.getDate());
}

export function clipIso(value) {
  const today = isoToday();
  if (!value) return today;
  return value > today ? today : value;
}

export function formatBrDate(value) {
  if (!value) return "sem data";
  const raw = String(value).trim();
  const isoDay = raw.match(/^(\d{4})-(\d{2})-(\d{2})/);
  if (isoDay) return `${isoDay[3]}/${isoDay[2]}/${isoDay[1]}`;
  return raw;
}
