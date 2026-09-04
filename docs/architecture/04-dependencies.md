# 04 — Dependências

Relações abaixo são **CONFIRMADAS** por `ProjectReference`, `using`, injeção ou `fetch`, salvo nota.

## Projeto → Projeto

```text
FmMarketUpdater.Api                → FmMarketUpdater.Core
FmMarketUpdater.Core.Tests         → FmMarketUpdater.Core
frontend (npm)                     → FmMarketUpdater.Api   (HTTP em runtime, não compile-time)
FmMarketUpdater.Core               → (nenhum projeto da solution)
```

Não há `ProjectReference` inverso. Sem ciclo de projeto.

## Pacote → Pacote (declarado)

### Api

- `Microsoft.AspNetCore.OpenApi` 8.0.11
- `Swashbuckle.AspNetCore` 6.6.2
- Framework reference `Microsoft.AspNetCore.App` (IMPLÍCITO no SDK Web)

### Core

- `Microsoft.EntityFrameworkCore.Sqlite` 8.0.11
- `Microsoft.Extensions.Http` 8.0.1
- `Microsoft.Extensions.Configuration.Binder` 8.0.2
- `Microsoft.Extensions.Options.ConfigurationExtensions` 8.0.0

EF puxa o restante do EF Core (transitivo; não listado no csproj).

### Tests

- `xunit` 2.5.3
- `xunit.runner.visualstudio` 2.5.3
- `Microsoft.NET.Test.Sdk` 17.8.0
- `coverlet.collector` 6.0.0

### frontend

- `react`, `react-dom` ^18.3.1
- `vite` ^5.4.11, `@vitejs/plugin-react` ^4.3.4

## Namespace → Namespace (Core)

| Origem | Destino | Tipo |
|---|---|---|
| `FmMarketUpdater.Core` (DI) | Application, Infrastructure.*, Domain | composição |
| `FmMarketUpdater.Core.Application` | `FmMarketUpdater.Core.Domain` | uso direto |
| `FmMarketUpdater.Core.Infrastructure.Mapping` | Application + Domain | implementação + `NameNormalizer` |
| `FmMarketUpdater.Core.Infrastructure.Http` | Application + Domain | helpers |
| `FmMarketUpdater.Core.Infrastructure.ApiFootball` | Application + Domain | implementação |
| `FmMarketUpdater.Core.Infrastructure.Sportmonks` | Application + Domain | implementação |
| `FmMarketUpdater.Core.Infrastructure.ISports` | Application + Domain | implementação |
| `FmMarketUpdater.Core.Infrastructure.Transfermarkt` | Application + Domain | implementação |
| `FmMarketUpdater.Core.Infrastructure.FmXml` | Application + Domain | implementação |
| `FmMarketUpdater.Core.Infrastructure.Persistence` | Application + Domain | implementação |
| `FmMarketUpdater.Core.Domain` | — | sem deps internas |

Application **não** tem `using` de Infrastructure. CONFIRMADO.

## Interface → Implementação

| Interface | Implementação | Lifetime | Ficheiro DI |
|---|---|---|---|
| `IClubCatalog` | `JsonNameMapCatalog` instância `kind=club` | Singleton | `ServiceCollectionExtensions.cs` L21 |
| `INationCatalog` | `JsonNameMapCatalog` instância `kind=nation` | Singleton | L22 |
| `ICompetitionCatalog` | `JsonNameMapCatalog` instância `kind=competition` | Singleton | L23 |
| `IEditorXmlExporter` | `EditorXmlExporter` | Singleton | L24 |
| `MatchScorer` | concreto (sem interface) | Singleton | L25 |
| `IFootballDataProvider` | 4 typed HttpClients registados também como `IFootballDataProvider` | Transient | `ServiceCollectionExtensions.cs` |
| `IFootballDataRouter` | `FootballDataRouter` | Scoped | idem |
| `AppDbContext` | EF | Scoped | idem |
| `IPlayerIdentityStore` | `SqlitePlayerIdentityStore` | Scoped | idem |
| `IFmPlayerCatalog` | `SqliteFmPlayerCatalog` | Scoped | idem |
| `IPlayerMatchStore` | `SqlitePlayerMatchStore` | Scoped | idem |
| `IPlayerMatchService` | `PlayerMatchService` | Scoped | idem |
| `IHttpResponseCache` | `SqliteHttpCache` | Scoped | idem |
| `IChangeSetValidator` | `ChangeSetValidator` | Singleton | idem |
| `ITransferExportService` | `TransferExportService` | Scoped | idem |

