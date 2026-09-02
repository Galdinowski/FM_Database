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
| Responsabilidade | Contratos, export de transfers, scoring, normalização de nomes |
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

`ICompetitionCatalog` é construído e registado; **nenhum endpoint ou serviço o injeta**. CONFIRMADO.

---

## Infrastructure.ApiFootball

| Campo | Valor |
|---|---|
| Tipo | Adapter HTTP |
| Tecnologia | `HttpClient`, `System.Text.Json`, `IOptions`, `ILogger` |
| Responsabilidade | BYOK, parse de teams/players/transfers, paginação de plantel, retry 429/5xx, gate de concorrência (3) |
| Localização | `Infrastructure/ApiFootball/ApiFootballProvider.cs` |
| Dependências | Application (`IFootballDataProvider`); Domain (DTOs externos); Options `ApiFootball` |
| Dependentes | Api (`/players`, `/transfers`); `TransferExportService` |

---

## Infrastructure.FmXml

| Campo | Valor |
|---|---|
| Tipo | Adapter de escrita |
| Tecnologia | `StringBuilder` |
| Responsabilidade | XML `<record>` / `db_changes` com property de clube |
| Localização | `Infrastructure/FmXml/EditorXmlExporter.cs` |
| Dependências | Domain (`ClubChange`, `FmEditorConstants`, `FmId`); Application (`IEditorXmlExporter`) |
| Dependentes | Api `POST /export/xml`; `TransferExportService` |

---

## Infrastructure.Persistence

| Campo | Valor |
|---|---|
| Tipo | Adapter SQLite |
| Tecnologia | EF Core |
| Responsabilidade | Upsert/leitura de `PlayerIdentity` |
| Localização | `Infrastructure/Persistence/SqliteStore.cs` |
| Dependências | Application (`IPlayerIdentityStore`); Domain (`PlayerIdentity`) |
| Dependentes | Api `/identities`; `TransferExportService` |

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
| Responsabilidade | Dois tabs: carregar transfers + vincular UID; gerar/descarregar XML |
| Localização | `frontend/` |
| Dependências | API via `fetch` + proxy Vite |
| Dependentes | Utilizador |

Usa apenas `POST /export/from-transfers` e `POST /identities`. As restantes rotas existem na API mas **não** na UI. CONFIRMADO.

---

## Tests

| Campo | Valor |
|---|---|
| Tipo | Testes unitários / dados reais de mapping |
| Tecnologia | xUnit |
| Responsabilidade | Fermat IDs City/PSG, normalizer, resolve de clubes, shape do XML |
| Localização | `tests/FmMarketUpdater.Core.Tests/` |
| Dependências | Core |
| Dependentes | Nenhum |
