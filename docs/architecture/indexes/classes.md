# Índice — Classes / records / interfaces

| Classe | Componente | Responsabilidade | Dependências | Arquivo |
|---|---|---|---|---|
| `ExportXmlChange` | Api DTO | Linha de change HTTP | — | `Program.cs` L163 |
| `ExportXmlRequest` | Api DTO | Body `/export/xml` | ExportXmlChange | `Program.cs` L165 |
| `ExportFromTransfersRequest` | Api DTO | Body `/export/from-transfers` | — | `Program.cs` L167 |
| `ServiceCollectionExtensions` | Composition | `AddFmMarketUpdater` | Infra + Application | `ServiceCollectionExtensions.cs` |
| `INameMapCatalog` | Contrato | All / Resolve / ResolveByShortId | Domain | `Contracts.cs` L5 |
| `IClubCatalog` | Contrato | Catálogo clubes | INameMapCatalog | `Contracts.cs` L13 |
| `INationCatalog` | Contrato | Catálogo nações | INameMapCatalog | `Contracts.cs` L17 |
| `ICompetitionCatalog` | Contrato | Catálogo competições (órfão) | INameMapCatalog | `Contracts.cs` L21 |
| `IEditorXmlExporter` | Contrato | Export XML | ClubChange | `Contracts.cs` L25 |
| `IFootballDataProvider` | Contrato | Dados de mercado | Domain External* | `Contracts.cs` L30 |
| `IPlayerIdentityStore` | Contrato | Identidades | PlayerIdentity | `Contracts.cs` L39 |
| `ITransferExportService` | Contrato | Build XML a partir de transfers | TransferExportResult | `Contracts.cs` L58 |
| `TransferExportItem` | DTO app | Linha de resultado | Domain + Match | `Contracts.cs` L46 |
| `TransferExportResult` | DTO app | xml + items | TransferExportItem | `Contracts.cs` L54 |
| `TransferExportService` | Serviço | Implementa export | 5 deps ctor | `TransferExportService.cs` |
| `MatchScorer` | Serviço | Scoring | NameNormalizer | `MatchScorer.cs` |
| `NameNormalizer` | Static | Normalize / Tokens | — | `NameNormalizer.cs` |
| `NamedFmEntity` | Domain | Nome + FmId + género | FmId | `Models.cs` L3 |
| `ExternalPlayer` | Domain | Jogador API | — | `Models.cs` L5 |
| `ExternalClub` | Domain | Clube API | — | `Models.cs` L13 |
| `ExternalTransfer` | Domain | Transferência API | ExternalClub | `Models.cs` L15 |
| `PlayerIdentity` | Domain | API id ↔ FM short id | — | `Models.cs` L23 |
| `ClubChange` | Domain | Player + from + to | FmId | `Models.cs` L28 |
| `MatchStatus` | Enum | NoMatch/Review/Confirmed/Rejected | — | `Models.cs` L33 |
| `MatchFactor` | Domain | Fator de score | — | `Models.cs` L41 |
| `PlayerMatchResult` | Domain | Resultado match | MatchFactor | `Models.cs` L43 |
| `FmId` | Value object | Short/Long Fermat | — | `FmId.cs` |
| `FmEditorConstants` | Static | Constantes XML | — | `FmEditorConstants.cs` |
| `ApiFootballOptions` | Options | BaseUrl + ApiKey | — | `ApiFootballProvider.cs` L9 |
| `ApiFootballProvider` | Adapter | HTTP + parse | IFootballDataProvider | `ApiFootballProvider.cs` L16 |
| `EditorXmlExporter` | Adapter | XML string | IEditorXmlExporter | `EditorXmlExporter.cs` |
| `JsonNameMapCatalog` | Adapter | 3 interfaces de catálogo | JSON files | `JsonNameMapCatalog.cs` |
| `AppDbContext` | EF | DbSet Identities | PlayerIdentityRow | `SqliteStore.cs` L7 |
| `PlayerIdentityRow` | EF entity | Colunas SQLite | — | `SqliteStore.cs` L26 |
| `SqlitePlayerIdentityStore` | Adapter | Store | AppDbContext | `SqliteStore.cs` L33 |
| `FmIdTests` | Test | Fermat | FmId | `CatalogAndXmlTests.cs` |
| `NameNormalizerTests` | Test | Normalize | NameNormalizer | `CatalogAndXmlTests.cs` |
| `ClubCatalogTests` | Test | Resolve clubes | JsonNameMapCatalog | `CatalogAndXmlTests.cs` |
| `EditorXmlExporterTests` | Test | XML shape | EditorXmlExporter | `CatalogAndXmlTests.cs` |
