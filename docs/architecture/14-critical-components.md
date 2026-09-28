# 14 — Componentes críticos e acoplamento

Escala: BAIXO | MÉDIO | ALTO | CRÍTICO.

---

## JsonNameMapCatalog + club.json

| Campo | Valor |
|---|---|
| Responsabilidade | Índice nome FM ↔ Unique ID |
| Chamado por | DI startup; `/health`; `/clubs`; `/nations` (outra instância); `TransferExportService` |
| Depende de | `NameNormalizer`, `FmId`, ficheiros JSON |
| Módulos afetados | Api, Application export, Tests |
| Banco afetado | Nenhum SQL; JSON crítico |
| Integrações | FMME mapping |
| Acoplamento | **CRÍTICO** |
| Risco | Startup carrega ~90k clubes; resolve fuzzy pode escolher clube errado; IDs podem não ser 2620 |

---

## PublishedWindowService + ReviewArchive + DatabaseMapJoiner

| Campo | Valor |
|---|---|
| Responsabilidade | Publicar a janela Bzzoiro, separar a faixa do XML e cruzar o nome com a cópia do jogo |
| Chamado por | `/window/*`, `/reviews/*`, `/database/map` |
| Acoplamento | **ALTO** |
| Risco | É o fluxo da SPA. A faixa `xml` e a revisão inteira não são a mesma lista |

---

## FmLiveEditor

| Campo | Valor |
|---|---|
| Responsabilidade | Ler e gravar a ficha na memória do `fm.exe` |
| Chamado por | `GET/PUT /editor/players/{uid}` |
| Acoplamento | **ALTO** |
| Risco | Único `WriteProcessMemory` do produto. Offset errado corrompe o save em memória |

---

## TransferExportService

| Campo | Valor |
|---|---|
| Responsabilidade | Exporta matches **Confirmed** para XML |
| Chamado por | `POST /export/confirmed`, `/export/from-transfers` — a SPA não chama |
| Depende de | `IPlayerMatchService`, `IPlayerMatchStore`, `IChangeSetValidator`, `IEditorXmlExporter` |
| Acoplamento | **ALTO** |
| Risco | Continua na API ao lado do fluxo novo. Não é o XML da aba Gerar XML |

---

## PlayerMatchService

| Campo | Valor |
|---|---|
| Responsabilidade | Sync, scoring, bind/confirm/reject |
| Chamado por | `/sync/transfers`, `/matches/*` |
| Depende de | router, clubes, identidades, `fm_players`, matches, scorer |
| Acoplamento | **ALTO** |
| Risco | Sem catálogo FM os candidatos só existem via identidade/UID manual |

---

## FootballDataRouter + providers

| Campo | Valor |
|---|---|
| Responsabilidade | Escolher fonte; 5 adapters de mercado (só free/trial) |
| Chamado por | `/providers`, `/teams`, `/players`, `/transfers`, `TransferExportService` |
| Acoplamento | **ALTO** |
| Risco | Quota; Sportmonks 2 ligas; iSports sem free permanente; Transfermarkt não oficial |

---

## ApiFootballProvider

| Campo | Valor |
|---|---|
| Responsabilidade | Fonte API-Football |
| Acoplamento | **ALTO** (uma das quatro) |

---

## NameNormalizer

| Campo | Valor |
|---|---|
| Responsabilidade | Canonicalizar nomes |
| Chamado por | Catalog, Program search, ScoreNames |
| Acoplamento | **ALTO** |
| Risco | Mudar tokens parte índices e resolve de clubes (City, PSG, etc.) |

---

## FmId

| Campo | Valor |
|---|---|
| Responsabilidade | short ↔ long |
| Chamado por | Catalog, export XML, `/export/xml`, testes |
| Acoplamento | **ALTO** |
| Risco | XML rejeitado pelo PGE se o fator estiver errado |

---

## EditorXmlExporter + FmEditorConstants

| Campo | Valor |
|---|---|
| Responsabilidade | Write-path oficial do produto |
| Chamado por | `/export/xml`, `TransferExportService` |
| Acoplamento | **ALTO** |
| Risco | Kill-switch do plano: XML não aceite → produto para; `Random` impede diffs estáveis |

---

## SqlitePlayerIdentityStore

| Campo | Valor |
|---|---|
| Responsabilidade | Única memória de “este jogador API é este UID FM” |
| Chamado por | `/identities`, export |
| Banco | `player_identities` |
| Acoplamento | **ALTO** |
| Risco | Sem unique em FM id; perda do `app.db` = precisa re-vincular todos |

---

## Program.cs (host)

| Campo | Valor |
|---|---|
| Responsabilidade | Todas as rotas |
| Acoplamento | **ALTO** (god file do host) |
| Risco | Regras de busca misturadas com HTTP |

---

## App.jsx

| Campo | Valor |
|---|---|
| Responsabilidade | Única UI |
| Acoplamento | **MÉDIO** (GET `/providers` + 2 POSTs) |
| Risco | teamId default `50` (City); sem confirmação de changeset |

---

## MatchScorer

| Campo | Valor |
|---|---|
| Acoplamento | **MÉDIO** |
| Motivo | Singleton injetado no export, mas só `ScoreKnownIdentity`; `ScoreNames` morto |
| Risco | Agentes podem “ativar” matching automático sem perceber que a UI não confirma |

---

## ICompetitionCatalog

| Campo | Valor |
|---|---|
| Acoplamento | **BAIXO** |
| Motivo | Carregado (~1825 nomes e ids) e nunca lido. Sem país, tipo ou gênero |
| Risco | Custo de startup sem benefício. O nome `Premier League` desse JSON é a liga de Gana nesta database |

---

## Utilitários / globais

- `Random.Shared` no XML.
- `AppContext.BaseDirectory` para mapping.
- Três singletons de catálogo = dependência global de memória.

Não há static service locator além do startup. `NameNormalizer` e `FmId` são static/value — pontos de alto impacto.
