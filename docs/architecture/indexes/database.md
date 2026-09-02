# Índice — Database / dados

| Recurso | Tipo | Componentes | Operações |
|---|---|---|---|
| `player_identities` | Tabela SQLite | SqlitePlayerIdentityStore, Program EnsureCreated, TransferExportService (via store), POST/GET /identities | SELECT by PK, SELECT all, INSERT/UPDATE |
| `%LOCALAPPDATA%/FmMarketUpdater/app.db` | Ficheiro SQLite | AppDbContext | criar se não existe |
| `Data/mapping/club.json` | JSON estático | JsonNameMapCatalog (IClubCatalog), /health, /clubs, TransferExportService, testes | leitura no ctor; lookup memória |
| `Data/mapping/nation.json` | JSON estático | INationCatalog, /health, /nations | leitura no ctor |
| `Data/mapping/competition.json` | JSON estático | ICompetitionCatalog (só DI) | leitura no ctor; **sem query de negócio** |
| `PlayerIdentity` / `PlayerIdentityRow` | Modelo | store ↔ domínio | map 1:1 |
| EF `OnModelCreating` | Schema | AppDbContext | PK + MaxLength 200 |

Sem views, FKs, índices extra, procedures, triggers, migrations.
