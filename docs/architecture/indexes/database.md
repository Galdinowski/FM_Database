# Índice — Database / dados

| Recurso | Tipo | Componentes | Operações |
|---|---|---|---|
| `player_identities` | Tabela SQLite | SqlitePlayerIdentityStore, PlayerIdentitySchema, TransferExportService, POST/GET /identities | SELECT PK composta, SELECT all, INSERT/UPDATE |
| `%LOCALAPPDATA%/FmMarketUpdater/app.db` | Ficheiro SQLite | AppDbContext | criar se não existe |
| `Data/mapping/club.json` | JSON estático | JsonNameMapCatalog, /health, /clubs, TransferExportService, testes | leitura no ctor |
| `Data/mapping/nation.json` | JSON estático | INationCatalog, /health, /nations | leitura no ctor |
| `Data/mapping/competition.json` | JSON estático | ICompetitionCatalog (só DI) | sem query de negócio |
| `PlayerIdentity` / `PlayerIdentityRow` | Modelo | store ↔ domínio | Source + ExternalPlayerId |
| Cache memória iSports | processo | ISportsProvider | dump `/transfer`, TTL minutos |

Sem views, FKs, índices extra, procedures, triggers, migrations EF.
