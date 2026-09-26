# AI Architecture Index

Este diretório contém o mapa arquitetural do projeto. Antes de executar uma alteração significativa, consulte primeiro `AI_INDEX.md` e os índices especializados. Utilize-os para localizar componentes, dependências, fluxos, banco, integrações e riscos. A documentação é um índice de navegação e contexto, não uma substituição do código-fonte. Antes de tomar decisões críticas, confirme as relações diretamente no código atual.

**Após qualquer implementação, atualize os documentos afetados neste diretório.**

## Instrução

Antes de modificar código:

1. Consulte este índice.
2. Identifique o módulo afetado.
3. Consulte suas dependências em [04-dependencies.md](04-dependencies.md) e [indexes/dependencies.md](indexes/dependencies.md).
4. Consulte o call graph em [05-call-graph.md](05-call-graph.md).
5. Consulte banco e integrações quando aplicável ([08-database.md](08-database.md), [09-integrations.md](09-integrations.md)).
6. Consulte componentes críticos e riscos ([14-critical-components.md](14-critical-components.md), [16-architecture-risks.md](16-architecture-risks.md)).
7. Confirme a relação no código-fonte antes de modificar qualquer comportamento.

## Technology

App **local** híbrida: API ASP.NET Core 8 (Minimal APIs) + biblioteca `FmMarketUpdater.Core` + UI React/Vite.

- Runtime: .NET 8, Node (Vite 5 / React 18)
- Persistência: SQLite via EF Core (`player_identities`, `fm_players`, `player_matches`, `http_cache`, `sync_cursors`)
- Catálogo FM: JSON estático FMME (`club.json` ~90k, `nation.json` 226, `competition.json` 1825)
- Integrações mercado: API-Football, Sportmonks (free 2 ligas), iSports (trial), Transfermarkt via REST wrapper (opcional). BYOK. Router `IFootballDataRouter`
- Saída: XML do Pre-Game Editor FM26 (alteração de clube)

Detalhe: [01-technology-stack.md](01-technology-stack.md)

## Projects

| Nome | Tipo | Path | Papel |
|---|---|---|---|
| `FmMarketUpdater.Api` | Web API | `src/FmMarketUpdater.Api/` | Endpoints HTTP, CORS, Swagger, middleware de erro |
| `FmMarketUpdater.Core` | Class library | `src/FmMarketUpdater.Core/` | Domínio, aplicação, infra, DI |
| `FmMarketUpdater.Core.Tests` | xUnit + FluentAssertions | `tests/FmMarketUpdater.Core.Tests/` | unitários Core + SQLite |
| `FmMarketUpdater.Api.Tests` | xUnit + FluentAssertions | `tests/FmMarketUpdater.Api.Tests/` | WebApplicationFactory |
| `fm-market-updater-ui` | SPA | `frontend/` | Mercado, revisão, gerar XML, mapear database |
| `FmMarketUpdater.slnx` | Solution | raiz | Agrupa src + tests; **não** inclui frontend |

Índice: [indexes/projects.md](indexes/projects.md)

## Modules

| Módulo | Path | Responsabilidade |
|---|---|---|
| Api host | `src/FmMarketUpdater.Api/Program.cs` | Rotas e DTOs HTTP |
| Domain | `src/FmMarketUpdater.Core/Domain/` | `FmId`, modelos, constantes PGE, `FootballSources` |
| Application | `src/FmMarketUpdater.Core/Application/` | Contratos, router, match service, export, scorer, validator, binder |
| Mapping | `src/FmMarketUpdater.Core/Infrastructure/Mapping/` | Catálogo JSON FMME |
| Http | `Infrastructure/Http/` | `ResilientHttp`, `FootballJson` |
| ApiFootball / Sportmonks / ISports / Transfermarkt | `Infrastructure/*/` | Clientes HTTP |
| FmXml | `Infrastructure/FmXml/` | Geração XML |
| Persistence | `Infrastructure/Persistence/` | SQLite identidades, players, matches, cache, cursors |
| Composition | `ServiceCollectionExtensions.cs` | DI |
| UI | `frontend/src/App.jsx` | Fonte + `/export/from-transfers` + `POST /identities` |

Índice: [indexes/modules.md](indexes/modules.md) · [03-modules.md](03-modules.md)

## Components

Fluxo principal (CONFIRMADO):

