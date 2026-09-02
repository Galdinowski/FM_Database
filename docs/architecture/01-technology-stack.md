# 01 — Technology stack

**Confiança:** CONFIRMADA pelos `.csproj`, `package.json` e código. Versões transitivas do npm não foram inventariadas.

## Linguagens e runtimes

| Tecnologia | Onde | Notas |
|---|---|---|
| C# / .NET 8 (`net8.0`) | `src/*`, `tests/*` | Nullable + implicit usings |
| JSX (JavaScript) | `frontend/src/` | Sem TypeScript |
| HTML / CSS | `frontend/index.html`, `frontend/src/styles.css` | SPA única |
| JSON | mapping + appsettings | Catálogo e config |
| XML gerado em string | `EditorXmlExporter` | Não é XSD / XmlSerializer |
| SQL (EF) | `SqliteStore.cs` | Uma tabela |

Não há Python, Go, PHP, Java, Kotlin, Swift, SQL cru em ficheiros `.sql`, Prisma, GraphQL, gRPC, SOAP.

## Frameworks e SDKs

| Peça | Versão declarada | Projeto |
|---|---|---|
| ASP.NET Core Minimal APIs | SDK Web / net8.0 | Api |
| Swashbuckle (Swagger UI) | 6.6.2 | Api |
| Microsoft.AspNetCore.OpenApi | 8.0.11 | Api |
| EF Core SQLite | 8.0.11 | Core |
| Microsoft.Extensions.Http | 8.0.1 | Core (IHttpClientFactory) |
| Microsoft.Extensions.Configuration.Binder | 8.0.2 | Core |
| Microsoft.Extensions.Options.ConfigurationExtensions | 8.0.0 | Core |
| xUnit + VS runner + coverlet | 2.5.3 / 2.5.3 / 6.0.0 | Tests |
| Microsoft.NET.Test.Sdk | 17.8.0 | Tests |
| React | ^18.3.1 | frontend |
| React DOM | ^18.3.1 | frontend |
| Vite | ^5.4.11 | frontend |
| @vitejs/plugin-react | ^4.3.4 | frontend |

## Gerenciadores e build

| Ferramenta | Evidência |
|---|---|
| `dotnet` / MSBuild SDK-style | `.csproj`, `.slnx` |
| npm | `frontend/package.json`, `package-lock.json` |
| Vite (esbuild/rollup via Vite) | `frontend/vite.config.js` |
| Sem Makefile, Gradle, CMake, Cake | — |

Solution format: **`.slnx`** (não `.sln` clássico).

```text
Arquivo: /FmMarketUpdater.slnx
```

## Banco e ORM

| Item | Tecnologia | Confiança |
|---|---|---|
| Engine | SQLite | CONFIRMADA (`UseSqlite`) |
| ORM | EF Core 8 | CONFIRMADA |
| Migrations | Nenhuma | CONFIRMADA (só `EnsureCreated`) |
| Local do ficheiro | `%LOCALAPPDATA%\FmMarketUpdater\app.db` | CONFIRMADA |

## Bibliotecas importantes (código próprio)

Não há MediatR, AutoMapper, Polly, Serilog, Hangfire, SignalR, Identity, Redis.

Retry/429 é **código próprio** em `ResilientHttp` (partilhado pelos quatro providers). Sem Polly.

## Infraestrutura e serviços externos

| Item | Presente? |
|---|---|
| Docker / compose | Não |
| CI/CD (.github, Azure Pipelines, etc.) | Não |
| IaC | Não |
| Cloud host | Não (app local) |
| API-Football / Sportmonks / iSports | Sim (HTTPS, BYOK) |
| Transfermarkt wrapper | Opcional (`Enabled`) |
| Auth provider | Não |

## Ferramentas de desenvolvimento

| Ficheiro | Função |
|---|---|
| `FmMarketUpdater.Api.http` | Pedidos manuais (VS / REST Client) |
| `Properties/launchSettings.json` | Perfis http `:5107`, https `:7139`, IIS Express |
| `frontend/vite.config.js` | Proxy das rotas da API |
| `.gitignore` | `bin/`, `obj/`, `app.db`, `node_modules`, `dist` |

## Conflito com o plano

O plano (`docs/FM26-MARKET-UPDATER-ANALYSIS.md` §17) menciona Polly e um importador de catálogo XML. **Código não usa Polly** e **não importa XML do PGE**. Prioridade: código.
