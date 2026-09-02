# Índice — Modules

| Módulo | Projeto | Path | Responsabilidade |
|---|---|---|---|
| Host / endpoints | Api | `src/FmMarketUpdater.Api/Program.cs` | Rotas HTTP |
| Config host | Api | `appsettings*.json`, `launchSettings.json` | Options, URLs |
| Domain | Core | `src/FmMarketUpdater.Core/Domain/` | FmId, models, constants |
| Application | Core | `src/FmMarketUpdater.Core/Application/` | Contratos, export, score, normalize |
| Mapping | Core | `Infrastructure/Mapping/` + `Data/mapping/` | Catálogo FMME |
| ApiFootball | Core | `Infrastructure/ApiFootball/` | Cliente REST |
| FmXml | Core | `Infrastructure/FmXml/` | XML PGE |
| Persistence | Core | `Infrastructure/Persistence/` | SQLite |
| Composition | Core | `ServiceCollectionExtensions.cs` | DI |
| UI | frontend | `frontend/src/` | Dois ecrãs |
| Tests | Tests | `CatalogAndXmlTests.cs` | FmId, names, clubs, XML |
| Plano (não código) | docs | `docs/FM26-MARKET-UPDATER-ANALYSIS.md` | Intenção original |
