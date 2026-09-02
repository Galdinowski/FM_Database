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
- Persistência: SQLite via EF Core (`player_identities`)
- Catálogo FM: JSON estático FMME (`club.json` ~90k, `nation.json` 226, `competition.json` 1825)
- Integração: API-Football v3 (BYOK, header `x-apisports-key`)
- Saída: XML do Pre-Game Editor FM26 (alteração de clube)

Detalhe: [01-technology-stack.md](01-technology-stack.md)

## Projects

| Nome | Tipo | Path | Papel |
|---|---|---|---|
| `FmMarketUpdater.Api` | Web API | `src/FmMarketUpdater.Api/` | Endpoints HTTP, CORS, Swagger, middleware de erro |
| `FmMarketUpdater.Core` | Class library | `src/FmMarketUpdater.Core/` | Domínio, aplicação, infra, DI |
| `FmMarketUpdater.Core.Tests` | xUnit | `tests/FmMarketUpdater.Core.Tests/` | FmId, NameNormalizer, catálogo de clubes, XML |
| `fm-market-updater-ui` | SPA | `frontend/` | Dois ecrãs: revisão / gerar XML |
| `FmMarketUpdater.slnx` | Solution | raiz | Agrupa src + tests; **não** inclui frontend |

Índice: [indexes/projects.md](indexes/projects.md)

## Modules

| Módulo | Path | Responsabilidade |
|---|---|---|
| Api host | `src/FmMarketUpdater.Api/Program.cs` | Rotas e DTOs HTTP |
| Domain | `src/FmMarketUpdater.Core/Domain/` | `FmId`, modelos, constantes PGE |
| Application | `src/FmMarketUpdater.Core/Application/` | Contratos, export, matching, normalização |
| Mapping | `src/FmMarketUpdater.Core/Infrastructure/Mapping/` | Catálogo JSON FMME |
| ApiFootball | `src/FmMarketUpdater.Core/Infrastructure/ApiFootball/` | Cliente HTTP |
| FmXml | `src/FmMarketUpdater.Core/Infrastructure/FmXml/` | Geração XML |
| Persistence | `src/FmMarketUpdater.Core/Infrastructure/Persistence/` | SQLite identidades |
| Composition | `src/FmMarketUpdater.Core/ServiceCollectionExtensions.cs` | DI |
| UI | `frontend/src/App.jsx` | Consumo de `/export/from-transfers` e `POST /identities` |

Índice: [indexes/modules.md](indexes/modules.md) · [03-modules.md](03-modules.md)

## Components

Fluxo principal (CONFIRMADO):

```text
App.jsx (ReviewPage / XmlPage)
  → POST /export/from-transfers
      → TransferExportService
          → ApiFootballProvider
          → JsonNameMapCatalog (clubes)
          → SqlitePlayerIdentityStore
          → MatchScorer (só identidade conhecida)
          → EditorXmlExporter
```

Índice: [indexes/components.md](indexes/components.md) · [indexes/classes.md](indexes/classes.md) · [indexes/methods.md](indexes/methods.md)

## Critical Components

| Componente | Acoplamento | Porquê |
|---|---|---|
| `JsonNameMapCatalog` + `club.json` | CRÍTICO | ~90k clubes em memória; resolve nomes API → UID FM |
| `TransferExportService` | ALTO | Orquestra o único fluxo de produto |
| `ApiFootballProvider` | ALTO | Única fonte externa; quota/429 |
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
- Tabela: `player_identities` (PK `ApiFootballPlayerId`)
- Sem migrations; `EnsureCreated()` no startup da API
- Catálogos: JSON em `src/FmMarketUpdater.Core/Data/mapping/` (não são SQL)

Detalhe: [08-database.md](08-database.md)

## Integrations

| Sistema | Tipo | Componente | Uso real |
|---|---|---|---|
| API-Football v3 | REST | `ApiFootballProvider` | transfers, players; `SearchTeamsAsync` sem endpoint HTTP |
| FMME mapping JSON | ficheiros locais | `JsonNameMapCatalog` | club / nation / competition |
| FM26 Pre-Game Editor | XML gerado | `EditorXmlExporter` | importação manual pelo utilizador |
| Vite proxy | dev | `frontend/vite.config.js` | encaminha rotas para `:5107` |

Detalhe: [09-integrations.md](09-integrations.md)

## Architecture Risks

- Plano em `docs/FM26-MARKET-UPDATER-ANALYSIS.md` descreve importador PGE, cache, review Confirm/Reject e matching por nome — **não implementados**.
- `MatchScorer.ScoreNames` e `ICompetitionCatalog` estão registados/escritos mas **não entram no fluxo de export**.
- Matching efetivo = identidade manual (`POST /identities`) + resolução de clube por nome.
- Sem autenticação; CORS localhost; chave API só no backend (BYOK).
- XML usa `Random.Shared` em `db_random_id` (não determinístico).
- Sem git, CI, Docker ou testes de API/UI/`TransferExportService`.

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
