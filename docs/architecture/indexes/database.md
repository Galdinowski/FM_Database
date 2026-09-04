# Índice — Database / dados

| Recurso | Tipo | Componentes | Operações |
|---|---|---|---|
| `player_identities` | Tabela SQLite | SqlitePlayerIdentityStore, POST/GET/DELETE /identities | SELECT/UPSERT/DELETE |
| `fm_players` | Tabela SQLite | SqliteFmPlayerCatalog, matching | SELECT/UPSERT |
| `player_matches` | Tabela SQLite | SqlitePlayerMatchStore, review | SELECT/UPSERT |
| `http_cache` | Tabela SQLite | SqliteHttpCache, ResilientHttp | GET/SET + TTL |
| `sync_cursors` | Tabela SQLite | SqliteSyncCursorStore | lastSync |
| `%LOCALAPPDATA%/FmMarketUpdater/app.db` | Ficheiro SQLite | AppDbContext | criar se não existe |
| `Data/mapping/club.json` | JSON estático | JsonNameMapCatalog, /health, /clubs, TransferExportService, testes | leitura no ctor |
| `Data/mapping/nation.json` | JSON estático | INationCatalog, /health, /nations | leitura no ctor |
| `Data/mapping/competition.json` | JSON estático | ICompetitionCatalog (só DI) | sem query de negócio |
| `PlayerIdentity` / `PlayerIdentityRow` | Modelo | store ↔ domínio | Source + ExternalPlayerId |
| Cache memória iSports | processo | ISportsProvider | dump `/transfer`, TTL minutos (além do SQLite) |

Sem views, FKs, índices extra, procedures, triggers, migrations EF.
