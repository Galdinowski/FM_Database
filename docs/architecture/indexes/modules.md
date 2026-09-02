# Índice — Modules

| Módulo | Projeto | Path | Responsabilidade |
|---|---|---|---|
| Host / endpoints | Api | `src/FmMarketUpdater.Api/Program.cs` | Rotas HTTP |
| Config host | Api | `appsettings*.json`, `launchSettings.json` | Options, URLs |
| Domain | Core | `src/FmMarketUpdater.Core/Domain/` | FmId, models, constants, FootballSources |
| Application | Core | `src/FmMarketUpdater.Core/Application/` | Contratos, router, export, score, binder |
| Http | Core | `Infrastructure/Http/` | ResilientHttp, FootballJson |
| Mapping | Core | `Infrastructure/Mapping/` + `Data/mapping/` | Catálogo FMME |
| ApiFootball | Core | `Infrastructure/ApiFootball/` | Cliente REST |
| Sportmonks | Core | `Infrastructure/Sportmonks/` | Cliente Free |
| ISports | Core | `Infrastructure/ISports/` | Cliente trial |
| Transfermarkt | Core | `Infrastructure/Transfermarkt/` | Cliente wrapper |
| FmXml | Core | `Infrastructure/FmXml/` | XML PGE |
| Persistence | Core | `Infrastructure/Persistence/` | SQLite + schema |
| Composition | Core | `ServiceCollectionExtensions.cs` | DI |
| UI | frontend | `frontend/src/` | Dois ecrãs + seletor de fonte |
| Tests | Tests | `CatalogAndXmlTests.cs`, `ProviderParserTests.cs` | ID, clubs, XML, parsers, router |
| Plano (não código) | docs | `docs/FM26-MARKET-UPDATER-ANALYSIS.md` | Intenção original |
