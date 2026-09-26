# 10 — Configuração e dependências dinâmicas

## Ficheiros de configuração

| Ficheiro | Papel |
|---|---|
| `src/FmMarketUpdater.Api/appsettings.json` | Logging, `AllowedHosts=*`, fontes, `Matching`, `HttpCache` |
| `src/FmMarketUpdater.Api/appsettings.Development.json` | Chaves vazias + `Transfermarkt:Enabled=false` |
| `src/FmMarketUpdater.Api/Properties/launchSettings.json` | URLs 5107 / 7139, `ASPNETCORE_ENVIRONMENT=Development` |
| `frontend/vite.config.js` | porta 5173 + proxy |
| `frontend/package.json` | scripts `dev` / `build` / `preview` |
| `.gitignore` | ignora `app.db`, build artifacts |

Não há `appsettings.Production.json`, user-secrets no repo, feature flags, nem `launchSettings` do frontend.

## Environment variables

| Variável | Uso | Confiança |
|---|---|---|
| `ApiFootball__ApiKey` | BYOK API-Football | PROVÁVEL (convenção Options) |
| `Bzzoiro__ApiToken` | BYOK Bzzoiro football free | CONFIRMADA Options |
| `Sportmonks__ApiToken` | BYOK Sportmonks Free | PROVÁVEL |
| `ISports__ApiKey` | BYOK iSports trial | PROVÁVEL |
| `Transfermarkt__Enabled` / `Transfermarkt__BaseUrl` | Liga o wrapper REST | CONFIRMADA Options |
| `ASPNETCORE_ENVIRONMENT` | launchSettings Development | CONFIRMADA |
| `Sqlite__DataSource` | Path do `app.db` (omissão: `%LOCALAPPDATA%\FmMarketUpdater\app.db`) | CONFIRMADA |

`SpecialFolder.LocalApplicationData` define o path do SQLite — não é env var, é pasta do OS.

## Options / DI

Registo em `ServiceCollectionExtensions.AddFmMarketUpdater`. Ver tabela Interface → Impl em [04-dependencies.md](04-dependencies.md).

`ApiFootballOptions.SectionName = "ApiFootball"`. `BzzoiroOptions.SectionName = "Bzzoiro"` (token no header `Authorization: Token`).

HttpClient factory aplica BaseUrl e, na API-Football / Bzzoiro, o header da chave. Tokens Sportmonks/iSports vão na query por pedido (não no DefaultRequestHeaders), para o log de 429 poder cortar a query.

## Carga dinâmica (não aparece no grafo estático de tipos)

### 1. Resolução de pasta mapping

`JsonNameMapCatalog.ResolveMappingDirectory` escolhe o primeiro diretório existente com `club.json`. Dependência **baseada em filesystem + string paths**, não em tipo.

Risco: testes vs Api vs publish podem resolver pastas diferentes. Os três csproj copiam os JSON para output para reduzir isso.

### 2. Schema JSON heterogéneo

IDs podem ser number ou string (`TryReadId`). Nomes das propriedades **são** as chaves de negócio (nome do clube/nação/competição). Não há lista tipada.

### 3. `FmId.FromRaw`

Decisão short vs long em runtime pelo valor numérico. Config implícita = constante Fermat.

### 4. Ensure + migração de identidades

`PlayerIdentitySchema.Ensure`: `EnsureCreated` e, se a tabela antiga tiver `ApiFootballPlayerId`, SQL one-shot para PK composta.

## O que **não** foi encontrado

| Mecanismo | Presente? |
|---|---|
| Feature flags | Não |
| Reflection / `Activator.CreateInstance` de plugins | Não |
| AssemblyLoad / MEF | Não |
| Service locator além de `GetRequiredService` no startup (DbContext) | Só esse scope |
| Routing por string de classe | Não |
| Factories genéricas / registries de plugin | Não |

O `GetRequiredService<AppDbContext>` em `Program.cs` L24 é service locator pontual de startup. CONFIRMADO.

## CORS

Origens: `http://localhost:5173`, `http://127.0.0.1:5173`. Any header, any method. `Program.cs` L11–17.

## Portas (dev)

| Processo | Porta | Fonte |
|---|---|---|
| API http | 5107 | launchSettings + vite proxy + `.http` |
| API https | 7139 | launchSettings |
| IIS Express | 28319 / ssl 44362 | launchSettings |
| Vite | 5173 | vite.config.js |
