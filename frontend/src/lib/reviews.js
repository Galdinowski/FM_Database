export function scopeLabel(review) {
  const parts = [review.team, review.league, review.player].filter(Boolean);
  return parts.length ? parts.join(" · ") : "Todo o mercado";
}
