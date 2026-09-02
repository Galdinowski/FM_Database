# 08 — Banco de dados e dados estáticos

Há **dois** armazéns: SQLite (identidades) e JSON FMME (catálogo). Não há SQL files, views, procedures, triggers, migrations EF.

---

## SQLite (runtime)

| Item | Valor | Confiança |
|---|---|---|
| Engine | SQLite via EF Core 8 | CONFIRMADA |
| Path | `%LOCALAPPDATA%\FmMarketUpdater\app.db` | CONFIRMADA |
| Criação | `PlayerIdentitySchema.Ensure` no startup (`EnsureCreated` + migração one-shot) | CONFIRMADA `Program.cs` |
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

Classificação: **específica**, **crítica** (sem ela o export de transfers não gera XML).

### Componente → Método → Query → Tabela

| Componente | Método | Operação EF | Tabela |
|---|---|---|---|
| `SqlitePlayerIdentityStore` | `GetAsync` | `FirstOrDefaultAsync` Source+ExternalPlayerId | `player_identities` |
| `SqlitePlayerIdentityStore` | `GetAllAsync` | `ToListAsync` | `player_identities` |
| `SqlitePlayerIdentityStore` | `UpsertAsync` | `FindAsync` + `Add` ou update | `player_identities` |
| `PlayerIdentitySchema` | `Ensure` | `EnsureCreated` + SQL cru se schema antigo | `player_identities` |

Não há cache de responses API-Football/Sportmonks/Transfermarkt nesta base. iSports cacheia o dump de `/transfer` **em memória** no provider (não SQLite).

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
- Tabela de matches, cache HTTP persistente, lastSync, changeset
- Catálogo de jogadores FM persistido
