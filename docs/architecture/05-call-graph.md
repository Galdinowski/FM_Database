# 05 — Call graph

Camadas reais (não impostas):

```text
Entrada (browser / Swagger / .http)
  ↓
Minimal API (Program.cs)
  ↓
Serviço de aplicação ou adapter direto
  ↓
HTTP externo / JSON em RAM / SQLite
```

Não há controllers MVC, MediatR, jobs, workers, filas, webhooks inbound, nem ecrãs além de `App.jsx`.

---

## Entry points

| Entrada | Ficheiro | Linha | Confiança |
|---|---|---|---|
| API process | `src/FmMarketUpdater.Api/Program.cs` | 1–153 (`app.Run`) | CONFIRMADA |
| React | `frontend/src/main.jsx` | 6–9 | CONFIRMADA |
| Testes | `tests/.../CatalogAndXmlTests.cs` | xUnit facts | CONFIRMADA |

Startup da API (antes das rotas):

```text
WebApplication.CreateBuilder
  → AddEndpointsApiExplorer / AddSwaggerGen / AddCors / AddFmMarketUpdater
  → Build
  → AppDbContext.Database.EnsureCreated
  → UseSwagger / UseSwaggerUI / UseCors
  → middleware InvalidOperationException
  → Map*
  → Run
```

`AddFmMarketUpdater` (L14–48 de `ServiceCollectionExtensions.cs`):

```text
JsonNameMapCatalog.ResolveMappingDirectory
  → new JsonNameMapCatalog(club|nation|competition)
  → AddSingleton catálogos + EditorXmlExporter + MatchScorer
  → Configure ApiFootballOptions
  → Directory.CreateDirectory(%LOCALAPPDATA%/FmMarketUpdater)
  → AddDbContext SQLite
  → AddScoped store + TransferExportService
  → AddHttpClient<IFootballDataProvider, ApiFootballProvider>
```

---

## Endpoints HTTP

| Método | Path | Handler | Deps injetadas | Linha |
|---|---|---|---|---|
| GET | `/health` | lambda | `IClubCatalog`, `INationCatalog` | 44–49 |
| GET | `/clubs` | lambda | `IClubCatalog` | 51–63 |
| GET | `/nations` | lambda | `INationCatalog` | 65–78 |
| GET | `/players` | lambda | `IFootballDataProvider` | 80–87 |
| GET | `/transfers` | lambda | `IFootballDataProvider` | 89–96 |
| GET | `/identities` | lambda | `IPlayerIdentityStore` | 98–99 |
| POST | `/identities` | lambda | `IPlayerIdentityStore` | 101–105 |
| POST | `/export/xml` | lambda | `IEditorXmlExporter` | 107–115 |
| POST | `/export/from-transfers` | lambda | `ITransferExportService` | 117–151 |

Não há autorização por rota. Não há versionamento `/api/v1`.

---

## Fluxo A — Revisão na UI (principal)

```text
ReviewPage.load()                          frontend/src/App.jsx:39
  → api("POST /export/from-transfers")     App.jsx:45
      → Program lambda                     Program.cs:117
          → BuildFromPlayerTransfersAsync  se request.PlayerId
          → BuildFromTeamTransfersAsync    se request.TeamId
          → 400 se nenhum
              → TransferExportService.BuildAsync   TransferExportService.cs:37
                  → IFootballDataProvider.GetTransfersByTeamAsync | GetTransfersByPlayerAsync
                      → ApiFootballProvider.GetAsync
                          → EnsureConfigured
                          → _gate.WaitAsync (max 3)
                          → SendWithRetryAsync (até 3 tentativas)
                          → ParseTransfers
                  → para cada ExternalTransfer:
                      IClubCatalog.Resolve(From.Name)
                      IClubCatalog.Resolve(To.Name)
                      IPlayerIdentityStore.GetByApiIdAsync
                      se identity null:
                          PlayerMatchResult(NoMatch, score 0)
                      senão:
                          MatchScorer.ScoreKnownIdentity → ReviewRequired, score 100
                      se identity + from + to + from≠to:
                          ClubChange + lista changes
                  → se changes.Count>0:
                      EditorXmlExporter.ExportClubChanges
                  → TransferExportResult
```

**CONFIRMADO.**

---

## Fluxo B — Vincular identidade

