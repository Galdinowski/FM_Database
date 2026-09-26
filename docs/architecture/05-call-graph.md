# 05 — Call graph

Camadas reais (não impostas):

```text
Entrada (browser / Swagger / .http)
  ↓
Minimal API (Program.cs)
  ↓
Serviço de aplicação ou adapter direto
  ↓
Router de fontes → HTTP externo / JSON em RAM / SQLite
```

Não há controllers MVC, MediatR, jobs, workers, filas, webhooks inbound, nem ecrãs além de `App.jsx`.

---

## Entry points

| Entrada | Ficheiro | Confiança |
|---|---|---|
| API process | `src/FmMarketUpdater.Api/Program.cs` | CONFIRMADA |
| React | `frontend/src/main.jsx` | CONFIRMADA |
| Testes | `CatalogAndXmlTests.cs`, `ProviderParserTests.cs` | CONFIRMADA |

Startup: `AddFmMarketUpdater` → `PlayerIdentitySchema.Ensure` (EnsureCreated + migração PK) → Swagger/CORS → Map*.

`AddFmMarketUpdater`: catálogos JSON, Options das 4 fontes, SQLite, HttpClient tipado por provider, `IFootballDataProvider`×4, `FootballDataRouter`.

---

## Endpoints HTTP

| Método | Path | Deps |
|---|---|---|
| GET | `/health` | catalogs + router |
| GET | `/providers` | router |
| GET | `/clubs` | IClubCatalog |
| GET | `/nations` | INationCatalog |
| GET | `/teams` | router → SearchTeamsAsync |
| GET | `/players` | router |
| GET | `/transfers` | router |
| GET / POST / DELETE | `/identities` | store; POST usa `PlayerIdentityBinder` |
| GET | `/matches` | IPlayerMatchStore |
| POST | `/sync/transfers` | IPlayerMatchService |
| POST | `/matches/bind` · `/confirm` · `/reject` | IPlayerMatchService |
| GET / POST | `/catalog/players` | IFmPlayerCatalog |
| GET | `/paths` · `/metrics` | locator + IAppMetrics |
| POST | `/export/xml` | IEditorXmlExporter |
| POST | `/export/confirmed` | ITransferExportService (só Confirmed) |
| POST | `/export/from-transfers` | sync + export; XML só confirmados |
| POST | `/database/map` | `IDatabaseMapService` → leitura de `fm.exe` + transferências recentes + XML |

---

## Fluxo A0 — Mapear database

```text
DatabasePage
  → POST /database/map { source }
      → DatabaseMapService.MapAsync
          → FmLiveDatabaseReader.Read (OpenProcess 0x1410, game_plugin.dll)
          → TransferSearchService.SearchAsync (feed atual, sem filtro)
          → DatabaseMapJoiner.Join (nome único + IClubCatalog)
          → EditorXmlExporter.ExportClubChanges
```

Não grava `player_matches`. Documento: [`../database-map.md`](../database-map.md).

## Fluxo A — Revisão na UI (principal)

```text
ReviewPage.load()
  → POST /sync/transfers { source, teamId | playerId, force }
      → PlayerMatchService.Sync*
          → FootballDataRouter.Resolve(source)
          → GetTransfers* (HTTP cache SQLite, salvo force)
          → plantel para enriquecer nascimento/nação (team sync)
          → por transfer:
              preservar Confirmed/Rejected
              identidade conhecida → ScoreKnownIdentity (REVIEW)
              senão bloco nascimento/nome/clube + ScorePlayer
          → persistir player_matches
  → POST /matches/confirm | /reject | /bind
```

**CONFIRMADO.**

Export na UI: `POST /export/confirmed` → `ChangeSetValidator` → XML só confirmados.

---

## Fluxo B — Vincular identidade

```text
POST /identities { source, externalPlayerId, fmPlayerShortId }
  (alias legado: apiFootballPlayerId → source api-football)
  → PlayerIdentityBinder.Bind
  → SqlitePlayerIdentityStore.UpsertAsync
```

---

## Fluxo C — Gerar XML na UI

Igual ao Fluxo A + download Blob.

---

## Fluxo D — Export XML direto (sem provider)

`POST /export/xml` → `FmId.FromRaw` → `EditorXmlExporter`.

---

## Fluxo G — Providers HTTP

Todos passam por `ResilientHttp` (429 Retry-After ou 2^(n+1)s; 5xx 400ms×tentativa; 3 tentativas; log sem query).

| Provider | Gate | Auth | Particularidade |
|---|---|---|---|
| ApiFootball | 3 | header `x-apisports-key` | plantel paginado 20×20 |
| Sportmonks | 2 | query `api_token` | transfers: máx. `MaxTransferPages` (4) + filtro team in-memory |
| ISports | 1 | query `api_key` | dump `/transfer` cache 6 min |
| Transfermarkt | 1 | opcional `X-API-Key` | só se `Enabled`; REST wrapper |

`SearchTeamsAsync` tem rota `GET /teams`. CONFIRMADO.

---

## Fluxo H — XML PGE

Inalterado: property `1348695145`, orvs/svvs 2620, `Random.Shared` em `db_random_id`.

---

## Métodos sem call graph de produção

- `TransferExportService.BuildXml`
- `JsonNameMapCatalog.ResolveByShortId`
