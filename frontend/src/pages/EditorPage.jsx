import { useMemo, useState } from "react";
import Notice from "../components/Notice.jsx";
import { api } from "../lib/api.js";

const WAGE = new Intl.NumberFormat("pt-BR");
const MAX_WAGE = 50_000_000;

let rosterCache = null;

export default function EditorPage() {
  const [roster, setRoster] = useState(rosterCache);
  const [browse, setBrowse] = useState("club");
  const [browseQuery, setBrowseQuery] = useState("");
  const [selectedClubUid, setSelectedClubUid] = useState(0);
  const [selectedTeamUid, setSelectedTeamUid] = useState(0);
  const [query, setQuery] = useState("");
  const [sheet, setSheet] = useState(null);
  const [draft, setDraft] = useState(null);
  const [clubQuery, setClubQuery] = useState("");
  const [busy, setBusy] = useState("");
  const [error, setError] = useState("");
  const [saved, setSaved] = useState("");

  const matches = useMemo(() => filterRoster(roster?.players ?? [], query), [roster, query]);
  const byStem = useMemo(() => indexStems(roster?.clubs ?? []), [roster]);
  const playersByTeam = useMemo(() => indexPlayers(roster?.players ?? []), [roster]);
  const browseHits = useMemo(() => dedupeStems(filterClubs(roster?.clubs ?? [], browseQuery)), [roster, browseQuery]);
  const clubHits = useMemo(() => dedupeStems(filterClubs(roster?.clubs ?? [], clubQuery)).slice(0, 8), [roster, clubQuery]);
  const selectedClub = (roster?.clubs ?? []).find((club) => club.uid === selectedClubUid) ?? null;
  const squads = useMemo(
    () => selectedClub ? presentSquads(familySquads(byStem, selectedClub)) : [],
    [byStem, selectedClub]
  );
  const squadPlayers = useMemo(() => filterSquad(playersByTeam.get(selectedTeamUid) ?? [], query), [playersByTeam, selectedTeamUid, query]);
  const groups = useMemo(() => groupFields(sheet?.fields ?? []), [sheet]);
  const pending = sheet && draft ? changes(sheet, draft) : null;

  async function loadRoster(refresh = false) {
    setError("");
    setSaved("");
    setBusy("roster");
    try {
      const data = await api(`/editor/roster${refresh ? "?refresh=true" : ""}`);
      rosterCache = data;
      setRoster(data);
    } catch (ex) {
      setError(ex.message);
    } finally {
      setBusy("");
    }
  }

  async function openPlayer(uid) {
    setError("");
    setSaved("");
    setBusy("player");
    try {
      const data = await api(`/editor/players/${uid}`);
      setSheet(data);
      setDraft(draftFrom(data));
      setClubQuery("");
    } catch (ex) {
      setError(ex.message);
    } finally {
      setBusy("");
    }
  }

  async function save() {
    if (!sheet || !draft) return;
    const live = readDraftFromDom(sheet, draft);
    const now = changes(sheet, live);
    setDraft(live);
    if (now.error || !now.dirty) return;
    setError("");
    setSaved("");
    setBusy("save");
    try {
      const data = await api(`/editor/players/${sheet.uid}`, {
        method: "PUT",
        body: JSON.stringify(now.body)
      });
      setSheet(data);
      setDraft(draftFrom(data));
      setSaved("Gravado na memória do FM. O jogo só aplica o valor quando avança um dia: clique em Continuar uma vez e abra o jogador de novo. Salve o jogo antes de fechar o FM, senão a alteração se perde.");
      setRoster((current) => {
        if (!current) return current;
        const players = current.players.map((player) => player.uid === data.uid
          ? {
              ...player,
              currentAbility: data.currentAbility,
              potentialAbility: data.potentialAbility,
              clubUid: data.clubUid ?? 0,
              teamUid: data.teamUid ?? 0
            }
          : player);
        const next = { ...current, players };
        rosterCache = next;
        return next;
      });
    } catch (ex) {
      setError(ex.message);
    } finally {
      setBusy("");
    }
  }

  function openClub(club) {
    const family = familyClubs(byStem, club);
    const head = family.reduce((best, item) => item.reputation > best.reputation ? item : best, club);
    const options = familySquads(byStem, head);
    const picked = options.find((squad) => squad.clubUid === head.uid && squad.kind === "senior")
      ?? options.find((squad) => squad.kind === "senior")
      ?? options[0];
    setSelectedClubUid(head.uid);
    setSelectedTeamUid(picked?.teamUid ?? 0);
    setQuery("");
  }

  function chooseSquad(squad) {
    setDraft((current) => current && ({ ...current, teamUid: String(squad.teamUid), clubUid: String(squad.clubUid) }));
    setClubQuery("");
  }

  function patchField(id, raw) {
    setDraft((current) => current && ({
      ...current,
      fields: { ...current.fields, [id]: raw }
    }));
  }

  return (
    <div className="stack">
      {error ? <Notice tone="error">{error}</Notice> : null}
      {saved ? <Notice>{saved}</Notice> : null}
      <div className="editor-layout">
        <section className="panel stack" aria-label="Elenco">
          <div className="toolbar">
            <button type="button" className="btn btn-primary" onClick={() => loadRoster(Boolean(roster))} disabled={busy !== ""}>
              {busy === "roster" ? "Lendo o fm.exe…" : roster ? "Ler de novo" : "Ler elenco"}
            </button>
          </div>
          {roster ? (
            <p className="hint">{WAGE.format(roster.count)} jogadores · build {roster.fileVersion}</p>
          ) : (
            <p className="hint">Abre um save no Football Manager e lê o elenco da memória.</p>
          )}
          <div className="mode-switch" role="tablist" aria-label="Busca">
            <button type="button" role="tab" aria-selected={browse === "club"} onClick={() => setBrowse("club")}>Clube</button>
            <button type="button" role="tab" aria-selected={browse === "player"} onClick={() => setBrowse("player")}>Jogador</button>
          </div>
          {browse === "player" ? (
            <>
              <label className="field">
                <span>Jogador</span>
                <input
                  value={query}
                  placeholder="Nome"
                  disabled={!roster}
                  onChange={(event) => setQuery(event.target.value)}
                />
              </label>
              <PlayerList players={matches} sheet={sheet} busy={busy} empty={roster && query.trim() && matches.length === 0 ? "Nenhum jogador com esse nome." : ""} onOpen={openPlayer} />
            </>
          ) : selectedClub ? (
            <>
              <div className="squad-head">
                <button type="button" className="btn btn-ghost" onClick={() => { setSelectedClubUid(0); setSelectedTeamUid(0); }}>Clubes</button>
                <strong>{clubTitle(selectedClub)}</strong>
              </div>
              <div className="squad-row" role="tablist" aria-label="Plantéis">
                {squads.map((squad) => (
                  <button
                    key={squad.teamUid}
                    type="button"
                    className="squad-chip"
                    role="tab"
                    aria-selected={selectedTeamUid === squad.teamUid}
                    onClick={() => { setSelectedTeamUid(squad.teamUid); setQuery(""); }}
                  >
                    {squad.title}
                    <span>{playersByTeam.get(squad.teamUid)?.length ?? 0}</span>
                  </button>
                ))}
              </div>
              <label className="field">
                <span>Jogador</span>
                <input
                  value={query}
                  placeholder="Filtrar o plantel"
                  onChange={(event) => setQuery(event.target.value)}
                />
              </label>
              <PlayerList
                players={squadPlayers}
                sheet={sheet}
                busy={busy}
                empty={squadPlayers.length === 0 ? (query.trim() ? "Nenhum jogador com esse nome." : "Nenhum jogador neste plantel.") : ""}
                onOpen={openPlayer}
              />
            </>
          ) : (
            <>
              <label className="field">
                <span>Clube</span>
                <input
                  value={browseQuery}
                  placeholder="Nome ou sigla"
                  disabled={!roster}
                  onChange={(event) => setBrowseQuery(event.target.value)}
                />
              </label>
              {!browseQuery.trim() ? <p className="hint">Pesquisa um clube para ver o plantel, o feminino, a base e o time C.</p> : null}
              <ul className="roster-scroll">
                {roster && browseQuery.trim() && browseHits.length === 0 ? <li className="hint">Nenhum clube com esse nome ou sigla.</li> : null}
                {browseHits.map((club) => {
                  const count = familySquads(byStem, club).length;
                  return (
                    <li key={club.uid}>
                      <button type="button" className="roster-hit" onClick={() => openClub(club)} disabled={busy !== ""}>
                        <strong>{clubTitle(club)}</strong>
                        <span>{count > 1 ? `${count} plantéis` : "Plantel"}</span>
                      </button>
                    </li>
                  );
                })}
              </ul>
            </>
          )}
        </section>

        <section className="panel stack" aria-label="Ficha">
          {!sheet || !draft ? (
            <p className="empty">Escolhe um jogador para editar atributos, clube, salário e contrato.</p>
          ) : (
            <>
              <header className="editor-head">
                <div>
                  <p className="kicker">UID {sheet.uid}</p>
                  <h2>{sheet.name}</h2>
                </div>
                <div className="sheet-actions">
                  <button
                    type="button"
                    className="btn btn-primary"
                    onMouseDown={(event) => event.preventDefault()}
                    onClick={save}
                    disabled={busy !== ""}
                  >
                    {busy === "save" ? "Gravando…" : "Gravar no jogo"}
                  </button>
                </div>
              </header>
              <div className="club-picker">
                <label className="field">
                  <span>Clube</span>
                  <input
                    value={clubQuery}
                    placeholder={sheetPlaceholder(sheet)}
                    disabled={!sheet.canEditClub || busy !== ""}
                    onChange={(event) => setClubQuery(event.target.value)}
                  />
                </label>
                <p className={String(draft.teamUid) !== String(sheet.teamUid ?? "") ? "hint club-chosen" : "hint"}>
                  {clubLabel(byStem, draft, sheet)}
                </p>
                {sheet.canEditClub && clubHits.length > 0 ? (
                  <ul className="roster-scroll club-scroll">
                    {clubHits.map((club) => {
                      const options = presentSquads(familySquads(byStem, club));
                      if (options.length <= 1) {
                        const squad = options[0];
                        return (
                          <li key={squad?.teamUid ?? club.uid}>
                            <button
                              type="button"
                              className="roster-hit"
                              aria-current={squad && String(draft.teamUid) === String(squad.teamUid) ? "true" : undefined}
                              onClick={() => squad && chooseSquad(squad)}
                              disabled={!squad}
                            >
                              <strong>{clubTitle(club)}</strong>
                              <span>{squad?.label ?? "Principal"}</span>
                              <span className="mono">{squad ? playersByTeam.get(squad.teamUid)?.length ?? 0 : ""}</span>
                            </button>
                          </li>
                        );
                      }
                      return (
                        <li key={club.uid} className="club-group">
                          <p className="club-group-name">{clubTitle(club)}</p>
                          {options.map((squad) => (
                            <button
                              key={squad.teamUid}
                              type="button"
                              className="roster-hit"
                              aria-current={String(draft.teamUid) === String(squad.teamUid) ? "true" : undefined}
                              onClick={() => chooseSquad(squad)}
                            >
                              <strong>{squad.title}</strong>
                              <span className="mono">{playersByTeam.get(squad.teamUid)?.length ?? 0}</span>
                            </button>
                          ))}
                        </li>
                      );
                    })}
                  </ul>
                ) : null}
                {!sheet.canEditClub ? <p className="hint">Este jogador não tem time de contrato na memória.</p> : null}
              </div>
              {pending?.error ? <Notice tone="warn">{pending.error}</Notice> : null}
              <div className="ability-row">
                <NumberField
                  fieldKey="currentAbility"
                  label="Habilidade atual"
                  min={1}
                  max={200}
                  value={draft.currentAbility}
                  band={band(Number(draft.currentAbility), 200)}
                  dirty={Number(draft.currentAbility) !== sheet.currentAbility}
                  onChange={(value) => setDraft((current) => current && ({ ...current, currentAbility: value }))}
                />
                <NumberField
                  fieldKey="potentialAbility"
                  label="Potencial"
                  min={1}
                  max={200}
                  value={draft.potentialAbility}
                  band={band(Number(draft.potentialAbility), 200)}
                  dirty={Number(draft.potentialAbility) !== sheet.potentialAbility}
                  onChange={(value) => setDraft((current) => current && ({ ...current, potentialAbility: value }))}
                />
                <NumberField
                  fieldKey="weeklyWage"
                  label="Salário semanal"
                  min={0}
                  max={MAX_WAGE}
                  value={draft.weeklyWage}
                  disabled={!sheet.canEditContract}
                  dirty={sheet.canEditContract && String(draft.weeklyWage) !== String(sheet.weeklyWage ?? "")}
                  onChange={(value) => setDraft((current) => current && ({ ...current, weeklyWage: value }))}
                />
                <label className="field">
                  <span>Por ano</span>
                  <input readOnly tabIndex={-1} value={annualLabel(draft.weeklyWage)} />
                </label>
                <label className={`field${draft.contractEnd !== (sheet.contractEnd ?? "") ? " is-dirty-field" : ""}`}>
                  <span>Fim do contrato</span>
                  <input
                    data-field="contractEnd"
                    type="date"
                    min="2000-01-01"
                    max="2100-12-31"
                    value={draft.contractEnd}
                    disabled={!sheet.canEditContract}
                    onChange={(event) => setDraft((current) => current && ({ ...current, contractEnd: event.target.value }))}
                  />
                </label>
              </div>
              {!sheet.canEditContract ? <p className="hint">Este jogador não tem contrato na memória. Atributos e habilidade ainda podem ser gravados.</p> : (
                <p className="hint">O salário é o número que o jogo guarda por semana. A moeda na tela do FM depende do save.</p>
              )}
              {groups.map((group) => (
                <div key={group.name}>
                  <h3 className="editor-group">{group.name}</h3>
                  <div className="attr-grid">
                    {group.fields.map((field) => (
                      <label key={field.id} className={Number(draft.fields[field.id]) !== field.value ? "attr is-dirty" : "attr"}>
                        <span>{field.label}</span>
                        <input
                          type="number"
                          inputMode="numeric"
                          min={field.min}
                          max={field.max}
                          data-band={band(Number(draft.fields[field.id]), field.max)}
                          value={draft.fields[field.id]}
                          data-field={field.id}
                          aria-label={field.label}
                          onInput={(event) => patchField(field.id, event.target.value)}
                          onChange={(event) => patchField(field.id, event.target.value)}
                        />
                      </label>
                    ))}
                  </div>
                </div>
              ))}
            </>
          )}
        </section>
      </div>
    </div>
  );
}

