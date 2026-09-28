# Índice — Database / dados

| Recurso | Tipo | Componentes | Operações |
|---|---|---|---|
| `player_identities` | Tabela SQLite | SqlitePlayerIdentityStore, POST/GET/DELETE /identities | SELECT/UPSERT/DELETE |
| `fm_players` | Tabela SQLite | SqliteFmPlayerCatalog, matching | SELECT/UPSERT |
| `player_matches` | Tabela SQLite | SqlitePlayerMatchStore, review | SELECT/UPSERT |
| `http_cache` | Tabela SQLite | SqliteHttpCache, ResilientHttp | GET/SET + TTL |
| `sync_cursors` | Tabela SQLite | SqliteSyncCursorStore | lastSync |
| `window_slots` / `window_rows` | Tabelas SQLite | SqlitePublishedWindowStore | period, resume, staging, published |
| `saved_reviews` / `saved_review_rows` | Tabelas SQLite | SqliteReviewStore | até 5 revisões |
| `saved_databases` + players/clubs | Tabelas SQLite | SqliteSavedDatabaseStore | até 5 cópias do fm.exe |
| `%LOCALAPPDATA%/FmMarketUpdater/app.db` | Ficheiro SQLite | AppDbContext | criar se não existe |
| `Data/mapping/club.json` | JSON estático | JsonNameMapCatalog, /health, /clubs, TransferExportService, testes | leitura no ctor |
| `Data/mapping/nation.json` | JSON estático | INationCatalog, /health, /nations | leitura no ctor |
| `Data/mapping/competition.json` | JSON estático | ICompetitionCatalog (só DI) | nome e id; sem país nem tipo |
| Vetor `COMP` do fm.exe | memória, slot `+0x100` | `tools/FmPeopleCensus --competitions` | nome, país, continente, tipo, gênero |
| `PlayerIdentity` / `PlayerIdentityRow` | Modelo | store ↔ domínio | Source + ExternalPlayerId |
| Cache memória iSports | processo | ISportsProvider | dump `/transfer`, TTL minutos (além do SQLite) |

Sem views, FKs, índices extra, procedures, triggers, migrations EF.
