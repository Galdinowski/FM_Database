# Índice — Methods

Chamadores = `src/` e `frontend/src/`. “—” = sem chamador de produção.

| Método | Classe | Chamadores |
|---|---|---|
| `AddFmMarketUpdater` | ServiceCollectionExtensions | Program |
| `Ensure` | PlayerIdentitySchema | Program startup |
| `Describe` / `Resolve` / `DefaultSource` | FootballDataRouter | Program, TransferExportService |
| `BuildFromTeamTransfersAsync` | TransferExportService | POST `/export/from-transfers` |
| `BuildFromPlayerTransfersAsync` | TransferExportService | POST `/export/from-transfers` |
| `BuildXml` | TransferExportService | — |
| `Bind` | PlayerIdentityBinder | POST `/identities` |
| `GetAsync` | IPlayerIdentityStore | TransferExportService |
| `ScoreKnownIdentity` | MatchScorer | BuildAsync |
| `ScoreNames` | MatchScorer | — |
| `SearchTeamsAsync` | IFootballDataProvider | GET `/teams` |
| `GetPlayersByTeamAsync` / `SearchPlayersAsync` | providers | GET `/players` |
| `GetTransfersByTeamAsync` / `GetTransfersByPlayerAsync` | providers | GET `/transfers`, export |
| `GetJsonAsync` | ResilientHttp | providers |
| `ExportClubChanges` | EditorXmlExporter | export XML |
| `useProviders` | App.jsx | ReviewPage, XmlPage |
