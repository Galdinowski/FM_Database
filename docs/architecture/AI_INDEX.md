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
- Persistência: SQLite (`player_identities`, `fm_players`, `player_matches`, `http_cache`, `sync_cursors`, `window_slots`, `window_rows`, `saved_reviews`, `saved_databases` e filhos)
- Catálogo FM: JSON estático FMME (`club.json` ~90k, `nation.json` 226, `competition.json` 1825, só nome e id). País, tipo e gênero da competição vêm do vetor ao vivo do `fm.exe` (slot `+0x100`)
- Integrações mercado: API-Football, Sportmonks (free 2 ligas), iSports (trial), Transfermarkt via REST wrapper (opcional). BYOK. Router `IFootballDataRouter`
- Saída: XML do Pre-Game Editor FM26 (alteração de clube) e escrita na memória do `fm.exe` (Editor ao vivo)

Detalhe: [01-technology-stack.md](01-technology-stack.md)

## Projects

| Nome | Tipo | Path | Papel |
|---|---|---|---|
| `FmMarketUpdater.Api` | Web API | `src/FmMarketUpdater.Api/` | Endpoints HTTP, CORS, Swagger, middleware de erro |
| `FmMarketUpdater.Core` | Class library | `src/FmMarketUpdater.Core/` | Domínio, aplicação, infra, DI |
| `FmMarketUpdater.Core.Tests` | xUnit + FluentAssertions | `tests/FmMarketUpdater.Core.Tests/` | unitários Core + SQLite |
| `FmMarketUpdater.Api.Tests` | xUnit + FluentAssertions | `tests/FmMarketUpdater.Api.Tests/` | WebApplicationFactory |
| `fm-market-updater-ui` | SPA | `frontend/` | Mercado publicado, revisão, XML, database, editor ao vivo |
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
| Persistence | `Infrastructure/Persistence/` | SQLite: identidades, janela publicada, revisões, cópias da database |
| FmMemory | `Infrastructure/FmMemory/` | Leitura do censo e escrita do editor no `fm.exe` |
| Composition | `ServiceCollectionExtensions.cs` | DI |
| UI | `frontend/src/pages/` | Mercado, revisão, XML, database, browse, editor |

Índice: [indexes/modules.md](indexes/modules.md) · [03-modules.md](03-modules.md)

## Components

Fluxo principal (CONFIRMADO):

```text
Mercado (admin publica, usuário lê)
  PUT /window/period → POST /window/fetch (Bzzoiro, retoma) → POST /window/save
  GET /window | /window/draft

Revisão (filtra o publicado; até 5)
  GET /reviews/preview → POST /reviews
  Faixa XML = nome + origem + destino (ou rescisão) no texto da fonte

Gerar XML
  POST /reviews/{id}/xml { databaseId? }
      → faixa XML da revisão + cópia (ou fm.exe)
      → DatabaseMapJoiner → EditorXmlExporter

Mapear database
  POST /databases/extract → FmLiveDatabaseReader → saved_databases (até 5)
  POST /database/map { reviewId, databaseId? }
      → revisão inteira + cópia → DatabaseMapJoiner
  GET /databases/{id}/browse
  Uso: [../mapeamento.md](../mapeamento.md)
  Leitura: [../database-map.md](../database-map.md)

Editor ao vivo (escreve no processo; o utilizador grava o save)
  GET /editor/roster → GET|PUT /editor/players/{uid}

Pipeline antigo ainda na API, fora da SPA:
  POST /sync/transfers → player_matches → POST /matches/confirm → POST /export/confirmed
```

Índice: [indexes/components.md](indexes/components.md)

## Critical Components

| Componente | Acoplamento | Porquê |
|---|---|---|
| `JsonNameMapCatalog` + `club.json` | CRÍTICO | ~90k clubes em memória; resolve nomes API → UID FM |
| `PublishedWindowService` | ALTO | Período, retoma, rascunho e publicação Bzzoiro |
| `ReviewArchive` + `DatabaseMapJoiner` | ALTO | O que a SPA exporta |
| `FmLiveEditor` | ALTO | Único caminho que escreve na memória do `fm.exe` |
| `TransferExportService` | ALTO | Export do pipeline antigo (`/export/confirmed`); a SPA não chama |
| `FootballDataRouter` | ALTO | Escolha da fonte; a janela publicada usa só a Bzzoiro |
| Providers HTTP | ALTO | Quota/429; Transfermarkt não oficial |
| `NameNormalizer` | ALTO | Usado por catálogo, API e scorer |
| `FmId` | ALTO | Conversão short ↔ long (fator Fermat) |
| `EditorXmlExporter` | ALTO | Write-path para o PGE |
| `SqlitePlayerIdentityStore` | ALTO | Fecha o candidato no pipeline antigo. O XML da SPA não lê esta tabela |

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
- Janela: `window_slots` + `window_rows` (`period`, `resume`, `staging`, `published`)
- Revisões: `saved_reviews` + `saved_review_rows` (máx. 5)
- Cópias do jogo: `saved_databases`, `saved_database_players`, `saved_database_clubs` (máx. 5)
- Identidades: `player_identities` (PK `Source` + `ExternalPlayerId`) — pipeline antigo
- Schema: `EnsureCreated` + `CREATE TABLE IF NOT EXISTS`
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
- A SPA exporta por nome único na cópia da database, não por Confirmar. O pipeline Confirmar continua na API e a UI não o usa.
- Login e perfil Admin/Usuário são só no browser. A API não autentica. CORS localhost; chaves só no backend (BYOK).
- Editor ao vivo pede escrita no processo `fm`. Mapear database continua só leitura.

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
