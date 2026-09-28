# 07 — Regras de negócio

Não reescreve as regras: localiza-as. Regras do **plano** que não existem no código estão no fim, marcadas como NÃO IMPLEMENTADAS.

---

## R1 — Conversão Unique ID FM (Fermat)

| Campo | Valor |
|---|---|
| Regra | `LongId = ShortId * 4_294_967_297`. `FromLong` exige múltiplo exato. `FromRaw` trata valor ≥ fator e divisível como long, senão short. Short/long negativos lançam. |
| Localização | `src/FmMarketUpdater.Core/Domain/FmId.cs` |
| Componente | Domain |
| Método | `FromShort` L11, `FromLong` L18, `FromRaw` L27, `TryFromRaw` L34 |
| Entradas | `long` |
| Dependências | Nenhuma |
| Dados | Constante `FermatFactor` |
| Efeitos | Exceções; IDs usados no XML (`large` / `DBID`) |
| Confiança | CONFIRMADA |

---

## R2 — Constantes do XML PGE (DB 2620 / branch fm26)

| Campo | Valor |
|---|---|
| Regra | `PersonTableType=1`, `ClubPropertyId=1348695145`, `XmlVersion=3733`, `RuleGroupVersion=1639`, `orvs/svvs=2620`, `EditorBranch=fm26-rel-prod` |
| Localização | `Domain/FmEditorConstants.cs` L7–16; emitidas em `EditorXmlExporter.cs` L32–57 |
| Componente | Domain + FmXml |
| Método | `ExportClubChanges` |
| Entradas | Nenhuma (constantes) |
| Dependências | Comentário: PGE XML 2620 e FMME `person.yaml` |
| Efeitos | Schema do XML gerado |
| Confiança | CONFIRMADA no código; alinhamento com o jogo é INFERIDA (NOTICE e plano pedem validar contra 2620) |

---

## R3 — Não exportar mudança para o mesmo clube

| Campo | Valor |
|---|---|
| Regra | Se `FromClub.ShortId == ToClub.ShortId`, o exporter lança `InvalidOperationException`. O serviço de export **não adiciona** `ClubChange` nesse caso. |
| Localização | `TransferExportService.cs` L62–63; `EditorXmlExporter.cs` L28–29 |
| Componente | Application + FmXml |
| Método | `BuildAsync`; `ExportClubChanges` |
| Entradas | IDs de clube |
| Efeitos | Linha omitida **ou** 400 se XML direto com from=to (middleware) |
| Confiança | CONFIRMADA |

---

## R4 — Export só com identidade + dois clubes resolvidos

| Campo | Valor |
|---|---|
| Regra | `ClubChange` no XML só se o match está **Confirmed**, tem UID FM, clubes resolvidos e origem ≠ destino. Sem confirmar → não exporta. |
| Localização | `ChangeSetValidator` + `TransferExportService.Export` |
| Componente | `TransferExportService` |
| Método | `BuildAsync` |
| Entradas | `ExternalTransfer`, catálogo, SQLite |
| Dependências | `IClubCatalog`, `IPlayerIdentityStore`, `MatchScorer` |
| Efeitos | `xml` null se `changes.Count == 0` |
| Confiança | CONFIRMADA |

---

## R5 — Matching efetivo no export (identidade conhecida)

| Campo | Valor |
|---|---|
| Regra | Com identidade: score = `ExternalIdWeight` (100), status = **sempre** `ReviewRequired` até Confirmar. Sem identidade: `ScorePlayer` (nascimento, nome, nação, clube) no bloco; abaixo de `MinReviewScore` → `NoMatch`. Nunca `Confirmed` automático. |
| Localização | `MatchScorer.ScoreKnownIdentity` / `ScorePlayer` / `Select`; `PlayerMatchService` |
| Componente | `MatchScorer` + `PlayerMatchService` |
| Entradas | `ExternalPlayer`, `FmPlayer` / `PlayerIdentity` |
| Efeitos | `player_matches`; XML só após `POST /matches/confirm` |
| Confiança | CONFIRMADA |

`willExport` na API é `x.Change is not null`, o que só acontece para linhas que passaram no `ChangeSetValidator` (Confirmed + clubes).

---

## R6 — Scoring por catálogo FM

| Campo | Valor |
|---|---|
| Regra | Nascimento +40; nome exacto +30; apelido +20; nacionalidade +10; clube +15. Review se `score >= MinReviewScore` (50). Empate próximo (`CloseCandidateDelta` 8) fica em REVIEW com fator `tie`. `Confirmed`/`Rejected` só via endpoints de decisão. |
| Localização | `MatchScorer.ScorePlayer` / `Select`; pesos em `Matching` options |
| Componente | `MatchScorer` |
| Chamadores de produção | `PlayerMatchService` |
| Confiança | CONFIRMADA |

---

## R7 — Normalização de nomes

| Campo | Valor |
|---|---|
| Regra | Trim, NFD, remove marcas, lowercase, remove `(women)`/`(men)`/`(w)`, colapsa não-alfanuméricos em espaço. |
| Localização | `NameNormalizer.cs` L8–47 |
| Componente | Application |
| Método | `Normalize`; `Tokens` L49 |
| Usado por | `JsonNameMapCatalog`, `Program` `/clubs` `/nations`, `MatchScorer.ScoreNames` |
| Efeitos | Chaves de índice e busca |
| Confiança | CONFIRMADA |

---

## R8 — Resolução de clube (men/women + fuzzy)