function NumberField({ fieldKey, label, min, max, value, band: tone, dirty, disabled, onChange }) {
  return (
    <label className={dirty ? "field is-dirty-field" : "field"}>
      <span>{label}</span>
      <input
        data-field={fieldKey}
        type="number"
        inputMode="numeric"
        min={min}
        max={max}
        disabled={disabled}
        data-band={tone || undefined}
        value={value}
        onInput={(event) => onChange(event.target.value)}
        onChange={(event) => onChange(event.target.value)}
      />
    </label>
  );
}

function readDraftFromDom(sheet, draft) {
  if (!sheet) return draft;
  const root = document.querySelector('[aria-label="Ficha"]');
  if (!root) return draft;
  const next = { ...draft, fields: { ...draft.fields } };
  for (const input of root.querySelectorAll("input[data-field]")) {
    const key = input.getAttribute("data-field");
    if (!key) continue;
    if (key === "currentAbility" || key === "potentialAbility" || key === "weeklyWage" || key === "contractEnd")
      next[key] = input.value;
    else if (Object.prototype.hasOwnProperty.call(next.fields, key))
      next.fields[key] = input.value;
  }
  return next;
}

function draftFrom(sheet) {
  return {
    currentAbility: String(sheet.currentAbility),
    potentialAbility: String(sheet.potentialAbility),
    weeklyWage: sheet.weeklyWage == null ? "" : String(sheet.weeklyWage),
    contractEnd: sheet.contractEnd ?? "",
    clubUid: sheet.clubUid == null ? "" : String(sheet.clubUid),
    teamUid: sheet.teamUid == null ? "" : String(sheet.teamUid),
    fields: Object.fromEntries(sheet.fields.map((field) => [field.id, String(field.value)]))
  };
}

