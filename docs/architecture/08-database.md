# 08 — Banco de dados e dados estáticos

Há **dois** armazéns: SQLite (janela publicada, revisões, cópias do jogo, identidades, matches, cache HTTP, cursors) e JSON FMME (clubes/nações). Não há SQL files, views, procedures, triggers, migrations EF. O schema novo é `CREATE TABLE IF NOT EXISTS` em `SqliteStore.Ensure`, não EF.

---

## SQLite (runtime)

| Item | Valor | Confiança |
|---|---|---|
| Engine | SQLite via EF Core 8 | CONFIRMADA |
| Path | `%LOCALAPPDATA%\FmMarketUpdater\app.db` | CONFIRMADA |
| Criação | `AppSchema.Ensure` no startup (`EnsureCreated` + migração PK + `CREATE TABLE IF NOT EXISTS`) | CONFIRMADA `Program.cs` |
| Migrations EF | Nenhuma pasta / `dotnet ef` | CONFIRMADA ausência |

### Tabela `player_identities`

Mapeamento EF em `SqliteStore.cs`.

| Coluna | Tipo CLR | Constraint |
|---|---|---|
| `Source` | `string` | PK composto, max 40 |
| `ExternalPlayerId` | `string` | PK composto, max 80 |
| `FmPlayerShortId` | `long` | — |
| `DisplayName` | `string?` | MaxLength 200 |

Sem unique em `FmPlayerShortId` (o mesmo UID FM pode existir em várias fontes).

Migração: se a tabela antiga tiver `ApiFootballPlayerId` e não tiver `Source`, copia para `api-football` + `CAST(ApiFootballPlayerId AS TEXT)` e troca o nome da tabela. CONFIRMADO `PlayerIdentitySchema.Ensure`.

Classificação: **específica**, **crítica** (identidade conhecida fecha o candidato; Confirm grava de novo).

### Tabelas novas

| Tabela | PK | Uso |
|---|---|---|
| `fm_players` | `ShortId` | Catálogo FM para matching |
| `player_matches` | `MatchKey` | Review (score, fatores, Confirmed/Rejected) |
| `http_cache` | `Provider` + `CacheKey` | Corpo JSON + `ExpiresAt` |
| `sync_cursors` | `Source` + `ScopeKind` + `ScopeId` | `LastSyncAt` |
| `window_slots` | `Kind` (`period`, `resume`, `staging`, `published`) | período, retoma e estado da publicação |
| `window_rows` | `Kind` + `RowId` | movimentos da janela; índice `(Kind, PlayerNameNorm)` |
| `saved_reviews` | `Id` | até 5 revisões do publicado |
| `saved_review_rows` | `ReviewId` + `RowId` | faixa `xml` ou `incomplete` |
| `saved_databases` | `Id` | até 5 cópias extraídas do `fm.exe` |
| `saved_database_players` | `DatabaseId` + `RowId` | censo de pessoas |
| `saved_database_clubs` | `DatabaseId` + `RowId` | censo de clubes |

### Componente → Método → Query → Tabela

| Componente | Método | Operação EF | Tabela |
|---|---|---|---|
| `SqlitePlayerIdentityStore` | `GetAsync` | `FirstOrDefaultAsync` Source+ExternalPlayerId | `player_identities` |
| `SqlitePlayerIdentityStore` | `GetAllAsync` | `ToListAsync` | `player_identities` |
| `SqlitePlayerIdentityStore` | `UpsertAsync` | `FindAsync` + `Add` ou update | `player_identities` |
| `SqlitePlayerIdentityStore` | `DeleteAsync` | `FindAsync` + `Remove` | `player_identities` |
| `SqliteFmPlayerCatalog` | Get/Search/Upsert | EF | `fm_players` |
| `SqlitePlayerMatchStore` | Query/Upsert | EF | `player_matches` |
| `SqliteHttpCache` | Get/Set | EF + TTL | `http_cache` |
| `SqliteSyncCursorStore` | Get/Set | EF | `sync_cursors` |
| `SqlitePublishedWindowStore` | Query/Replace | SQL cru | `window_slots`, `window_rows` |
| `SqliteReviewStore` | Insert/Read/Delete | SQL cru | `saved_reviews`, `saved_review_rows` |
| `SqliteSavedDatabaseStore` | Insert/Browse/Delete | SQL cru | `saved_databases` e filhos |
| `AppSchema` | `Ensure` | `EnsureCreated` + SQL cru | todas |

Cache HTTP genérico está em `http_cache` (TTL por tipo de path). iSports ainda cacheia o dump `/transfer` **em memória** além do cache HTTP.

---

## Catálogos JSON (não são SGBD)

Local: `src/FmMarketUpdater.Core/Data/mapping/`

| Ficheiro | Entradas | Classificação |
|---|---|---|
| `club.json` | 90764 | **crítico** |
| `nation.json` | 226 | health + `/nations` |
| `competition.json` | 1825 | nome e id; sem país, tipo ou gênero. Sem consumidores na API |

Parser: `JsonNameMapCatalog.TryReadId` aceita number ou string.

O vetor de competições do `fm.exe` (slot `+0x100` da mesma tabela de catálogos) é que traz nome curto, nome completo, país, continente, tipo e gênero. Na build medida são 8223 objetos `COMP`. O id `Premier League` do JSON (`13109924`) é a liga de Gana; a inglesa é o id `11`. A sonda está em `tools/FmPeopleCensus --competitions`. Detalhe em [`database-map.md`](../database-map.md).

`ResolveMappingDirectory` procura, nesta ordem:

1. `{BaseDirectory}/Data/mapping`
2. `{BaseDirectory}/mapping`
3. `{BaseDirectory}/../../../Data/mapping`
4. `{BaseDirectory}/../../../../FmMarketUpdater.Core/Data/mapping`

---

## O que não existe

- Views, stored procedures, functions, triggers
- Schemas SQL versionados além da migração one-shot
- Catálogo XML do PGE (pessoas importadas do Editor)
- Migrations EF versionadas
