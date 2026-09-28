# Índice — Modules

| Módulo | Projeto | Path | Responsabilidade |
|---|---|---|---|
| Host / endpoints | Api | `src/FmMarketUpdater.Api/Program.cs` | Rotas HTTP |
| Config host | Api | `appsettings*.json`, `launchSettings.json` | Options, URLs |
| Domain | Core | `src/FmMarketUpdater.Core/Domain/` | FmId, models, constants, FootballSources |
| Application | Core | `src/FmMarketUpdater.Core/Application/` | Contratos, router, match, export, score, validator, binder |
| Http | Core | `Infrastructure/Http/` | ResilientHttp, FootballJson |
| Mapping | Core | `Infrastructure/Mapping/` + `Data/mapping/` | Catálogo FMME |
| ApiFootball | Core | `Infrastructure/ApiFootball/` | Cliente REST |
| Bzzoiro | Core | `Infrastructure/Bzzoiro/` | Cliente REST + feed atual |
| Sportmonks | Core | `Infrastructure/Sportmonks/` | Cliente Free |
| ISports | Core | `Infrastructure/ISports/` | Cliente trial |
| Transfermarkt | Core | `Infrastructure/Transfermarkt/` | Cliente wrapper |
| FmXml | Core | `Infrastructure/FmXml/` | XML PGE |
| Persistence | Core | `Infrastructure/Persistence/` | SQLite: identidades, janela, revisões, cópias |
| FmMemory | Core | `Infrastructure/FmMemory/` | Leitura do censo e escrita do editor |
| Paths | Core | `Infrastructure/Paths/` | Pasta editor data |
| Composition | Core | `ServiceCollectionExtensions.cs` | DI |
| UI | frontend | `frontend/src/pages/` | Mercado, revisão, XML, database, browse, editor |
| Tests | Tests | `tests/FmMarketUpdater.Core.Tests/`, `tests/FmMarketUpdater.Api.Tests/` | unitários + SQLite + WebApplicationFactory |
| Plano (não código) | docs | `docs/FM26-MARKET-UPDATER-ANALYSIS.md` | Intenção original |