function changes(sheet, draft) {
  const body = {};
  const fields = {};
  for (const field of sheet.fields) {
    const raw = draft.fields[field.id];
    if (raw === "" || raw == null) return { error: `Informe ${field.label}.`, dirty: false, body };
    const value = Number(raw);
    if (!Number.isInteger(value) || value < field.min || value > field.max)
      return { error: `${field.label} fica entre ${field.min} e ${field.max}.`, dirty: false, body };
    if (value !== field.value) fields[field.id] = value;
  }

  const currentAbility = Number(draft.currentAbility);
  const potentialAbility = Number(draft.potentialAbility);
  if (!Number.isInteger(currentAbility) || currentAbility < 1 || currentAbility > 200)
    return { error: "Habilidade atual fica entre 1 e 200.", dirty: false, body };
  if (!Number.isInteger(potentialAbility) || potentialAbility < 1 || potentialAbility > 200)
    return { error: "Potencial fica entre 1 e 200.", dirty: false, body };
  if (currentAbility !== sheet.currentAbility) body.currentAbility = currentAbility;
  if (potentialAbility !== sheet.potentialAbility) body.potentialAbility = potentialAbility;
  if (Object.keys(fields).length) body.fields = fields;

  if (sheet.canEditContract) {
    if (draft.weeklyWage === "") return { error: "Informe o salário semanal.", dirty: false, body };
    const wage = Number(draft.weeklyWage);
    if (!Number.isInteger(wage) || wage < 0 || wage > MAX_WAGE)
      return { error: "O salário semanal fica entre 0 e 50.000.000.", dirty: false, body };
    if (wage !== sheet.weeklyWage) body.weeklyWage = wage;
    if (!draft.contractEnd) {
      if (sheet.contractEnd) return { error: "Informe o fim do contrato.", dirty: false, body };
    } else if (draft.contractEnd !== (sheet.contractEnd ?? "")) {
      body.contractEnd = draft.contractEnd;
    }
  }

  if (sheet.canEditClub) {
    const nextTeam = draft.teamUid === "" ? null : Number(draft.teamUid);
    const currentTeam = sheet.teamUid ?? null;
    if (nextTeam !== currentTeam) {
      if (!Number.isInteger(nextTeam) || nextTeam <= 0)
        return { error: "Escolha um plantel.", dirty: false, body };
      body.teamUid = nextTeam;
    }
  }

  return { error: "", dirty: Object.keys(body).length > 0, body };
}

