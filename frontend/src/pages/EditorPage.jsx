import { useEffect, useMemo, useRef, useState } from "react";
import Notice from "../components/Notice.jsx";
import { api } from "../lib/api.js";

const WAGE = new Intl.NumberFormat("pt-BR");
const MONEY = new Intl.NumberFormat("pt-BR");
const AVERAGE = new Intl.NumberFormat("pt-BR", { minimumFractionDigits: 1, maximumFractionDigits: 1 });
const MAX_WAGE = 50_000_000;

const POSITION_SPOTS = {
  striker: { abbr: "ATA", x: 50, y: 9 },
  attackingMidfielderLeft: { abbr: "MAE", x: 17, y: 26 },
  attackingMidfielderCentral: { abbr: "MAC", x: 50, y: 26 },
  attackingMidfielderRight: { abbr: "MAD", x: 83, y: 26 },
  midfielderLeft: { abbr: "ME", x: 17, y: 43 },
  midfielderCentral: { abbr: "MC", x: 50, y: 43 },
  midfielderRight: { abbr: "MD", x: 83, y: 43 },
  wingBackLeft: { abbr: "ALE", x: 13, y: 60 },
  defensiveMidfielder: { abbr: "VOL", x: 50, y: 60 },
  wingBackRight: { abbr: "ALD", x: 87, y: 60 },
  defenderLeft: { abbr: "LE", x: 17, y: 76 },
  defenderCentral: { abbr: "ZAG", x: 50, y: 76 },
  defenderRight: { abbr: "LD", x: 83, y: 76 },
  goalkeeper: { abbr: "GOL", x: 50, y: 92 }
};