Uma **mesma classe** (`JsonNameMapCatalog`) implementa três interfaces de catálogo, mas são **três instâncias** distintas (ficheiros diferentes). CONFIRMADO.

## Classe → Classe (estático / direto)

| Origem | Destino | Como |
|---|---|---|
| `TransferExportService` | `FootballDataRouter` | ctor |
| `TransferExportService` | `MatchScorer` | ctor |
| `TransferExportService` | `FmId.FromShort` | `BuildAsync` |
| `MatchScorer` | `NameNormalizer` | `ScoreNames` (método sem chamador de produção) |
| `JsonNameMapCatalog` | `NameNormalizer` | ctor + `Resolve` |
| `JsonNameMapCatalog` | `FmId.FromRaw` | ctor |
| `EditorXmlExporter` | `FmEditorConstants` | `ExportClubChanges` |
| `Program` | `NameNormalizer` | `/clubs`, `/nations` |
| `Program` | `FmId.FromRaw` | `/export/xml` |
| `SqlitePlayerIdentityStore` | `AppDbContext` | ctor |

## Frontend → API

| Função UI | Método | Path |
|---|---|---|
| `useProviders` | GET | `/providers` |
| `ReviewPage.load` | POST | `/export/from-transfers` |
| `ReviewPage.linkIdentity` | POST | `/identities` |
| `XmlPage.generate` | POST | `/export/from-transfers` |

Proxy Vite (dev): `/health`, `/providers`, `/teams`, `/clubs`, `/nations`, `/players`, `/transfers`, `/identities`, `/export` → `http://localhost:5107`.

## Superfície não usada (código vivo, sem chamador de produto)

| Símbolo | Existe | Chamado por fluxo UI/export? |
|---|---|---|
| `ICompetitionCatalog` | Sim (DI) | Não |
| `INameMapCatalog.ResolveByShortId` | Sim | Não (só definição) |
| `IFootballDataProvider.SearchTeamsAsync` | Sim | `GET /teams` (UI não chama) |
| `ITransferExportService.BuildXml` | Sim | Não (API usa `IEditorXmlExporter` direto) |
| `MatchScorer.ScoreNames` | Sim | Não |
| `MatchScorer` pesos birth/name/nation/club | Sim | Não no caminho de export |
| `GET /clubs` `/nations` `/players` `/transfers` `/identities` `/teams` `/health` | Sim | UI só `/providers` + export + identities |
| `POST /export/xml` | Sim | UI não chama (há `.http`) |

Confiança: CONFIRMADA por grep no `src/` e `frontend/src/`.

## Quem depende de quem vs quem deveria

Arquitetura pretendida (plano + pastas): Domain ← Application ← Infrastructure; Api só host.

| Relação atual | Esperada pelo desenho de pastas | Violação? |
|---|---|---|
| Infrastructure → Application contracts | Sim (DIP) | Não |
| Infrastructure.Mapping → `NameNormalizer` (Application concreto) | Infra não deveria depender de helper de aplicação | Sim — fuga CONFIRMADA |
| Core library contém composition + todas as impls | Plano aceitava 2 assemblies | Aceite de facto |
| Api → `NameNormalizer` + filtros de catálogo | “Api sem regra de negócio” (plano) | Conflito plano vs código |
| `MatchScorer` sem interface | Plano pedia score configurável | Acoplamento concreto, MÉDIO |

## Grafo resumido

Ver [graphs/dependencies.dot](graphs/dependencies.dot) e [indexes/dependencies.md](indexes/dependencies.md).
