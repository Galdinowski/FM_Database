# 03 — Módulos

Cada bloco abaixo segue: Nome, Tipo, Tecnologia, Responsabilidade, Localização, Dependências, Dependentes.

Confiança: **CONFIRMADA** salvo onde marcado.

---

## FmMarketUpdater.Api

| Campo | Valor |
|---|---|
| Tipo | Aplicação web (Minimal APIs) |
| Tecnologia | ASP.NET Core 8, Swashbuckle |
| Responsabilidade | Host HTTP, CORS, Swagger, middleware `InvalidOperationException` → 400, DTOs de request, orquestração fina de queries de catálogo |
| Localização | `src/FmMarketUpdater.Api/` |
| Dependências | `FmMarketUpdater.Core`; pacotes OpenApi + Swashbuckle |
| Dependentes | `frontend` (HTTP), utilizador via Swagger / `.http` |

**Nota de camada:** `Program.cs` chama `NameNormalizer` e percorre `IClubCatalog.All` / `INationCatalog.All`. Há regra de busca no host, não só no Core.

---

## FmMarketUpdater.Core — Domain

| Campo | Valor |
|---|---|
| Tipo | Módulo de domínio |
| Tecnologia | C# records / enum / struct |
| Responsabilidade | IDs FM, entidades nomeadas, modelos externos, identidade, mudança de clube, resultado de match, constantes do XML PGE |
| Localização | `src/FmMarketUpdater.Core/Domain/` |
| Dependências | Nenhuma (só BCL) |
| Dependentes | Application, Infrastructure, Api (records em endpoints), Tests |

---

## FmMarketUpdater.Core — Application

| Campo | Valor |
|---|---|
| Tipo | Módulo de aplicação |
| Tecnologia | C# interfaces + serviços |
| Responsabilidade | Contratos, janela publicada, arquivo de revisões, cruzamento com a cópia da database, router, export, scoring, binder |
| Localização | `src/FmMarketUpdater.Core/Application/` |
| Dependências | Domain |
| Dependentes | Api, Infrastructure (implementa contratos; `JsonNameMapCatalog` usa `NameNormalizer`), Tests, composition root |

---

## Infrastructure.Mapping

| Campo | Valor |
|---|---|
| Tipo | Adapter de dados estáticos |
| Tecnologia | `System.Text.Json`, dicionários em memória |
| Responsabilidade | Carregar JSON FMME; índice por nome normalizado e short id; `Resolve` com preferência men/women e fuzzy por tokens |
| Localização | `Infrastructure/Mapping/JsonNameMapCatalog.cs` + `Data/mapping/` |
| Dependências | Domain (`FmId`, `NamedFmEntity`); Application (`I*Catalog`, `NameNormalizer`) |
| Dependentes | DI (três singletons); Api (`/health`, `/clubs`, `/nations`); `TransferExportService` (só clubes) |

`ICompetitionCatalog` é construído e registado; nenhum endpoint ou serviço o injeta. CONFIRMADO. País, continente, tipo e gênero estão no vetor `COMP` do `fm.exe`, lido por `tools/FmPeopleCensus --competitions`.

---

## Infrastructure.Http

| Campo | Valor |
|---|---|
| Tipo | Helper HTTP/JSON |
| Tecnologia | `HttpClient`, `System.Text.Json` |
| Responsabilidade | Retry 429/5xx, semáforo, parse flexível de JSON |
| Localização | `Infrastructure/Http/` |
| Dependentes | Cinco providers |

---

## Infrastructure.ApiFootball

| Campo | Valor |
|---|---|
| Tipo | Adapter HTTP |
| Tecnologia | `HttpClient`, `ResilientHttp`, `IOptions`, `ILogger` |
| Responsabilidade | Plano free API-Football: teams/players/transfers |
| Localização | `Infrastructure/ApiFootball/ApiFootballProvider.cs` |
| Dependências | Application (`IFootballDataProvider`); Domain |
| Dependentes | `FootballDataRouter` |

---

## Infrastructure.Bzzoiro

| Campo | Valor |
|---|---|
| Tipo | Adapter HTTP |
| Tecnologia | `HttpClient`, `ResilientHttp`, `IOptions`, `ILogger` |
| Responsabilidade | Plano free Bzzoiro: search, squad, feed global de transfers atuais |
| Localização | `Infrastructure/Bzzoiro/BzzoiroProvider.cs` |
| Dependências | Application (`IFootballDataProvider`); Domain |
| Dependentes | `FootballDataRouter` |

---

## Infrastructure.Sportmonks

