# 11 — Testes

**Confiança:** CONFIRMADA por `tests/FmMarketUpdater.Core.Tests/` e `tests/FmMarketUpdater.Api.Tests/`.

Não há testes no frontend.

Asserções: **FluentAssertions 7.2.0** + xUnit.

## Unitários (Core)

| Classe de teste | O que cobre |
|---|---|
| `FmIdTests` | Fermat, FromRaw, negativos, TryFromRaw |
| `NameNormalizerTests` | men/acentos/hífen, tokens, vazio |
| `ClubCatalogTests` | Resolve Manchester City e PSG |
| `EditorXmlExporterTests` | Shape XML, lista vazia, mesmo clube |
| `EditorXmlExporterDeterminismTests` | `db_random_id` estável |
| `PlayerIdentityBinderTests` | alias, id vazio, UID ≤ 0 |
| `FootballDataRouterTests` | default, desconhecida, sem config, ordem |
| `ProviderParserTests` | parse JSON das 4 fontes + plantel API-Football |
| `MatchScorerTests` | review, mínimo, empate, identidade, options |
| `ChangeSetValidatorTests` | confirmado mais recente; duplicata; clubes em falta |
| `FootballJsonCacheKeyTests` | strip de secrets |
| `HttpCachePolicyTests` | TTL por path |
| `PlayerMatchKeyTests` | chave estável |
| `PlayerMatchServiceTests` | sync, confirm, bind, reject, preservar decisão |

## Integração

| Classe | O que cobre |
|---|---|
| `SqliteStoreTests` | SQLite real (ficheiro temp): identidades, `fm_players`, matches, cache TTL, cursors, schema |
| `CatalogApiTests` | `WebApplicationFactory`: `/health`, `/clubs`, `/catalog/players`, `/paths`, `/metrics` |
| `IdentityAndExportApiTests` | identidades CRUD, `/export/xml`, 400 sem provider / ID negativo |
| `ReviewFlowApiTests` | stub `IFootballDataProvider`: sync → confirm → XML; reject |

HTTP vivo contra APIs externas: não. Frontend: não.

Última execução local: **77 passed** (63 Core + 14 API).