const GROUP_ORDER = ["Técnicos", "Mentais", "Físicos", "Pés", "Ocultos", "Personalidade", "Goleiro"];
const KEEPER_ORDER = ["Goleiro", "Mentais", "Físicos", "Pés", "Ocultos", "Personalidade", "Técnicos"];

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
  const [pane, setPane] = useState("player");
  const [clubSheet, setClubSheet] = useState(null);
  const [clubDraft, setClubDraft] = useState(null);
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
  const pendingCount = pending ? countChanges(pending.body) : 0;
  const clubPending = clubSheet && clubDraft ? clubChanges(clubSheet, clubDraft) : null;
  const clubPendingCount = clubPending ? countChanges(clubPending.body) : 0;

  const saveRef = useRef(null);
  saveRef.current = () => { if (pane === "club") saveClub(); else save(); };

  useEffect(() => {
    function onKey(event) {
      if ((event.ctrlKey || event.metaKey) && event.key.toLowerCase() === "s") {
        event.preventDefault();
        saveRef.current();
      }
    }
    window.addEventListener("keydown", onKey);
    return () => window.removeEventListener("keydown", onKey);
  }, []);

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
      setPane("player");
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
    if (!sheet || !draft || busy !== "") return;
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

  async function openClubSheet(uid) {
    if (!uid) return;
    setPane("club");
    setError("");
    setSaved("");
    setBusy("club");
    try {
      const data = await api(`/editor/clubs/${uid}`);
      setClubSheet(data);
      setClubDraft(clubDraftFrom(data));
    } catch (ex) {
      setError(ex.message);
    } finally {
      setBusy("");
    }
  }

  async function saveClub() {
    if (!clubSheet || !clubDraft || busy !== "") return;
    const live = readClubDraftFromDom(clubSheet, clubDraft);
    const now = clubChanges(clubSheet, live);
    setClubDraft(live);
    if (now.error || !now.dirty) return;
    setError("");
    setSaved("");
    setBusy("save");
    try {
      const data = await api(`/editor/clubs/${clubSheet.uid}`, {
        method: "PUT",
        body: JSON.stringify(now.body)
      });
      setClubSheet(data);
      setClubDraft(clubDraftFrom(data));
      setSaved("Gravado na memória do FM. Abra a tela do clube de novo, ou avance um dia, para o jogo mostrar o valor. Salve o jogo antes de fechar o FM, senão a alteração se perde.");
      setRoster((current) => {
        if (!current) return current;
        const clubs = current.clubs.map((club) => club.uid === data.uid ? { ...club, reputation: data.reputation } : club);
        const next = { ...current, clubs };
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

  function patchDraft(key, raw) {
    setDraft((current) => current && ({ ...current, [key]: raw }));
  }

  function patchClubField(id, raw) {
    setClubDraft((current) => current && ({
      ...current,
      fields: { ...current.fields, [id]: raw }
    }));
  }

  function patchClubDraft(key, raw) {
    setClubDraft((current) => current && ({ ...current, [key]: raw }));
  }

  const positions = groups.find((group) => group.name === "Posições");
  const playsInGoal = Number(draft?.fields.goalkeeper) >= 15;
  const attributeGroups = orderGroups(groups.filter((group) => group !== positions), playsInGoal);
  const clubMoved = draft && sheet && String(draft.teamUid) !== String(sheet.teamUid ?? "");
  const sheetClub = sheet ? (roster?.clubs ?? []).find((club) => club.uid === sheet.clubUid) : null;
  const activeSquad = squads.find((squad) => squad.teamUid === selectedTeamUid);
  const editingClubUid = activeSquad?.clubUid ?? selectedClub?.uid ?? 0;

  return (
    <div className="editor">
      <aside className="panel roster-panel" aria-label="Elenco">
        <div className="roster-top">
          <div>
            <p className="kicker">Elenco da memória</p>
            <p className="roster-count">
              {roster ? <><strong>{WAGE.format(roster.count)}</strong> jogadores</> : "Nenhum save lido"}
            </p>
            {roster ? <p className="hint mono">build {roster.fileVersion}</p> : null}
          </div>
          <button type="button" className={roster ? "btn" : "btn btn-primary"} onClick={() => loadRoster(Boolean(roster))} disabled={busy !== ""}>
            {busy === "roster" ? "Lendo o fm.exe…" : roster ? "Ler de novo" : "Ler elenco"}
          </button>
        </div>

        <div className="mode-switch" role="tablist" aria-label="Busca">
          <button type="button" role="tab" aria-selected={browse === "club"} onClick={() => setBrowse("club")}>Clube</button>
          <button type="button" role="tab" aria-selected={browse === "player"} onClick={() => setBrowse("player")}>Jogador</button>
        </div>

        {browse === "player" ? (
          <>
            <input
              className="roster-search"
              type="search"
              value={query}
              placeholder="Nome do jogador"
              aria-label="Jogador"
              disabled={!roster}
              onChange={(event) => setQuery(event.target.value)}
            />
            <PlayerList
              players={matches}
              sheet={sheet}
              busy={busy}
              empty={roster && query.trim() && matches.length === 0 ? "Nenhum jogador com esse nome." : ""}
              idle={roster && !query.trim() ? "Digite parte do nome para buscar em todo o banco." : ""}
              onOpen={openPlayer}
            />
          </>
        ) : selectedClub ? (
          <>
            <div className="squad-head">
              <button type="button" className="btn btn-ghost squad-back" onClick={() => { setSelectedClubUid(0); setSelectedTeamUid(0); }} aria-label="Voltar para clubes">←</button>
              <Crest name={selectedClub.name} code={selectedClub.abbreviation} />
              <strong>{clubTitle(selectedClub)}</strong>
              <button
                type="button"
                className="btn squad-edit"
                onClick={() => openClubSheet(editingClubUid)}
                disabled={busy !== "" || !editingClubUid}
              >
                {busy === "club" ? "Lendo…" : "Ficha"}
              </button>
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
            <input
              className="roster-search"
              type="search"
              value={query}
              placeholder="Filtrar o plantel"
              aria-label="Filtrar o plantel"
              onChange={(event) => setQuery(event.target.value)}
            />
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
            <input
              className="roster-search"
              type="search"
              value={browseQuery}
              placeholder="Nome ou sigla do clube"
              aria-label="Clube"
              disabled={!roster}
              onChange={(event) => setBrowseQuery(event.target.value)}
            />
            <ul className="roster-scroll">
              {roster && !browseQuery.trim() ? <li className="roster-note">Pesquise um clube para ver o plantel, o feminino, a base e o time C.</li> : null}
              {roster && browseQuery.trim() && browseHits.length === 0 ? <li className="roster-note">Nenhum clube com esse nome ou sigla.</li> : null}
              {browseHits.map((club) => {
                const count = familySquads(byStem, club).length;
                return (
                  <li key={club.uid}>
                    <button type="button" className="roster-hit club-hit" onClick={() => openClub(club)} disabled={busy !== ""}>
                      <Crest name={club.name} code={club.abbreviation} />
                      <strong>{clubTitle(club)}</strong>
                      <span>{count > 1 ? `${count} plantéis` : "Plantel"}</span>
                    </button>
                  </li>
                );
              })}
            </ul>
          </>
        )}
      </aside>

      <section className={busy === "player" || busy === "club" ? "player-sheet is-loading" : "player-sheet"} aria-label={pane === "club" ? "Ficha do clube" : "Ficha"} aria-busy={busy === "player" || busy === "club"}>
        {error ? <Notice tone="error">{error}</Notice> : null}
        {saved ? <Notice>{saved}</Notice> : null}

        {pane === "club" ? (
          <ClubForm
            sheet={clubSheet}
            draft={clubDraft}
            busy={busy}
            pending={clubPending}
            pendingCount={clubPendingCount}
            canReturn={Boolean(sheet)}
            onReturn={() => setPane("player")}
            onReputation={(value) => patchClubDraft("reputation", value)}
            onField={patchClubField}
            onReset={() => clubSheet && setClubDraft(clubDraftFrom(clubSheet))}
            onSave={saveClub}
          />
        ) : !sheet || !draft ? (
          <SheetEmpty hasRoster={Boolean(roster)} />
        ) : (
          <>
            <header className="player-hero">
              <Crest name={sheet.clubName} code={sheetClub?.abbreviation} large />
              <div className="hero-id">
                <p className="kicker">UID <span className="mono">{sheet.uid}</span></p>
                <h2>{sheet.name}</h2>
                <p className={clubMoved ? "hero-club is-moved" : "hero-club"}>{clubLabel(byStem, draft, sheet)}</p>
                <BestPositions fields={positions?.fields ?? []} draft={draft} />
              </div>
              <div className="hero-dials">
                <AbilityDial
                  fieldKey="currentAbility"
                  label="Habilidade atual"
                  value={draft.currentAbility}
                  original={sheet.currentAbility}
                  onChange={(value) => patchDraft("currentAbility", value)}
                />
                <AbilityDial
                  fieldKey="potentialAbility"
                  label="Potencial"
                  value={draft.potentialAbility}
                  original={sheet.potentialAbility}
                  onChange={(value) => patchDraft("potentialAbility", value)}
                />
              </div>
            </header>

            <div className="contract-strip">
              <div className="club-picker">
                <label className={clubMoved ? "field is-dirty-field" : "field"}>
                  <span>Clube</span>
                  <input
                    type="search"
                    value={clubQuery}
                    placeholder={sheetPlaceholder(sheet)}
                    disabled={!sheet.canEditClub || busy !== ""}
                    onChange={(event) => setClubQuery(event.target.value)}
                    onKeyDown={(event) => { if (event.key === "Escape") setClubQuery(""); }}
                  />
                </label>
                {sheet.canEditClub && clubHits.length > 0 ? (
                  <ul className="roster-scroll club-pop">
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
              </div>
              <NumberField
                fieldKey="weeklyWage"
                label="Salário semanal"
                min={0}
                max={MAX_WAGE}
                value={draft.weeklyWage}
                disabled={!sheet.canEditContract}
                dirty={sheet.canEditContract && String(draft.weeklyWage) !== String(sheet.weeklyWage ?? "")}
                onChange={(value) => patchDraft("weeklyWage", value)}
              />
              <div className="field">
                <span>Por ano</span>
                <output className="annual mono">{annualLabel(draft.weeklyWage)}</output>
              </div>
              <label className={`field${draft.contractEnd !== (sheet.contractEnd ?? "") ? " is-dirty-field" : ""}`}>
                <span>{draft.deal === "loan" ? "Fim do contrato de origem" : "Fim do contrato"}</span>
                <input
                  data-field="contractEnd"
                  type="date"
                  min="2000-01-01"
                  max="2100-12-31"
                  value={draft.contractEnd}
                  disabled={!sheet.canEditContract}
                  onChange={(event) => patchDraft("contractEnd", event.target.value)}
                />
              </label>
              {clubMoved ? (
                <div className="deal-switch" role="group" aria-label="Tipo de mudança">
                  <button
                    type="button"
                    className={draft.deal === "loan" ? "btn btn-ghost" : "btn btn-primary"}
                    aria-pressed={draft.deal !== "loan"}
                    onClick={() => patchDraft("deal", "transfer")}
                  >
                    Transferência
                  </button>
                  <button
                    type="button"
                    className={draft.deal === "loan" ? "btn btn-primary" : "btn btn-ghost"}
                    aria-pressed={draft.deal === "loan"}
                    disabled={!sheet.hasLoanContract}
                    title={sheet.hasLoanContract ? "Muda o clube do empréstimo e a data de fim" : "Este jogador não tem um contrato de empréstimo na memória"}
                    onClick={() => patchDraft("deal", "loan")}
                  >
                    Empréstimo
                  </button>
                </div>
              ) : null}
              {sheet.hasLoanContract ? (
                <>
                  <label className={`field${draft.loanEnd !== (sheet.loanEnd ?? "") ? " is-dirty-field" : ""}`}>
                    <span>Fim do empréstimo</span>
                    <input
                      data-field="loanEnd"
                      type="date"
                      min="2000-01-01"
                      max="2100-12-31"
                      value={draft.loanEnd}
                      disabled={busy !== ""}
                      onChange={(event) => patchDraft("loanEnd", event.target.value)}
                    />
                  </label>
                  <NumberField
                    fieldKey="loanWeeklyWage"
                    label="Salário no empréstimo"
                    min={0}
                    max={MAX_WAGE}
                    value={draft.loanWeeklyWage}
                    disabled={busy !== ""}
                    dirty={String(draft.loanWeeklyWage) !== String(sheet.loanWeeklyWage ?? "")}
                    onChange={(value) => patchDraft("loanWeeklyWage", value)}
                  />
                  {(sheet.playingTimes ?? []).length > 0 ? (
                    <ChoiceField
                      fieldKey="loanPlayingTime"
                      label="Tempo de jogo no empréstimo"
                      value={draft.loanPlayingTime}
                      options={sheet.playingTimes}
                      dirty={String(draft.loanPlayingTime) !== String(sheet.loanPlayingTime ?? "")}
                      disabled={busy !== ""}
                      onChange={(value) => patchDraft("loanPlayingTime", value)}
                    />
                  ) : null}
                </>
              ) : null}
              <p className="hint contract-hint">
                {!sheet.canEditClub ? "Este jogador não tem time de contrato na memória. " : ""}
                {sheet.hasLoanContract && sheet.contractClubName ? `O contrato continua com ${sheet.contractClubName}. ` : ""}
                {!sheet.hasLoanContract ? "Empréstimo com data só aparece para quem o jogo já emprestou. " : ""}
                {clubMoved && draft.deal !== "loan" ? "Na transferência, o fim do contrato é a duração do novo vínculo. " : ""}
                {clubMoved && draft.deal === "loan" ? "No empréstimo, o clube de origem não muda. A data é o fim do empréstimo. " : ""}
                {!sheet.canEditContract
                  ? "Este jogador não tem contrato na memória. Atributos e habilidade ainda podem ser gravados."
                  : "O salário é o número que o jogo guarda por semana. A moeda na tela do FM depende do save."}
              </p>
            </div>

            <ProfileFields sheet={sheet} draft={draft} busy={busy} onDraft={setDraft} />

            <div className="attr-board">
              {positions ? <PositionPitch fields={positions.fields} draft={draft} onChange={patchField} /> : null}
              {attributeGroups.map((group) => (
                <AttrGroup key={group.name} group={group} draft={draft} onChange={patchField} />
              ))}
            </div>

            <footer className={pending?.error ? "save-bar is-error" : pendingCount ? "save-bar is-dirty" : "save-bar"}>
              <p className="save-status" role="status">
                {pending?.error
                  ? pending.error
                  : pendingCount
                    ? <><strong>{pendingCount}</strong> {pendingCount === 1 ? "alteração" : "alterações"} por gravar</>
                    : "Tudo igual ao que está no jogo"}
              </p>
              <span className="save-keys hint">Ctrl + S grava</span>
              <button
                type="button"
                className="btn btn-ghost"
                onClick={() => setDraft(draftFrom(sheet))}
                disabled={busy !== "" || (!pendingCount && !pending?.error)}
              >
                Desfazer tudo
              </button>
              <button
                type="button"
                className="btn btn-primary"
                onMouseDown={(event) => event.preventDefault()}
                onClick={save}
                disabled={busy !== ""}
              >
                {busy === "save" ? "Gravando…" : "Gravar no jogo"}
              </button>
            </footer>
          </>
        )}
      </section>
    </div>
  );
}

function ClubForm({ sheet, draft, busy, pending, pendingCount, canReturn, onReturn, onReputation, onField, onReset, onSave }) {
  if (!sheet || !draft) {
    return (
      <div className="sheet-empty">
        <p className="kicker">Ficha do clube</p>
        <h2>{busy === "club" ? "Lendo o clube…" : "A ficha não abriu"}</h2>
        <p className="hint">No plantel, Ficha lê saldo, orçamentos e instalações na memória do fm.exe.</p>
      </div>
    );
  }

  const money = sheet.fields.filter((field) => field.group === "Finanças");
  const facilities = groupFields(sheet.fields.filter((field) => field.group !== "Finanças"));
  const reputationDirty = String(draft.reputation) !== String(sheet.reputation);

  return (
    <>
      <header className="player-hero">
        <Crest name={sheet.name} code={sheet.abbreviation} large />
        <div className="hero-id">
          <p className="kicker">UID <span className="mono">{sheet.uid}</span></p>
          <h2>{sheet.name}</h2>
          <p className="hero-club">Reputação do time principal</p>
        </div>
        <label className={reputationDirty ? "field field-money is-dirty-field" : "field field-money"}>
          <span>Reputação</span>
          <input
            data-field="reputation"
            type="number"
            inputMode="numeric"
            min={0}
            max={10000}
            value={draft.reputation}
            disabled={busy !== ""}
            onInput={(event) => onReputation(event.target.value)}
            onChange={(event) => onReputation(event.target.value)}
          />
          <output>{reputationDirty ? `era ${sheet.reputation}` : "0 a 10.000"}</output>
        </label>
      </header>

      {money.length ? (
        <div className="club-money">
          {money.map((field) => {
            const raw = draft.fields[field.id];
            const dirty = String(raw) !== String(field.value);
            const shown = Number(raw);
            return (
              <label key={field.id} className={dirty ? "field field-money is-dirty-field" : "field field-money"}>
                <span>{field.label}</span>
                <input
                  data-field={field.id}
                  type="number"
                  inputMode="numeric"
                  min={field.min}
                  max={field.max}
                  value={raw}
                  disabled={busy !== ""}
                  onInput={(event) => onField(field.id, event.target.value)}
                  onChange={(event) => onField(field.id, event.target.value)}
                />
                <output>
                  {Number.isInteger(shown) ? MONEY.format(shown) : ""}
                  {dirty ? ` · era ${MONEY.format(field.value)}` : ""}
                </output>
              </label>
            );
          })}
          <p className="hint">Saldo e orçamentos são os números que o jogo guarda. O salarial é semanal. A moeda é a do save. Em alguns clubes o bloco só expõe o saldo.</p>
        </div>
      ) : (
        <p className="hint">Este clube não expôs saldo nem orçamento nesta leitura. A reputação do time principal ainda pode ser gravada.</p>
      )}

      {facilities.length ? (
        <div className="attr-board">
          {facilities.map((group) => (
            <AttrGroup key={group.name} group={group} draft={draft} onChange={onField} />
          ))}
        </div>
      ) : null}

      <footer className={pending?.error ? "save-bar is-error" : pendingCount ? "save-bar is-dirty" : "save-bar"}>
        <p className="save-status" role="status">
          {pending?.error
            ? pending.error
            : pendingCount
              ? <><strong>{pendingCount}</strong> {pendingCount === 1 ? "alteração" : "alterações"} por gravar</>
              : "Tudo igual ao que está no jogo"}
        </p>
        <span className="save-keys hint">Ctrl + S grava</span>
        {canReturn ? (
          <button type="button" className="btn btn-ghost" onClick={onReturn} disabled={busy !== ""}>Jogador</button>
        ) : null}
        <button type="button" className="btn btn-ghost" onClick={onReset} disabled={busy !== "" || (!pendingCount && !pending?.error)}>
          Desfazer tudo
        </button>
        <button
          type="button"
          className="btn btn-primary"
          onMouseDown={(event) => event.preventDefault()}
          onClick={onSave}
          disabled={busy !== ""}
        >
          {busy === "save" ? "Gravando…" : "Gravar no jogo"}
        </button>
      </footer>
    </>
  );
}

function SheetEmpty({ hasRoster }) {
  return (
    <div className="sheet-empty">
      <p className="kicker">Ficha do jogador</p>
      <h2>Nenhum jogador em campo</h2>
      <ol className="sheet-steps">
        <li className={hasRoster ? "is-done" : undefined}><span>Abra um save no Football Manager.</span></li>
        <li className={hasRoster ? "is-done" : undefined}><span>Clique em <strong>Ler elenco</strong>.</span></li>
        <li><span>Pesquise o clube ou o jogador e abra a ficha.</span></li>
      </ol>
              <p className="hint">Atributos, posições, contrato, características, pé forte e lesões ficam editáveis aqui. No plantel, Ficha abre saldo, orçamentos e instalações do clube.</p>
    </div>
  );
}

function Crest({ name, code, large = false }) {
  const label = (name ?? "").trim();
  const initials = crestInitials(label, code);
  return (
    <span className={large ? "crest crest-large" : "crest"} style={{ "--crest-hue": hueOf(label) }} aria-hidden="true">
      {initials}
    </span>
  );
}

function BestPositions({ fields, draft }) {
  const best = fields
    .map((field) => ({ field, value: Number(draft.fields[field.id]) }))
    .filter((item) => item.value >= 15 && POSITION_SPOTS[item.field.id])
    .sort((left, right) => right.value - left.value)
    .slice(0, 4);
  if (!best.length) return null;
  return (
    <ul className="hero-tags" aria-label="Melhores posições">
      {best.map(({ field, value }) => (
        <li key={field.id} data-band={band(value, field.max)} title={field.label}>{POSITION_SPOTS[field.id].abbr}</li>
      ))}
    </ul>
  );
}

function AbilityDial({ fieldKey, label, value, original, onChange }) {
  const number = Number(value);
  const dirty = number !== original;
  const ratio = Number.isFinite(number) ? clamp(number / 200) : 0;

  function step(delta) {
    const base = Number.isInteger(number) ? number : original;
    onChange(String(Math.min(200, Math.max(1, base + delta))));
  }

  return (
    <div className={dirty ? "dial is-dirty" : "dial"} data-band={band(number, 200) || undefined} style={{ "--p": ratio }}>
      <label>
        <span className="dial-ring" aria-hidden="true" />
        <input
          data-field={fieldKey}
          type="number"
          inputMode="numeric"
          min={1}
          max={200}
          value={value}
          aria-label={label}
          onInput={(event) => onChange(event.target.value)}
          onChange={(event) => onChange(event.target.value)}
        />
      </label>
      <span className="dial-label">{label}</span>
      <span className="dial-step">
        <button type="button" aria-label={`Diminuir ${label}`} disabled={!Number.isInteger(number) || number <= 1} onClick={() => step(-1)}>−</button>
        <button type="button" aria-label={`Aumentar ${label}`} disabled={!Number.isInteger(number) || number >= 200} onClick={() => step(1)}>+</button>
        {dirty ? (
          <button type="button" className="dial-was" onClick={() => onChange(String(original))} title="Voltar ao valor do jogo">
            era {original}
          </button>
        ) : null}
      </span>
    </div>
  );
}

function PositionPitch({ fields, draft, onChange }) {
  const placed = fields.filter((field) => POSITION_SPOTS[field.id]);
  const loose = fields.filter((field) => !POSITION_SPOTS[field.id]);
  return (
    <section className="attr-card pos-card">
      <header className="attr-head">
        <h3>Posições</h3>
        <span className="hint">20 = posição natural</span>
      </header>
      <div className="pos-pitch">
        <svg className="pos-lines" viewBox="0 0 68 105" preserveAspectRatio="none" aria-hidden="true">
          <rect x="0.5" y="0.5" width="67" height="104" />
          <line x1="0.5" y1="52.5" x2="67.5" y2="52.5" />
          <circle cx="34" cy="52.5" r="9.15" />
          <rect x="13.84" y="0.5" width="40.32" height="16.5" />
          <rect x="24.84" y="0.5" width="18.32" height="5.5" />
          <rect x="13.84" y="88" width="40.32" height="16.5" />
          <rect x="24.84" y="99" width="18.32" height="5.5" />
        </svg>
        {placed.map((field) => {
          const spot = POSITION_SPOTS[field.id];
          const value = Number(draft.fields[field.id]);
          return (
            <label
              key={field.id}
              className={value !== field.value ? "pos-spot is-dirty" : "pos-spot"}
              data-band={band(value, field.max) || "none"}
              style={{ "--x": `${spot.x}%`, "--y": `${spot.y}%` }}
              title={`${field.label} · era ${field.value}`}
            >
              <input
                type="number"
                inputMode="numeric"
                min={field.min}
                max={field.max}
                value={draft.fields[field.id]}
                data-field={field.id}
                aria-label={field.label}
                onInput={(event) => onChange(field.id, event.target.value)}
                onChange={(event) => onChange(field.id, event.target.value)}
              />
              <span>{spot.abbr}</span>
            </label>
          );
        })}
      </div>
      {loose.map((field) => (
        <AttrRow key={field.id} field={field} raw={draft.fields[field.id]} onChange={onChange} />
      ))}
    </section>
  );
}

function AttrGroup({ group, draft, onChange }) {
  const values = group.fields.map((field) => Number(draft.fields[field.id])).filter(Number.isFinite);
  const average = values.length ? values.reduce((sum, value) => sum + value, 0) / values.length : null;
  return (
    <section className="attr-card">
      <header className="attr-head">
        <h3>{group.name}</h3>
        {average != null ? <span className="attr-avg">média <strong className="mono">{AVERAGE.format(average)}</strong></span> : null}
      </header>
      <div className="attr-rows">
        {group.fields.map((field) => (
          <AttrRow key={field.id} field={field} raw={draft.fields[field.id]} onChange={onChange} />
        ))}
      </div>
    </section>
  );
}

function AttrRow({ field, raw, onChange }) {
  const value = Number(raw);
  const dirty = value !== field.value;
  const span = field.max - field.min || 1;
  const fill = Number.isFinite(value) ? clamp((value - field.min) / span) : 0;
  const was = clamp((field.value - field.min) / span);

  function pick(event) {
    const box = event.currentTarget.getBoundingClientRect();
    const ratio = clamp((event.clientX - box.left) / box.width);
    const next = String(Math.round(field.min + ratio * span));
    if (next !== raw) onChange(field.id, next);
  }

  return (
    <div className={dirty ? "attr-row is-dirty" : "attr-row"} data-band={band(value, field.max) || "none"}>
      {dirty ? (
        <button type="button" className="attr-name" onClick={() => onChange(field.id, String(field.value))} title={`Voltar para ${field.value}`}>
          {field.label}
          <span className="attr-was mono">{field.value}</span>
        </button>
      ) : (
        <span className="attr-name">{field.label}</span>
      )}
      <span
        className="attr-track"
        aria-hidden="true"
        onPointerDown={(event) => {
          event.preventDefault();
          event.currentTarget.setPointerCapture(event.pointerId);
          pick(event);
        }}
        onPointerMove={(event) => {
          if (event.currentTarget.hasPointerCapture(event.pointerId)) pick(event);
        }}
      >
        <span className="attr-fill" style={{ width: `${fill * 100}%` }} />
        {dirty ? <span className="attr-mark" style={{ left: `${was * 100}%` }} /> : null}
      </span>
      <input
        type="number"
        inputMode="numeric"
        min={field.min}
        max={field.max}
        value={raw}
        data-field={field.id}
        aria-label={field.label}
        onInput={(event) => onChange(field.id, event.target.value)}
        onChange={(event) => onChange(field.id, event.target.value)}
      />
    </div>
  );
}

function ProfileFields({ sheet, draft, busy, onDraft }) {
  const feet = sheet.preferredFeet ?? [];
  const times = sheet.playingTimes ?? [];
  const types = sheet.contractTypes ?? [];
  const catalog = sheet.traitCatalog ?? [];
  const injuries = sheet.injuries ?? [];
  const owned = new Set((sheet.traits ?? []).map((trait) => trait.id));
  const selected = new Set(draft.traitIds ?? []);

  function setTrait(id, on) {
    onDraft((current) => {
      if (!current) return current;
      const next = new Set(current.traitIds ?? []);
      if (on) next.add(id);
      else next.delete(id);
      return { ...current, traitIds: [...next] };
    });
  }

  return (
    <div className="profile-stack">
      {times.length > 0 || types.length > 0 || sheet.canEditSquadNumber || feet.length > 0 ? (
        <div className="profile-grid">
          {times.length > 0 ? (
            <ChoiceField
              fieldKey="playingTime"
              label="Tempo de jogo acordado"
              value={draft.playingTime}
              options={times}
              dirty={String(draft.playingTime) !== String(sheet.playingTime ?? "")}
              disabled={busy !== ""}
              onChange={(value) => onDraft((current) => current && ({ ...current, playingTime: value }))}
            />
          ) : null}
          {types.length > 0 ? (
            <ChoiceField
              fieldKey="contractType"
              label="Tipo de contrato"
              value={draft.contractType}
              options={types}
              dirty={String(draft.contractType) !== String(sheet.contractType ?? "")}
              disabled={busy !== ""}
              onChange={(value) => onDraft((current) => current && ({ ...current, contractType: value }))}
            />
          ) : null}
          {sheet.canEditSquadNumber ? (
            <NumberField
              fieldKey="squadNumber"
              label="Número da camisa"
              min={0}
              max={99}
              value={draft.squadNumber}
              dirty={String(draft.squadNumber) !== String(sheet.squadNumber ?? "")}
              disabled={busy !== ""}
              onChange={(value) => onDraft((current) => current && ({ ...current, squadNumber: value }))}
            />
          ) : null}
          {feet.length > 0 ? (
            <ChoiceField
              fieldKey="preferredFoot"
              label="Pé forte"
              value={draft.preferredFoot}
              options={feet}
              dirty={String(draft.preferredFoot) !== String(sheet.preferredFoot ?? "")}
              disabled={busy !== ""}
              onChange={(value) => onDraft((current) => current && ({ ...current, preferredFoot: value }))}
            />
          ) : null}
        </div>
      ) : null}
      {times.length === 0 ? <p className="hint">O tempo de jogo acordado não validou nesta build do FM.</p> : null}
      {feet.length === 0 ? <p className="hint">O pé forte não validou nesta build do FM.</p> : null}
      <section className="attr-card">
        <header className="attr-head">
          <h3>Características</h3>
        </header>
        {catalog.length === 0 ? <p className="hint">As características não validaram nesta build do FM.</p> : (
          <div className="trait-list">
            {catalog.map((trait) => {
              const on = selected.has(trait.id);
              const dirty = on !== owned.has(trait.id);
              return (
                <label key={trait.id} className={`trait${on ? " is-on" : ""}${dirty ? " is-dirty" : ""}`}>
                  <input
                    type="checkbox"
                    data-trait={trait.id}
                    checked={on}
                    disabled={busy !== ""}
                    onChange={(event) => setTrait(trait.id, event.target.checked)}
                  />
                  {trait.label}
                </label>
              );
            })}
          </div>
        )}
        {!sheet.canAddTraits && catalog.length > 0 ? <p className="hint">Dá para tirar características deste jogador. Incluir uma nova não validou nesta lista.</p> : null}
      </section>
      <section className="attr-card">
        <header className="attr-head">
          <h3>Lesões</h3>
        </header>
        {injuries.length === 0 ? <p className="hint">Sem lesão na memória.</p> : (
          <div className="injury-list">
            {injuries.map((injury) => (
              <p key={`${injury.label}-${injury.started}`} className={draft.clearInjuries ? "injury is-dirty" : "injury"}>
                <strong>{injury.label}</strong>
                {injury.started ? <span>{injury.started}</span> : null}
              </p>
            ))}
            <label className={draft.clearInjuries ? "trait is-on is-dirty" : "trait"}>
              <input
                type="checkbox"
                data-field="clearInjuries"
                checked={Boolean(draft.clearInjuries)}
                disabled={busy !== ""}
                onChange={(event) => onDraft((current) => current && ({ ...current, clearInjuries: event.target.checked }))}
              />
              Remover lesões
            </label>
          </div>
        )}
      </section>
    </div>
  );
}

function ChoiceField({ fieldKey, label, value, options, dirty, disabled, onChange }) {
  return (
    <label className={dirty ? "field is-dirty-field" : "field"}>
      <span>{label}</span>
      <select
        data-field={fieldKey}
        value={value ?? ""}
        disabled={disabled}
        onChange={(event) => onChange(event.target.value)}
      >
        {options.map((option) => (
          <option key={option.value} value={option.value}>{option.label}</option>
        ))}
      </select>
    </label>
  );
}

function NumberField({ fieldKey, label, min, max, value, dirty, disabled, onChange }) {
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
        value={value}
        onInput={(event) => onChange(event.target.value)}
        onChange={(event) => onChange(event.target.value)}
      />
    </label>
  );
}

function orderGroups(groups, playsInGoal) {
  const order = playsInGoal ? KEEPER_ORDER : GROUP_ORDER;
  const rank = (name) => {
    const index = order.indexOf(name);
    return index === -1 ? order.length : index;
  };
  return [...groups].sort((left, right) => rank(left.name) - rank(right.name));
}

function countChanges(body) {
  return Object.keys(body.fields ?? {}).length + Object.keys(body).filter((key) => key !== "fields").length;
}

function crestInitials(name, code) {
  const short = (code ?? "").trim();
  if (short && short.length <= 4) return short.toUpperCase();
  const words = name.split(/\s+/).filter((word) => word.length > 2 || /^[A-Z]/.test(word));
  if (!words.length) return "—";
  return words.slice(0, 3).map((word) => word[0]).join("").toUpperCase();
}

function hueOf(text) {
  let hash = 0;
  for (const char of text) hash = (hash * 31 + char.codePointAt(0)) % 360;
  return hash;
}

function clamp(value) {
  return Math.min(1, Math.max(0, value));
}

function readDraftFromDom(sheet, draft) {
  if (!sheet) return draft;
  const root = document.querySelector('[aria-label="Ficha"]');
  if (!root) return draft;
  const next = { ...draft, fields: { ...draft.fields } };
  for (const input of root.querySelectorAll("[data-field]")) {
    const key = input.getAttribute("data-field");
    if (!key) continue;
    if (key === "clearInjuries")
      next.clearInjuries = input.checked;
    else if (key === "currentAbility" || key === "potentialAbility" || key === "weeklyWage" || key === "contractEnd" || key === "preferredFoot" || key === "playingTime" || key === "squadNumber" || key === "contractType" || key === "loanEnd" || key === "loanWeeklyWage" || key === "loanPlayingTime")
      next[key] = input.value;
    else if (Object.prototype.hasOwnProperty.call(next.fields, key))
      next.fields[key] = input.value;
  }
  const traits = [...root.querySelectorAll("input[data-trait]")];
  if (traits.length)
    next.traitIds = traits.filter((input) => input.checked).map((input) => input.getAttribute("data-trait"));
  return next;
}

function clubDraftFrom(sheet) {
  return {
    reputation: String(sheet.reputation),
    fields: Object.fromEntries(sheet.fields.map((field) => [field.id, String(field.value)]))
  };
}

function readClubDraftFromDom(sheet, draft) {
  if (!sheet) return draft;
  const root = document.querySelector('[aria-label="Ficha do clube"]');
  if (!root) return draft;
  const next = { ...draft, fields: { ...draft.fields } };
  for (const input of root.querySelectorAll("[data-field]")) {
    const key = input.getAttribute("data-field");
    if (!key) continue;
    if (key === "reputation") next.reputation = input.value;
    else if (Object.prototype.hasOwnProperty.call(next.fields, key)) next.fields[key] = input.value;
  }
  return next;
}

function clubChanges(sheet, draft) {
  const body = {};
  const fields = {};
  const reputation = Number(draft.reputation);
  if (!Number.isInteger(reputation) || reputation < 0 || reputation > 10000)
    return { error: "Reputação fica entre 0 e 10.000.", dirty: false, body };
  if (reputation !== sheet.reputation) body.reputation = reputation;
  for (const field of sheet.fields) {
    const raw = draft.fields[field.id];
    if (raw === "" || raw == null) return { error: `Informe ${field.label}.`, dirty: false, body };
    const value = Number(raw);
    if (!Number.isInteger(value) || value < field.min || value > field.max)
      return { error: `${field.label} fica entre ${MONEY.format(field.min)} e ${MONEY.format(field.max)}.`, dirty: false, body };
    if (value !== field.value) fields[field.id] = value;
  }
  if (Object.keys(fields).length) body.fields = fields;
  return { error: "", dirty: body.reputation != null || Boolean(body.fields), body };
}

function draftFrom(sheet) {
  return {
    currentAbility: String(sheet.currentAbility),
    potentialAbility: String(sheet.potentialAbility),
    weeklyWage: sheet.weeklyWage == null ? "" : String(sheet.weeklyWage),
    contractEnd: sheet.contractEnd ?? "",
    clubUid: sheet.clubUid == null ? "" : String(sheet.clubUid),
    teamUid: sheet.teamUid == null ? "" : String(sheet.teamUid),
    preferredFoot: sheet.preferredFoot == null ? "" : String(sheet.preferredFoot),
    playingTime: sheet.playingTime == null ? "" : String(sheet.playingTime),
    squadNumber: sheet.squadNumber == null ? "" : String(sheet.squadNumber),
    contractType: sheet.contractType == null ? "" : String(sheet.contractType),
    clearInjuries: false,
    traitIds: (sheet.traits ?? []).map((trait) => trait.id),
    deal: "transfer",
    loanEnd: sheet.loanEnd ?? "",
    loanWeeklyWage: sheet.loanWeeklyWage == null ? "" : String(sheet.loanWeeklyWage),
    loanPlayingTime: sheet.loanPlayingTime == null ? "" : String(sheet.loanPlayingTime),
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
      body.deal = draft.deal === "loan" ? "loan" : "transfer";
      if (body.deal === "loan" && !sheet.hasLoanContract)
        return { error: "Este jogador não tem um contrato de empréstimo na memória. Use transferência para mudar o contrato.", dirty: false, body };
    }
  }

  if (sheet.hasLoanContract) {
    if (body.deal === "loan") {
      if (!draft.loanEnd)
        return { error: "Informe até quando o empréstimo dura.", dirty: false, body };
      body.loanEnd = draft.loanEnd;
    } else if (draft.loanEnd && draft.loanEnd !== (sheet.loanEnd ?? "")) {
      body.loanEnd = draft.loanEnd;
    }
    if (draft.loanWeeklyWage !== "" && draft.loanWeeklyWage != null) {
      const loanWage = Number(draft.loanWeeklyWage);
      if (!Number.isInteger(loanWage) || loanWage < 0 || loanWage > MAX_WAGE)
        return { error: "O salário no empréstimo fica entre 0 e 50.000.000.", dirty: false, body };
      if (loanWage !== sheet.loanWeeklyWage)
        body.loanWeeklyWage = loanWage;
    }
    const loanTimes = sheet.playingTimes ?? [];
    if (loanTimes.length && draft.loanPlayingTime !== "" && Number(draft.loanPlayingTime) !== sheet.loanPlayingTime) {
      const loanPlayingTime = Number(draft.loanPlayingTime);
      if (!loanTimes.some((option) => option.value === loanPlayingTime))
        return { error: "Escolha o tempo de jogo do empréstimo.", dirty: false, body };
      body.loanPlayingTime = loanPlayingTime;
    }
  }

  const feet = sheet.preferredFeet ?? [];
  if (feet.length && draft.preferredFoot !== "" && Number(draft.preferredFoot) !== sheet.preferredFoot) {
    const foot = Number(draft.preferredFoot);
    if (!feet.some((option) => option.value === foot))
      return { error: "Escolha o pé forte.", dirty: false, body };
    body.preferredFoot = foot;
  }

  const times = sheet.playingTimes ?? [];
  if (times.length && draft.playingTime !== "" && Number(draft.playingTime) !== sheet.playingTime) {
    const playingTime = Number(draft.playingTime);
    if (!times.some((option) => option.value === playingTime))
      return { error: "Escolha o tempo de jogo acordado.", dirty: false, body };
    body.playingTime = playingTime;
  }

  const types = sheet.contractTypes ?? [];
  if (types.length && draft.contractType !== "" && Number(draft.contractType) !== sheet.contractType) {
    const contractType = Number(draft.contractType);
    if (!types.some((option) => option.value === contractType))
      return { error: "Escolha o tipo de contrato.", dirty: false, body };
    body.contractType = contractType;
  }

  if (sheet.canEditSquadNumber) {
    if (draft.squadNumber === "")
      return { error: "Informe o número da camisa.", dirty: false, body };
    const squadNumber = Number(draft.squadNumber);
    if (!Number.isInteger(squadNumber) || squadNumber < 0 || squadNumber > 99)
      return { error: "O número da camisa fica entre 0 e 99.", dirty: false, body };
    if (squadNumber !== sheet.squadNumber)
      body.squadNumber = squadNumber;
  }

  if ((sheet.traitCatalog ?? []).length && !sameIds(draft.traitIds ?? [], (sheet.traits ?? []).map((trait) => trait.id)))
    body.traitIds = draft.traitIds ?? [];
  if (sheet.canClearInjuries && draft.clearInjuries)
    body.clearInjuries = true;

  return { error: "", dirty: Object.keys(body).length > 0, body };
}

function sameIds(left, right) {
  if (left.length !== right.length)
    return false;
  const known = new Set(right);
  return left.every((id) => known.has(id));
}

function clubLabel(byStem, draft, sheet) {
  const squad = findSquad(byStem, draft.teamUid);
  if (squad && String(draft.teamUid) !== String(sheet.teamUid ?? "")) {
    const move = draft.deal === "loan" ? "Empréstimo para" : "Transferência para";
    return `${move} ${squad.clubName} · ${squad.label}`;
  }
  if (sheet.hasLoanContract && sheet.contractClubName)
    return `Empréstimo em ${sheet.loanClubName || sheet.clubName} · contrato com ${sheet.contractClubName}`;
  if (squad) return `Contrato em ${squad.clubName} · ${squad.label}`;
  if (sheet.clubName && sheet.squadLabel) return `Contrato em ${sheet.clubName} · ${sheet.squadLabel}`;
  return sheet.clubName ? `Contrato em ${sheet.clubName}` : "Sem clube na memória";
}

function sheetPlaceholder(sheet) {
  if (sheet.clubName && sheet.squadLabel) return `${sheet.clubName} · ${sheet.squadLabel}`;
  return sheet.clubName || "Buscar clube";
}

function PlayerList({ players, sheet, busy, empty, idle, onOpen }) {
  return (
    <ul className="roster-scroll">
      {empty ? <li className="roster-note">{empty}</li> : null}
      {idle ? <li className="roster-note">{idle}</li> : null}
      {players.map((player) => (
        <li key={player.uid}>
          <button
            type="button"
            className="roster-hit player-hit"
            aria-current={sheet?.uid === player.uid ? "true" : undefined}
            onClick={() => onOpen(player.uid)}
            disabled={busy !== ""}
            style={{ "--ca": clamp(player.currentAbility / 200), "--pa": clamp(player.potentialAbility / 200) }}
            data-band={band(player.currentAbility, 200) || undefined}
          >
            <strong>{player.name}</strong>
            <span className="mono">{player.currentAbility}<i>/</i>{player.potentialAbility}</span>
            <span className="ability-bar" aria-hidden="true" />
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