function clubLabel(byStem, draft, sheet) {
  const squad = findSquad(byStem, draft.teamUid);
  if (squad) return `Contrato em ${squad.clubName} · ${squad.label}`;
  if (sheet.clubName && sheet.squadLabel) return `Contrato em ${sheet.clubName} · ${sheet.squadLabel}`;
  return sheet.clubName ? `Contrato em ${sheet.clubName}` : "Sem clube na memória";
}

function sheetPlaceholder(sheet) {
  if (sheet.clubName && sheet.squadLabel) return `${sheet.clubName} · ${sheet.squadLabel}`;
  return sheet.clubName || "Buscar clube";
}

function PlayerList({ players, sheet, busy, empty, onOpen }) {
  return (
    <ul className="roster-scroll">
      {empty ? <li className="hint">{empty}</li> : null}
      {players.map((player) => (
        <li key={player.uid}>
          <button
            type="button"
            className="roster-hit"
            aria-current={sheet?.uid === player.uid ? "true" : undefined}
            onClick={() => onOpen(player.uid)}
            disabled={busy !== ""}
          >
            <strong>{player.name}</strong>
            <span className="mono">{player.currentAbility}/{player.potentialAbility}</span>
          </button>
        </li>
      ))}
    </ul>
  );
}

const KIND_RANK = { senior: 0, women: 1, reserve: 2, third: 3, youth: 4, other: 5 };

