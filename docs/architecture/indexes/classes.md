# Índice — Classes / records / interfaces

| Classe | Responsabilidade | Arquivo |
|---|---|---|
| `ExportFromTransfersRequest` | Body export (`Source`, `TeamId`/`PlayerId` JsonElement) | `Program.cs` |
| `UpsertIdentityRequest` | Body identidades (legado + novo) | `Program.cs` |
| `IFootballDataProvider` | Porta de mercado (`Source`, IDs string) | `Contracts.cs` |
| `IFootballDataRouter` | Lista / resolve fonte | `Contracts.cs` |
| `FootballDataRouter` | Default = primeira configurada na ordem api-football → bzzoiro → sportmonks → isports → transfermarkt | `FootballDataRouter.cs` |
| `PlayerIdentityBinder` | `source` + `externalPlayerId` | `PlayerIdentityBinder.cs` |
| `FootballSources` | Constantes de fonte | `Models.cs` |
| `FootballProviderInfo` | DTO `/providers` | `Models.cs` |
| `ExternalPlayer` / `ExternalClub` / `ExternalTransfer` | IDs string + Source | `Models.cs` |
| `PlayerIdentity` | Source + ExternalPlayerId + FM short | `Models.cs` |
| `ApiFootballOptions` / `BzzoiroOptions` / `SportmonksOptions` / `ISportsOptions` / `TransfermarktOptions` | Config | cada provider |
| `ApiFootballProvider` | Adapter oficial | `ApiFootballProvider.cs` |
| `BzzoiroProvider` | Adapter oficial (feed atual) | `BzzoiroProvider.cs` |
| `SportmonksProvider` | Adapter Free | `SportmonksProvider.cs` |
| `ISportsProvider` | Adapter trial | `ISportsProvider.cs` |
| `TransfermarktProvider` | Adapter wrapper | `TransfermarktProvider.cs` |
| `ResilientHttp` / `FootballJson` | HTTP/JSON | `Infrastructure/Http/` |
| `PlayerIdentitySchema` | EnsureCreated + migração PK | `SqliteStore.cs` |
| `PlayerIdentityRow` | PK composta | `SqliteStore.cs` |
