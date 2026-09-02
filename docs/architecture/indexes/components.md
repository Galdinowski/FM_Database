# Índice — Components

| Componente | Tipo | Módulo | Responsabilidade | Dependências | Arquivo |
|---|---|---|---|---|---|
| Program (top-level) | Host | Api | Endpoints, CORS, Swagger, EnsureCreated | Core DI, catalogs, provider, store, exporter, transfer service | `src/FmMarketUpdater.Api/Program.cs` |
| ServiceCollectionExtensions | Composition | Core | Registo DI | Todos os adapters | `src/FmMarketUpdater.Core/ServiceCollectionExtensions.cs` |
| TransferExportService | Application service | Application | Transfers → XML | Provider, IClubCatalog, store, exporter, MatchScorer | `Application/TransferExportService.cs` |
| MatchScorer | Application service | Application | Score identidade / nomes | NameNormalizer (só ScoreNames) | `Application/MatchScorer.cs` |
| NameNormalizer | Helper estático | Application | Normaliza nomes | BCL | `Application/NameNormalizer.cs` |
| JsonNameMapCatalog | Adapter | Mapping | Catálogo JSON | FmId, NameNormalizer, ficheiros | `Infrastructure/Mapping/JsonNameMapCatalog.cs` |
| ApiFootballProvider | Adapter | ApiFootball | HTTP API-Football | HttpClient, Options, ILogger | `Infrastructure/ApiFootball/ApiFootballProvider.cs` |
| EditorXmlExporter | Adapter | FmXml | Gera XML PGE | FmEditorConstants, FmId | `Infrastructure/FmXml/EditorXmlExporter.cs` |
| AppDbContext | EF | Persistence | Schema SQLite | EF Core | `Infrastructure/Persistence/SqliteStore.cs` |
| SqlitePlayerIdentityStore | Adapter | Persistence | CRUD identidades | AppDbContext | `Infrastructure/Persistence/SqliteStore.cs` |
| App (React) | UI | frontend | Tabs | fetch API | `frontend/src/App.jsx` |
| ReviewPage | UI | frontend | Load + vincular UID | `/export/from-transfers`, `/identities` | `frontend/src/App.jsx` |
| XmlPage | UI | frontend | Gerar/download XML | `/export/from-transfers` | `frontend/src/App.jsx` |