| Campo | Valor |
|---|---|
| Regra | Sem “women”/“(w)” no pedido, tenta variante men. Com women, tenta women. Depois exact. Depois melhor overlap de tokens; aceita se `score >= 20`. Colisão de chave normalizada: substitui women por men. |
| Localização | `JsonNameMapCatalog.cs` L45–93, L98–108 |
| Componente | Mapping |
| Método | `Resolve`, `AddNameIndex` |
| Dados | `club.json` (e nation/competition se usados) |
| Efeitos | `fromFm`/`toFm` no export; falha de resolve impede XML dessa linha (R4) |
| Confiança | CONFIRMADA |

---

## R9 — Lista vazia de changes no exporter

| Campo | Valor |
|---|---|
| Regra | `ExportClubChanges` lança se `changes.Count == 0`. O serviço evita isso passando `xml = null` em vez de chamar o exporter. |
| Localização | `EditorXmlExporter.cs` L17–18 vs `TransferExportService.cs` L72 |
| Confiança | CONFIRMADA |

---

## R10 — Cada provider exige a sua config

| Campo | Valor |
|---|---|
| Regra | Sem chave/token (ou Transfermarkt `Enabled=false`) → `IsConfigured=false`. `Resolve` lança `MissingConfigMessage`. Middleware → HTTP 400. |
| Localização | cada provider `EnsureConfigured`; `FootballDataRouter.Resolve` |
| Confiança | CONFIRMADA |

---

## R11 — Resiliência HTTP

| Campo | Valor |
|---|---|
| Regra | `ResilientHttp`: 3 tentativas; 429 espera Retry-After ou backoff 2^(n+1)s; 5xx 400ms×tentativa; timeout 30s. Gates: API-Football 3, Sportmonks 2, iSports 1, Transfermarkt 1. Sportmonks transfers capados a `MaxTransferPages`. iSports dump `/transfer` cacheado `TransferCacheMinutes` (mín. 5). |
| Localização | `Infrastructure/Http/ResilientHttp.cs`; options de cada provider |
| Confiança | CONFIRMADA |

---

## R12 — playerId tem prioridade sobre teamId na API de sync

| Campo | Valor |
|---|---|
| Regra | No pipeline antigo, `PlayerId` ganha a `TeamId`. A SPA não chama `/sync/transfers`. |
| Localização | `MatchEndpoints` / `PlayerMatchService` |
| Confiança | CONFIRMADA na API; a UI descrita na versão anterior deste item já não existe |

---

## R14 — Identidade é por fonte

| Campo | Valor |
|---|---|
| Regra | PK `(Source, ExternalPlayerId)`. Binder: sem `source` assume `api-football`; `apiFootballPlayerId` preenche o id externo. |
| Localização | `PlayerIdentityBinder`, `SqliteStore` |
| Confiança | CONFIRMADA |

---

## R13 — Género no catálogo

| Campo | Valor |
|---|---|
| Regra | `(women)` / `(men)` no nome JSON → `GenderTag`. Strip para segundo índice. |
| Localização | `JsonNameMapCatalog` `ExtractGender` L137, `StripGender` L129 |
| Confiança | CONFIRMADA |

---

## R15 — Janela publicada

| Campo | Valor |
|---|---|
| Regra | Período com `from <= to` e no máximo `TransferDateWindow.MaxSpanDays` (365). Mudar as datas apaga retoma e rascunho. `Fetch` pagina a Bzzoiro e grava `resume` se falhar. `Save` copia o rascunho para `published`. A Revisão só lê `published`. |
| Localização | `PublishedWindowService`, `TransferPortrait.EnsurePeriod` |
| Confiança | CONFIRMADA |

---

## R16 — O que a Revisão manda para o XML

| Campo | Valor |
|---|---|
| Regra | Entra na faixa `xml` se houver nome de jogador, clube de origem que não seja vago, e destino que não seja vago ou que seja rescisão (`No team`, `Without Club`, `sem clube`, `livre`). O resto fica `incomplete` com `sem-jogador`, `sem-origem`, `sem-destino` ou `sem-clubes`. Não exige UID nem Confirmar. |
| Localização | `ReviewArchive.GoesToXml` / `MissingReason` |
| Efeitos | `POST /reviews/{id}/xml` lê só a faixa `xml`. `POST /database/map` com `reviewId` lê as duas faixas. |
| Confiança | CONFIRMADA |

---

## R17 — Tectos de 5

| Campo | Valor |
|---|---|
| Regra | No máximo 5 revisões e 5 cópias da database. A sexta gravação lança e pede para apagar uma. |
| Localização | `ReviewArchive.MaxSaved`, `SavedDatabaseArchive.MaxSaved` |
| Confiança | CONFIRMADA |

---

## R18 — Quem escreve no fm.exe

| Campo | Valor |
|---|---|
| Regra | Extração e mapeamento abrem o processo só para leitura (`0x1410`). `PUT /editor/players/{uid}` escreve a ficha via `WriteProcessMemory`. Não grava `.dat`. |
| Localização | `FmLiveDatabaseReader`, `FmLiveEditor` |
| Confiança | CONFIRMADA |

---

## Regras do plano **não** presentes no código

| Plano | Código |
|---|---|
| Nada se aplica sem Confirmar na UI | A SPA exporta pela R16 + cruzamento de nome. Confirmar continua na API (R4) e a UI não o usa |
| Matching nascimento + nação + clube | `ScoreNames` morto; `BirthDate` parseado na API mas não usado no export |
| Cache / TTL / lastSync por clube | SQLite `http_cache` + `sync_cursors`; iSports dump em memória |
| Validar jogador no catálogo FM importado | Catálogo `fm_players` (JSON via API); import XML PGE ainda ausente |
| Logs `SYNC_STARTED` / `PLAYER_MATCHED` | `AppLog` + ILogger |
| Import XML PGE | Ausente; `POST /catalog/players` |

Conflito: documentação de planeamento **não** descreve o comportamento atual. Prioridade: código.
