# Índice — Methods

Chamadores = código em `src/` e `frontend/src/` + testes quando relevante. “—” = sem chamador de produção.

| Método | Classe | Chamadores | Dependências | Arquivo |
|---|---|---|---|---|
| `AddFmMarketUpdater` | ServiceCollectionExtensions | `Program.cs` L18 | catalogs, EF, HttpClient | `ServiceCollectionExtensions.cs` L14 |
| `MapGet /health` | Program | HTTP | IClubCatalog, INationCatalog | `Program.cs` L44 |
| `MapGet /clubs` | Program | HTTP, `.http` | Resolve, NameNormalizer | `Program.cs` L51 |
| `MapGet /nations` | Program | HTTP | INationCatalog | `Program.cs` L65 |
| `MapGet /players` | Program | HTTP | IFootballDataProvider | `Program.cs` L80 |
| `MapGet /transfers` | Program | HTTP | IFootballDataProvider | `Program.cs` L89 |
| `MapGet /identities` | Program | HTTP | GetAllAsync | `Program.cs` L98 |
| `MapPost /identities` | Program | ReviewPage.linkIdentity | UpsertAsync | `Program.cs` L101 |
| `MapPost /export/xml` | Program | `.http` | FmId.FromRaw, ExportClubChanges | `Program.cs` L107 |
| `MapPost /export/from-transfers` | Program | ReviewPage.load, XmlPage.generate | ITransferExportService | `Program.cs` L117 |
| `MapClub` | Program | /clubs | NamedFmEntity | `Program.cs` L155 |
| `BuildFromTeamTransfersAsync` | TransferExportService | Program L123 | GetTransfersByTeamAsync | `TransferExportService.cs` L28 |
| `BuildFromPlayerTransfersAsync` | TransferExportService | Program L121 | GetTransfersByPlayerAsync | `TransferExportService.cs` L31 |
| `BuildXml` | TransferExportService | — | ExportClubChanges | `TransferExportService.cs` L34 |
| `BuildAsync` | TransferExportService | os dois BuildFrom* | catalog, store, scorer, exporter | `TransferExportService.cs` L37 |
| `ScoreKnownIdentity` | MatchScorer | BuildAsync L59 | — | `MatchScorer.cs` L15 |
| `ScoreNames` | MatchScorer | — | NameNormalizer | `MatchScorer.cs` L30 |
| `SharesSurname` | MatchScorer | ScoreNames | — | `MatchScorer.cs` L67 |
| `Normalize` | NameNormalizer | Catalog, Program, ScoreNames, testes | — | `NameNormalizer.cs` L8 |
| `Tokens` | NameNormalizer | JsonNameMapCatalog.Resolve | Normalize | `NameNormalizer.cs` L49 |
| `FromShort` | FmId | TransferExportService, testes, exporter tests | FermatFactor | `FmId.cs` L11 |
| `FromLong` | FmId | FromRaw, testes | FermatFactor | `FmId.cs` L18 |
| `FromRaw` | FmId | Catalog ctor, Program /export/xml | FromShort/FromLong | `FmId.cs` L27 |
| `TryFromRaw` | FmId | — | FromRaw | `FmId.cs` L34 |
| `Resolve` | JsonNameMapCatalog | Program, TransferExportService, testes | NameNormalizer | `JsonNameMapCatalog.cs` L45 |
| `ResolveByShortId` | JsonNameMapCatalog | — | _byShortId | `JsonNameMapCatalog.cs` L95 |
| `ResolveMappingDirectory` | JsonNameMapCatalog | DI, ClubCatalogTests | filesystem | `JsonNameMapCatalog.cs` L110 |
| `SearchTeamsAsync` | ApiFootballProvider | — (sem rota) | GET teams?search | `ApiFootballProvider.cs` L33 |
| `GetPlayersByTeamAsync` | ApiFootballProvider | /players | GetPagedPlayersAsync | `ApiFootballProvider.cs` L36 |
| `SearchPlayersAsync` | ApiFootballProvider | /players | GetAsync | `ApiFootballProvider.cs` L39 |
| `GetTransfersByTeamAsync` | ApiFootballProvider | /transfers, BuildFromTeam* | ParseTransfers | `ApiFootballProvider.cs` L42 |
| `GetTransfersByPlayerAsync` | ApiFootballProvider | /transfers, BuildFromPlayer* | ParseTransfers | `ApiFootballProvider.cs` L45 |
| `GetAsync` | ApiFootballProvider | métodos públicos | SendWithRetryAsync | `ApiFootballProvider.cs` L48 |
| `GetPagedPlayersAsync` | ApiFootballProvider | GetPlayersByTeamAsync | GetAsync | `ApiFootballProvider.cs` L71 |
| `SendWithRetryAsync` | ApiFootballProvider | GetAsync | HttpClient | `ApiFootballProvider.cs` L92 |
| `EnsureConfigured` | ApiFootballProvider | GetAsync | Options.ApiKey | `ApiFootballProvider.cs` L130 |
| `ThrowIfApiError` | ApiFootballProvider | GetAsync | JSON errors | `ApiFootballProvider.cs` L139 |
| `ParseTeams` / `ParseSquadPlayers` / `ParseTransfers` / `ReadPlayer` / `ReadTeam` | ApiFootballProvider | parsers | JsonElement | `ApiFootballProvider.cs` L150–249 |
| `ExportClubChanges` | EditorXmlExporter | /export/xml, BuildAsync, BuildXml, testes | FmEditorConstants | `EditorXmlExporter.cs` L14 |
| `GetByApiIdAsync` | SqlitePlayerIdentityStore | BuildAsync | EF | `SqliteStore.cs` L42 |
| `GetAllAsync` | SqlitePlayerIdentityStore | GET /identities | EF | `SqliteStore.cs` L51 |
| `UpsertAsync` | SqlitePlayerIdentityStore | POST /identities | EF | `SqliteStore.cs` L57 |
| `api` | App.jsx | load, linkIdentity, generate | fetch | `frontend/src/App.jsx` L3 |
| `ReviewPage.load` | App.jsx | button Carregar, após vincular | POST export | `App.jsx` L39 |
| `ReviewPage.linkIdentity` | App.jsx | button Vincular | POST identities | `App.jsx` L55 |
| `XmlPage.generate` | App.jsx | button Gerar | POST export | `App.jsx` L126 |
| `XmlPage.download` | App.jsx | button Descarregar | Blob local | `App.jsx` L139 |