| Campo | Valor |
|---|---|
| Tipo | Adapter HTTP |
| Responsabilidade | Plano Free (2 ligas): search, squad, transfers paginados |
| Localização | `Infrastructure/Sportmonks/` |
| Dependentes | `FootballDataRouter` |

---

## Infrastructure.ISports

| Campo | Valor |
|---|---|
| Tipo | Adapter HTTP |
| Responsabilidade | Trial Live Data: search, plantel, dump `/transfer` cacheado |
| Localização | `Infrastructure/ISports/` |
| Dependentes | `FootballDataRouter` |

---

## Infrastructure.Transfermarkt

| Campo | Valor |
|---|---|
| Tipo | Adapter HTTP (wrapper comunitário) |
| Responsabilidade | REST felipeall; `Enabled=false` por omissão; sem scrape HTML |
| Localização | `Infrastructure/Transfermarkt/` |
| Dependentes | `FootballDataRouter` |

---

## Infrastructure.FmXml

| Campo | Valor |
|---|---|
| Tipo | Adapter de escrita |
| Tecnologia | `StringBuilder` |
| Responsabilidade | XML `<record>` / `db_changes` com property de clube |
| Localização | `Infrastructure/FmXml/EditorXmlExporter.cs` |
| Dependências | Domain (`ClubChange`, `FmEditorConstants`, `FmId`); Application (`IEditorXmlExporter`) |
| Dependentes | `ReviewArchive`, `DatabaseMapService`, `POST /export/xml`, `TransferExportService` |

---

## Infrastructure.Persistence

| Campo | Valor |
|---|---|
| Tipo | Adapter SQLite |
| Tecnologia | EF Core |
| Responsabilidade | Identidades (EF) e, em SQL cru, janela, revisões e cópias da database |
| Localização | `Infrastructure/Persistence/` (`SqliteStore`, `SqlitePublishedWindowStore`, `SqliteReviewStore`, `SqliteSavedDatabaseStore`) |
| Dependências | Application (`IPlayerIdentityStore`, `IPublishedWindowStore`, `IReviewStore`, `ISavedDatabaseStore`) |
| Dependentes | `/window`, `/reviews`, `/databases`, `/identities`; schema no startup |

---

## Infrastructure.FmMemory

| Campo | Valor |
|---|---|
| Tipo | Adapter Windows |
| Tecnologia | `ReadProcessMemory` / `WriteProcessMemory` |
| Responsabilidade | Censo só de leitura (`FmLiveDatabaseReader`, máscara `0x1410`) e ficha com escrita (`FmLiveEditor`) |
| Localização | `Infrastructure/FmMemory/` |
| Dependentes | `SavedDatabaseArchive`, `/editor` |

A extração não pede escrita. O editor pede. Offsets medidos na build `6000.0.52.8888375`; outro SHA entra no varrimento largo e só passa com pontuação estrutural. Detalhe: [`../database-map.md`](../database-map.md).

---

## Composition root (Core)

| Campo | Valor |
|---|---|
| Tipo | Módulo de composição |
| Tecnologia | `IServiceCollection` |
| Responsabilidade | Resolver pasta mapping, instanciar 3 catálogos, SQLite path, HttpClient tipado, bindings |
| Localização | `src/FmMarketUpdater.Core/ServiceCollectionExtensions.cs` |
| Dependências | Todos os módulos Core + EF + Configuration |
| Dependentes | `Program.cs` via `AddFmMarketUpdater` |

A composition root **vive na library**, não na Api. Isso faz `Core` conhecer todas as implementações concretas.

---

## frontend

| Campo | Valor |
|---|---|
| Tipo | SPA |
| Tecnologia | React 18, Vite 5 |
| Responsabilidade | Login local, Mercado, Revisão, XML, Mapear database, Ver database, Editor ao vivo, Integrações |
| Localização | `frontend/src/pages/` |
| Dependências | API via `fetch` + proxy Vite |
| Dependentes | Utilizador |

A SPA chama `/window`, `/reviews`, `/databases`, `/database/map`, `/editor`. Não chama `/sync/transfers`, `/matches` nem `/export/confirmed`. O perfil Admin/Usuário está em `frontend/src/lib/role.js` e não chega à API. CONFIRMADO.

---

## Tests

| Campo | Valor |
|---|---|
| Tipo | Testes unitários / dados reais de mapping |
| Tecnologia | xUnit |
| Responsabilidade | FmId, names, clubes, XML, parsers de providers, router, binder |
| Localização | `tests/FmMarketUpdater.Core.Tests/` |
| Dependências | Core |
| Dependentes | Nenhum |
