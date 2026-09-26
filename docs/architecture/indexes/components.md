# Índice — Components

| Componente | Tipo | Módulo | Responsabilidade | Arquivo |
|---|---|---|---|---|
| Program (top-level) | Host | Api | Endpoints, CORS, Swagger, schema SQLite | `Program.cs` |
| ServiceCollectionExtensions | Composition | Core | Registo DI | `ServiceCollectionExtensions.cs` |
| FootballDataRouter | Application | Application | Resolve fonte | `FootballDataRouter.cs` |
| TransferExportService | Application | Application | Confirmados → XML | `TransferExportService.cs` |
| PlayerMatchService | Application | Application | Sync + review | `PlayerMatchService.cs` |
| ChangeSetValidator | Application | Application | Valida changeset | `ChangeSetValidator.cs` |
| PlayerIdentityBinder | Application | Application | Body identidade | `PlayerIdentityBinder.cs` |
| MatchScorer | Application | Application | Score identidade / catálogo | `MatchScorer.cs` |
| NameNormalizer | Helper | Application | Normaliza nomes | `NameNormalizer.cs` |
| ResilientHttp | Infra | Http | Retry/gate | `ResilientHttp.cs` |
| JsonNameMapCatalog | Adapter | Mapping | Catálogo JSON | `JsonNameMapCatalog.cs` |
| ApiFootballProvider | Adapter | ApiFootball | HTTP | `ApiFootballProvider.cs` |
| BzzoiroProvider | Adapter | Bzzoiro | HTTP free + feed atual | `BzzoiroProvider.cs` |
| SportmonksProvider | Adapter | Sportmonks | HTTP Free | `SportmonksProvider.cs` |
| ISportsProvider | Adapter | ISports | HTTP trial | `ISportsProvider.cs` |
| TransfermarktProvider | Adapter | Transfermarkt | HTTP wrapper | `TransfermarktProvider.cs` |
| EditorXmlExporter | Adapter | FmXml | XML PGE | `EditorXmlExporter.cs` |
| AppDbContext / schema / store | Persistence | Persistence | SQLite | `SqliteStore.cs` |
| App / ReviewPage / XmlPage | UI | frontend | Tabs + fonte | `App.jsx` |
