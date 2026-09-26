# Índice — Dependencies

| Origem | Destino | Tipo | Confiança | Risco |
|---|---|---|---|---|
| FmMarketUpdater.Api | FmMarketUpdater.Core | ProjectReference | CONFIRMADA | ALTO |
| FmMarketUpdater.Core.Tests | FmMarketUpdater.Core | ProjectReference | CONFIRMADA | MÉDIO |
| frontend | Api HTTP | Runtime | CONFIRMADA | ALTO |
| Program | AddFmMarketUpdater | DI | CONFIRMADA | ALTO |
| Program | IClubCatalog / INationCatalog | DI | CONFIRMADA | MÉDIO |
| Program | IFootballDataRouter | DI | CONFIRMADA | ALTO |
| TransferExportService | IFootballDataRouter | ctor | CONFIRMADA | ALTO |
| Program | IPlayerIdentityStore | DI | CONFIRMADA | ALTO |
| Program | IEditorXmlExporter | DI | CONFIRMADA | ALTO |
| Program | ITransferExportService | DI | CONFIRMADA | CRÍTICO |
| Program | NameNormalizer | estático | CONFIRMADA | ALTO |
| Program | AppDbContext | service locator startup | CONFIRMADA | MÉDIO |
| TransferExportService | IFootballDataProvider | — (via router) | CONFIRMADA | — |
| ApiFootballProvider | API-Football | HTTP | CONFIRMADA | ALTO |
| SportmonksProvider | Sportmonks v3 | HTTP | CONFIRMADA | ALTO |
| BzzoiroProvider | Bzzoiro Sports Data | HTTP | CONFIRMADA | ALTO |
| ISportsProvider | iSports | HTTP | CONFIRMADA | MÉDIO |
| TransfermarktProvider | transfermarkt-api REST | HTTP | CONFIRMADA | MÉDIO |
| IFootballDataProvider | 5 adapters | DI Transient | CONFIRMADA | ALTO |
| TransferExportService | IClubCatalog | ctor | CONFIRMADA | CRÍTICO |
| TransferExportService | IPlayerIdentityStore | ctor | CONFIRMADA | ALTO |
| TransferExportService | IEditorXmlExporter | ctor | CONFIRMADA | ALTO |
| TransferExportService | MatchScorer | ctor | CONFIRMADA | MÉDIO |
| JsonNameMapCatalog | NameNormalizer | estático | CONFIRMADA | ALTO |
| JsonNameMapCatalog | FmId | estático | CONFIRMADA | ALTO |
| JsonNameMapCatalog | club/nation/competition.json | filesystem | CONFIRMADA | CRÍTICO |
| ApiFootballProvider | API-Football | HTTP | CONFIRMADA | ALTO |
| ApiFootballProvider | ApiFootballOptions | IOptions | CONFIRMADA | ALTO |
| EditorXmlExporter | FmEditorConstants | estático | CONFIRMADA | ALTO |
| SqlitePlayerIdentityStore | AppDbContext | ctor | CONFIRMADA | ALTO |
| AppDbContext | SQLite app.db | EF | CONFIRMADA | ALTO |
| IClubCatalog | JsonNameMapCatalog (club) | DI Singleton | CONFIRMADA | CRÍTICO |
| INationCatalog | JsonNameMapCatalog (nation) | DI Singleton | CONFIRMADA | BAIXO |
| ICompetitionCatalog | JsonNameMapCatalog (competition) | DI Singleton | CONFIRMADA | BAIXO (sem uso) |
| IFootballDataProvider | 5 adapters | DI Transient | CONFIRMADA | ALTO |
| Infrastructure.* | Application contracts | implements | CONFIRMADA | MÉDIO |
| Application | Domain | using | CONFIRMADA | BAIXO |
| Application | Infrastructure | — | CONFIRMADA ausência | — |
| ReviewPage | GET /providers | HTTP | CONFIRMADA | MÉDIO |
| ReviewPage | POST /export/from-transfers | HTTP | CONFIRMADA | CRÍTICO |
| ReviewPage | POST /identities | HTTP | CONFIRMADA | ALTO |
| XmlPage | POST /export/from-transfers | HTTP | CONFIRMADA | CRÍTICO |
