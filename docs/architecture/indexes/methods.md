# Índice — Methods

Chamadores = `src/` e `frontend/src/`. “—” = sem chamador de produção.

| Método | Classe | Chamadores |
|---|---|---|
| `AddFmMarketUpdater` | ServiceCollectionExtensions | Program |
| `Ensure` | PlayerIdentitySchema | Program startup |
| `Describe` / `Resolve` / `DefaultSource` | FootballDataRouter | Program, TransferExportService |
| `BuildFromTeamTransfersAsync` | TransferExportService | POST `/export/from-transfers` |
| `BuildFromPlayerTransfersAsync` | TransferExportService | POST `/export/from-transfers` |
| `ExportConfirmedAsync` | TransferExportService | POST `/export/confirmed` |
| `BuildXml` | TransferExportService | — |
| `SyncTeamAsync` / `SyncPlayerAsync` | PlayerMatchService | POST `/sync/transfers` |
| `ConfirmAsync` / `RejectAsync` / `AssignUidAsync` | PlayerMatchService | POST `/matches/*` |
| `Validate` | ChangeSetValidator | TransferExportService |
| `Bind` | PlayerIdentityBinder | POST `/identities` |
| `ScoreKnownIdentity` / `ScorePlayer` / `Select` | MatchScorer | PlayerMatchService |
| `SearchTeamsAsync` | IFootballDataProvider | GET `/teams` |
| `GetPlayersByTeamAsync` / `SearchPlayersAsync` | providers | GET `/players` |
| `GetTransfersByTeamAsync` / `GetTransfersByPlayerAsync` | providers | GET `/transfers`, export |
| `GetJsonAsync` | ResilientHttp | providers |
| `ExportClubChanges` | EditorXmlExporter | export XML |
| `useProviders` | App.jsx | ReviewPage, XmlPage |