```text
App.jsx (ReviewPage / XmlPage)
  → POST /sync/transfers { source, teamId|playerId }
      → PlayerMatchService
          → FootballDataRouter + provider (HTTP cache)
          → JsonNameMapCatalog (clubes)
          → identidades + fm_players
          → MatchScorer (identidade ou bloco nome/nascimento/nação/clube)
          → player_matches (REVIEW)
  → POST /matches/confirm
  → POST /export/confirmed → ChangeSetValidator → EditorXmlExporter

Mapear database (sem fila de confirmação):
  POST /database/map
          → FmLiveDatabaseReader
          → TransferSearchService
          → DatabaseMapJoiner
          → EditorXmlExporter
  Uso (jogadores e times): [../mapeamento.md](../mapeamento.md)
  Leitura de memória: [../database-map.md](../database-map.md)
```

Índice: [indexes/components.md](indexes/components.md)

## Critical Components

| Componente | Acoplamento | Porquê |
|---|---|---|
| `JsonNameMapCatalog` + `club.json` | CRÍTICO | ~90k clubes em memória; resolve nomes API → UID FM |
| `TransferExportService` | ALTO | Orquestra o fluxo de produto |
| `FootballDataRouter` | ALTO | Escolha da fonte; falha se nenhuma estiver configurada |
| Providers HTTP | ALTO | Quota/429; Transfermarkt não oficial |
| `NameNormalizer` | ALTO | Usado por catálogo, API e scorer |
| `FmId` | ALTO | Conversão short ↔ long (fator Fermat) |
| `EditorXmlExporter` | ALTO | Write-path para o PGE |
| `SqlitePlayerIdentityStore` | ALTO | Sem UID gravado, nada exporta |

Detalhe: [14-critical-components.md](14-critical-components.md)

## Dependencies

```text
frontend  --HTTP-->  FmMarketUpdater.Api  -->  FmMarketUpdater.Core
tests     -------------------------------  -->  FmMarketUpdater.Core
```

Não há ciclo entre projetos. **CONFIRMADO.**

Camada Application **não** referencia Infrastructure. Infrastructure referencia contratos Application **e** o helper concreto `NameNormalizer` (fuga de camada, CONFIRMADA).

Detalhe: [04-dependencies.md](04-dependencies.md)

## Database

- SQLite: `%LOCALAPPDATA%\FmMarketUpdater\app.db`
- Tabela: `player_identities` (PK `Source` + `ExternalPlayerId`)
- Schema: `EnsureCreated` + migração one-shot da PK antiga `ApiFootballPlayerId`
- Catálogos: JSON em `src/FmMarketUpdater.Core/Data/mapping/`

Detalhe: [08-database.md](08-database.md)

## Integrations

| Sistema | Tipo | Componente | Uso real |
|---|---|---|---|
| API-Football v3 | REST oficial | `ApiFootballProvider` | free 100/dia |
| Sportmonks v3 | REST oficial | `SportmonksProvider` | free 2 ligas |
| iSports | REST oficial | `ISportsProvider` | trial 15 dias; cache dump transfers |
| Transfermarkt wrapper | REST não oficial | `TransfermarktProvider` | `Enabled=false` por omissão |
| FMME mapping JSON | ficheiros locais | `JsonNameMapCatalog` | club / nation / competition |
| FM26 Pre-Game Editor | XML gerado | `EditorXmlExporter` | importação manual |
| Vite proxy | dev | `frontend/vite.config.js` | encaminha rotas para `:5107` |

Detalhe: [09-integrations.md](09-integrations.md)

## Architecture Risks

- Plano em `docs/FM26-MARKET-UPDATER-ANALYSIS.md` descreve importador XML PGE — **ainda não implementado**. Cache, review Confirm/Reject e matching estão no código.
- Transfermarkt não é API oficial; depende de wrapper comunitário; desligável.
- iSports não tem plano gratuito permanente.
- Sportmonks free não cobre Premier League / top 5.
- Matching efetivo = identidade conhecida **ou** catálogo `fm_players`; export só após Confirmar.
- Sem autenticação; CORS localhost; chaves só no backend (BYOK).

Detalhe: [16-architecture-risks.md](16-architecture-risks.md)

## Circular Dependencies

Nenhum ciclo projeto → projeto. Ver [15-circular-dependencies.md](15-circular-dependencies.md).

## Navigation

- Visão: [00-system-overview.md](00-system-overview.md)
- Estrutura: [02-project-structure.md](02-project-structure.md)
- Call graph: [05-call-graph.md](05-call-graph.md)
- Regras: [07-business-rules.md](07-business-rules.md)
- Config / DI: [10-configuration.md](10-configuration.md)
- Testes: [11-tests.md](11-tests.md)
- Segurança: [12-security.md](12-security.md)
- Observabilidade: [13-observability.md](13-observability.md)
- Grafos: [graphs/system.dot](graphs/system.dot)