function indexStems(clubs) {
  const map = new Map();
  for (const club of clubs) {
    const key = club.stem || `uid:${club.uid}`;
    const list = map.get(key) ?? [];
    list.push(club);
    map.set(key, list);
  }
  return map;
}

function indexPlayers(players) {
  const map = new Map();
  for (const player of players) {
    if (!player.teamUid) continue;
    const list = map.get(player.teamUid) ?? [];
    list.push(player);
    map.set(player.teamUid, list);
  }
  for (const list of map.values())
    list.sort((left, right) => right.currentAbility - left.currentAbility || left.name.localeCompare(right.name, "pt"));
  return map;
}

function familyClubs(byStem, club) {
  if (!club) return [];
  if (!club.stem) return [club];
  const list = byStem.get(club.stem) ?? [club];
  return list.length > 12 ? [club] : list;
}

function familySquads(byStem, club) {
  return familyClubs(byStem, club)
    .flatMap((item) => (item.squads ?? []).map((squad) => ({
      ...squad,
      clubUid: item.uid,
      clubName: item.name
    })))
    .sort(compareSquads);
}

function compareSquads(left, right) {
  const rank = (KIND_RANK[left.kind] ?? 9) - (KIND_RANK[right.kind] ?? 9);
  if (rank) return rank;
  return left.label.localeCompare(right.label, "pt");
}

