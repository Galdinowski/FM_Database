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

Não há controllers MVC, MediatR, jobs, workers, filas nem webhooks inbound. A SPA tem uma página por secção em `frontend/src/pages/`.

---

## Entry points

| Entrada | Ficheiro | Confiança |
|---|---|---|
| API process | `src/FmMarketUpdater.Api/Program.cs` | CONFIRMADA |
| React | `frontend/src/main.jsx` | CONFIRMADA |
| Testes | `CatalogAndXmlTests.cs`, `ProviderParserTests.cs` | CONFIRMADA |

Startup: `AddFmMarketUpdater` → `PlayerIdentitySchema.Ensure` (EnsureCreated + migração PK) → Swagger/CORS → Map*.

`AddFmMarketUpdater`: catálogos JSON, Options das fontes, SQLite, HttpClient tipado por provider, `FootballDataRouter`, janela publicada, arquivo de revisões, cópias da database e editor ao vivo.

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
| GET | `/matches` | IPlayerMatchStore — API; a SPA não chama |
| POST | `/sync/transfers` | IPlayerMatchService — API; a SPA não chama |
| POST | `/matches/bind` · `/confirm` · `/reject` | IPlayerMatchService — API; a SPA não chama |
| GET / POST | `/catalog/players` | IFmPlayerCatalog |
| GET | `/window/state` | IPublishedWindowService |
| PUT | `/window/period` | período; limpa retoma e rascunho se as datas mudarem |
| POST | `/window/fetch` · `/window/save` | páginas Bzzoiro com retoma; publica o rascunho |
| GET | `/window` · `/window/draft` | publicado ou rascunho, 20 por página |
| GET | `/reviews/preview` · `/reviews` | IReviewArchive |
| POST / DELETE | `/reviews` · `/reviews/{id}` | grava (máx. 5) ou apaga |
| POST | `/reviews/{id}/xml` | faixa XML + cópia → DatabaseMapJoiner |
| GET | `/paths` · `/metrics` | locator + IAppMetrics |
| POST | `/export/xml` | IEditorXmlExporter |
| POST | `/export/confirmed` | ITransferExportService (só Confirmed) — API; a SPA não chama |
| POST | `/export/from-transfers` | sync + export — API; a SPA não chama |
| POST | `/databases/extract` | `ISavedDatabaseArchive` → leitura de `fm.exe` (até 5) |
| GET | `/databases/{id}/browse` | jogadores ou clubes da cópia |
| GET / DELETE | `/databases` | lista e apaga cópias |
| POST | `/database/map` | `reviewId` → revisão salva; sem `reviewId` → snapshot da fonte |
| GET / PUT | `/editor/roster` · `/editor/players/{uid}` | IFmLiveEditor (leitura e escrita no processo) |

---

## Fluxo A0 — Mapear database

```text
DatabasePage
  → POST /databases/extract
      → SavedDatabaseArchive.ExtractAsync
          → FmLiveDatabaseReader.Read (OpenProcess 0x1410, game_plugin.dll)
          → saved_databases (até 5)
  → POST /database/map { reviewId, databaseId? }
      → DatabaseMapService.MapReviewAsync
          → revisão inteira (faixa xml + incompletos)
          → cópia salva, ou extração se databaseId vier vazio
          → DatabaseMapJoiner.Join
          → EditorXmlExporter.ExportClubChanges
BrowsePage
  → GET /databases/{id}/browse?kind=players|clubs
EditorPage
  → GET /editor/roster
  → PUT /editor/players/{uid}  (WriteProcessMemory)
```

Não grava `player_matches`. Documento: [`../database-map.md`](../database-map.md).

## Fluxo A — Mercado publicado e revisão (UI)

```text
MarketPage (admin)
  → PUT /window/period
  → POST /window/fetch
      → PublishedWindowService
          → IBzzoiroWindowFeed páginas até MaxTransferPages ou pausa
          → window_slots/rows kind=resume, depois staging
  → POST /window/save
      → kind=published
MarketPage (usuário)
  → GET /window

ReviewPage
  → GET /reviews/preview
      → QueryPublished + GoesToXml (nome, origem, destino ou rescisão)
  → POST /reviews  (recusa a 6.ª)
```

**CONFIRMADO** em `PublishedWindowService` e `ReviewArchive`.

XML na UI: `POST /reviews/{id}/xml` lê só a faixa `xml` e junta com a cópia.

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

```text
XmlPage
  → POST /reviews/{id}/xml { databaseId? }
      → ReviewArchive.XmlAsync
          → saved_review_rows lane=xml
          → SavedDatabaseArchive.Open (cópia ou extração ao vivo)
          → DatabaseMapJoiner.Join
          → EditorXmlExporter
```

---

## Fluxo D — Export XML direto (sem provider)

`POST /export/xml` → `FmId.FromRaw` → `EditorXmlExporter`.

---

## Fluxo G — Providers HTTP

Todos passam por `ResilientHttp` (429 Retry-After ou 2^(n+1)s; 5xx 400ms×tentativa; 3 tentativas; log sem query).

| Provider | Gate | Auth | Particularidade |
|---|---|---|---|
| Bzzoiro | 2 | header `Authorization: Token` | janela publicada pagina `transfers?date_from&date_to` |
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
