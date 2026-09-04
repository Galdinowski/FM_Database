# 08 — Banco de dados e dados estáticos

Há **dois** armazéns: SQLite (identidades, jogadores FM, matches, cache HTTP, cursors) e JSON FMME (clubes/nações). Não há SQL files, views, procedures, triggers, migrations EF.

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
| `AppSchema` | `Ensure` | `EnsureCreated` + SQL cru | todas |

Cache HTTP genérico está em `http_cache` (TTL por tipo de path). iSports ainda cacheia o dump `/transfer` **em memória** além do cache HTTP.

---

## Catálogos JSON (não são SGBD)

Local: `src/FmMarketUpdater.Core/Data/mapping/`

| Ficheiro | Entradas | Classificação |
|---|---|---|
| `club.json` | 90764 | **crítico** |
| `nation.json` | 226 | health + `/nations` |
| `competition.json` | 1825 | carregado; **sem consumidores** |

Parser: `JsonNameMapCatalog.TryReadId` aceita number ou string.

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