function presentSquads(squads) {
  const counts = new Map();
  for (const squad of squads) counts.set(squad.label, (counts.get(squad.label) ?? 0) + 1);
  return squads.map((squad) => ({
    ...squad,
    title: counts.get(squad.label) > 1 ? `${squad.clubName} · ${squad.label}` : squad.label
  }));
}

function findSquad(byStem, teamUid) {
  if (!teamUid) return null;
  for (const clubs of byStem.values()) {
    for (const club of clubs) {
      const squad = (club.squads ?? []).find((item) => String(item.teamUid) === String(teamUid));
      if (squad) return { ...squad, clubName: club.name, clubUid: club.uid };
    }
  }
  return null;
}

function dedupeStems(clubs) {
  const seen = new Set();
  const result = [];
  for (const club of clubs) {
    const key = club.stem || `uid:${club.uid}`;
    if (seen.has(key)) continue;
    seen.add(key);
    result.push(club);
  }
  return result;
}

function filterSquad(players, query) {
  const needle = fold(query.trim());
  if (!needle) return players;
  return players.filter((player) => fold(player.name).includes(needle));
}

function clubTitle(club) {
  const code = (club.abbreviation ?? "").trim();
  const foldedCode = fold(code);
  const foldedName = fold(club.name ?? "");
  if (!foldedCode || foldedCode === foldedName || foldedName.startsWith(foldedCode)) return club.name;
  return `${club.name} (${code})`;
}

function groupFields(fields) {
  const groups = [];
  for (const field of fields) {
    let group = groups.find((item) => item.name === field.group);
    if (!group) {
      group = { name: field.group, fields: [] };
      groups.push(group);
    }
    group.fields.push(field);
  }
  return groups;
}

function filterClubs(clubs, query) {
  const needle = fold(query.trim());
  if (!needle) return [];
  const compactNeedle = needle.replaceAll(" ", "");
  const hits = [];
  for (const club of clubs) {
    const name = fold(club.name);
    const code = fold(club.abbreviation ?? "");
    const compactCode = code.replaceAll(" ", "");
    const nameHit = name.includes(needle);
    const codeHit = code.length > 0 && (code.includes(needle) || compactCode.includes(compactNeedle));
    if (!nameHit && !codeHit) continue;
    hits.push({ club, exact: compactCode.length > 0 && compactCode === compactNeedle });
  }

  hits.sort((left, right) => {
    if (left.exact !== right.exact) return left.exact ? -1 : 1;
    return right.club.reputation - left.club.reputation;
  });
  return hits.slice(0, 40).map((hit) => hit.club);
}

function filterRoster(players, query) {
  const needle = fold(query.trim());
  if (!needle) return [];
  const hits = [];
  for (const player of players) {
    if (fold(player.name).includes(needle)) hits.push(player);
    if (hits.length === 40) break;
  }
  return hits;
}

function fold(value) {
  return value.normalize("NFD").replace(/\p{M}/gu, "").toLowerCase();
}

function band(value, max) {
  if (!Number.isFinite(value)) return "";
  if (max > 20) {
    if (value >= 160) return "elite";
    if (value >= 130) return "high";
    if (value >= 80) return "mid";
    return "low";
  }
  if (value >= 16) return "elite";
  if (value >= 12) return "high";
  if (value >= 7) return "mid";
  if (value <= 0) return "";
  return "low";
}

function annualLabel(weekly) {
  const wage = Number(weekly);
  if (!Number.isInteger(wage) || wage < 0) return "—";
  return WAGE.format(wage * 52);
}
