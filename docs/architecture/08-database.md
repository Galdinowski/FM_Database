# 08 — Banco de dados e dados estáticos

Há **dois** armazéns: SQLite (identidades) e JSON FMME (catálogo). Não há SQL files, views, procedures, triggers, migrations.

---

## SQLite (runtime)

| Item | Valor | Confiança |
|---|---|---|
| Engine | SQLite via EF Core 8 | CONFIRMADA |
| Path | `Path.Combine(SpecialFolder.LocalApplicationData, "FmMarketUpdater", "app.db")` | CONFIRMADA |
| Path Windows típico | `%LOCALAPPDATA%\FmMarketUpdater\app.db` | INFERIDA (pasta especial) |
| Criação | `db.Database.EnsureCreated()` no startup | CONFIRMADA `Program.cs` L22–26 |
| Migrations | Nenhuma pasta / `dotnet ef` | CONFIRMADA ausência |
| `.gitignore` | `app.db` | CONFIRMADA |

### Tabela `player_identities`

Mapeamento EF em `SqliteStore.cs` L15–22.

| Coluna | Tipo CLR | Constraint |
|---|---|---|
| `ApiFootballPlayerId` | `int` | PK |
| `FmPlayerShortId` | `long` | — |
| `DisplayName` | `string?` | MaxLength 200 |

Sem índices extra, sem FK, sem unique em `FmPlayerShortId` (o mesmo UID FM pode ser gravado em vários api ids). CONFIRMADO pelo modelo.

Classificação: **específica**, **crítica** (sem ela o export de transfers não gera XML).

### Entidade / row / domínio

```text
PlayerIdentityRow (EF)
    ↔ PlayerIdentity (Domain record)
```

Conversão em `SqlitePlayerIdentityStore` L42–76.

### Componente → Método → Query → Tabela

| Componente | Método | Operação EF | Tabela |
|---|---|---|---|
| `SqlitePlayerIdentityStore` | `GetByApiIdAsync` L42 | `Identities.AsNoTracking().FirstOrDefaultAsync` | `player_identities` |
| `SqlitePlayerIdentityStore` | `GetAllAsync` L51 | `ToListAsync` | `player_identities` |
| `SqlitePlayerIdentityStore` | `UpsertAsync` L57 | `FindAsync` + `Add` ou update + `SaveChangesAsync` | `player_identities` |
| `Program` startup | `EnsureCreated` L25 | cria schema se não existir | `player_identities` + metadados EF |

### Tabela → componentes

```text
player_identities
    ↓
SqlitePlayerIdentityStore
    ↓
    ├── GET/POST /identities
    └── TransferExportService.BuildAsync (GetByApiIdAsync)
            ↓
        frontend ReviewPage / XmlPage (indireto)
```

Não há cache de responses API-Football nesta base (o plano previa; código não tem). CONFLITO DOC.

---

## Catálogos JSON (não são SGBD)

Local: `src/FmMarketUpdater.Core/Data/mapping/`

| Ficheiro | Entradas (contagem de chaves) | Forma | Classificação |
|---|---|---|---|
| `club.json` | 90764 | `"Nome (men\|women)": id` — id number **ou** string longa | **crítico**, partilhado (API + export + testes) |
| `nation.json` | 226 | `"Nome": shortId` número | partilhado (health + `/nations`); export **não** usa |
| `competition.json` | 1825 | `"Nome": id` número | carregado no DI; **sem consumidores** |

`NOTICE.txt`: copiados do FMME (`mapping_codes`), IDs da primeira DB FM26; validar contra 2620. Proveniência CONFIRMADA pelo ficheiro; validade 2620 = DESCONHECIDA no código.

Parser: `JsonNameMapCatalog.TryReadId` aceita number ou string. Clubes femininos no sample usam strings longas; testes usam City short 679 / long `2916282794663`.

Classificação JSON: **legado/externo** (terceiro — FMME), **crítico** para clubes.

### Componente → método → “query” → ficheiro

```text
JsonNameMapCatalog.ctor
    → File.OpenRead + JsonDocument
    → club.json | nation.json | competition.json

JsonNameMapCatalog.Resolve / ResolveByShortId / All
    → dicionários em memória (já não lê disco)
```

`ResolveMappingDirectory` (L110–127) procura, nesta ordem:

1. `{BaseDirectory}/Data/mapping`
2. `{BaseDirectory}/mapping`
3. `{BaseDirectory}/../../../Data/mapping`
4. `{BaseDirectory}/../../../../FmMarketUpdater.Core/Data/mapping`

Primeiro que contiver `club.json` ganha. Se nenhum: `DirectoryNotFoundException`. Carga **dinâmica por path**, não por DI string de tipo. CONFIRMADO.

---

## O que não existe

- Views, stored procedures, functions, triggers
- Schemas SQL versionados
- Repositório genérico
- Tabela de matches, cache, lastSync, changeset
- Catálogo de jogadores FM persistido

O plano §7–9 descreve essas tabelas. **Não estão no código.**