```text
ReviewPage.linkIdentity(apiId, name)       App.jsx:55
  → POST /identities { apiFootballPlayerId, fmPlayerShortId, displayName }
      → SqlitePlayerIdentityStore.UpsertAsync   SqliteStore.cs:57
          → AppDbContext.Identities.FindAsync / Add / SaveChangesAsync
  → ReviewPage.load() novamente
```

---

## Fluxo C — Gerar XML na UI

```text
XmlPage.generate()                         App.jsx:126
  → POST /export/from-transfers { teamId }
      → mesmo Fluxo A
  → XmlPage.download()                     App.jsx:139
      → Blob application/xml → fm26-transfers.xml
```

---

## Fluxo D — Export XML direto (sem API-Football)

```text
POST /export/xml { changes: [{ fmPlayerId, fromClubId, toClubId }] }
  → FmId.FromRaw em cada id
  → EditorXmlExporter.ExportClubChanges
  → Results.Text(xml, application/xml)
```

Usado por `FmMarketUpdater.Api.http`. UI não chama. CONFIRMADO.

---

## Fluxo E — Consultas de apoio (API só)

```text
GET /clubs?q=
  → IClubCatalog.Resolve(q) ou filtro Contains(NameNormalizer.Normalize)
  → Take(50)

GET /nations?q=
  → análogo, Take(80)

GET /players?search= | ?teamId=&season=
  → SearchPlayersAsync | GetPlayersByTeamAsync
      → GetPagedPlayersAsync (páginas de 20, máx. 20 páginas)

GET /transfers?playerId= | ?teamId=
  → GetTransfersByPlayerAsync | GetTransfersByTeamAsync

GET /identities
  → GetAllAsync
```

---

## Fluxo F — Resolução de clube (crítico)

```text
JsonNameMapCatalog.Resolve(name)           JsonNameMapCatalog.cs:45
  → NameNormalizer.Normalize
  → se nome não pede women: tenta chave "{name} men"
  → senão: tenta "{name} women"
  → lookup exact no dicionário
  → senão fuzzy: overlap de tokens * 10 - |Δ tamanho|
  → devolve se bestScore >= 20
```

Carregamento (ctor L14–39): cada propriedade JSON → `FmId.FromRaw` → índices `_byShortId` e `_byNormalizedName`. Empate de chave: prefere entidade `men` sobre `women`.

---

## Fluxo G — Cliente API-Football

```text
ApiFootballProvider.GetAsync               L48
  → EnsureConfigured (ApiKey vazia → InvalidOperationException)
  → SendWithRetryAsync                     L92
      → header x-apisports-key se em falta no HttpClient
      → 429: Delay Retry-After ou 2^(attempt+1) s; LogWarning
      → 5xx: Delay 400ms * attempt
      → sucesso: EnsureSuccessStatusCode
  → ThrowIfApiError (propriedade errors)
  → parse response[]
```

Endpoints relativos (CONFIRMADOS):

| Método C# | Path API-Football |
|---|---|
| `SearchTeamsAsync` | `teams?search=` |
| `GetPlayersByTeamAsync` | `players?team=&season=&page=` |
| `SearchPlayersAsync` | `players?search=` |
| `GetTransfersByTeamAsync` | `transfers?team=` |
| `GetTransfersByPlayerAsync` | `transfers?player=` |

`SearchTeamsAsync` não tem rota ASP.NET. CONFIRMADO.

---

## Fluxo H — XML PGE

```text
EditorXmlExporter.ExportClubChanges        EditorXmlExporter.cs:14
  → rejeita lista vazia
  → rejeita from==to
  → por change: database_table_type=1, db_unique_id=Player.LongId,
    property=1348695145, new_value Ttea/DBID = ToClub, odvl Ttea = FromClub
  → rodapé EdBr/EdDt/version/rule_group_version/orvs/svvs
  → db_random_id = Random.Shared.Next
```

---

## Telas

| Ecrã | Estado React | Chamadas |
|---|---|---|
| `ReviewPage` | tab `review` | POST export + POST identities |
| `XmlPage` | tab `xml` | POST export + download local |

Não há router; tab em `useState`. `frontend/src/App.jsx` L15–28.

---

## Métodos sem call graph de produção

- `MatchScorer.ScoreNames` — só existiria matching por nome; **zero chamadores** em `src/`.
- `TransferExportService.BuildXml` — wrapper; API não usa.
- `JsonNameMapCatalog.ResolveByShortId` — sem chamadores.

Estes métodos **não** fazem parte do fluxo do utilizador atual.
