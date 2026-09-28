# 02 — Estrutura do projeto

**Confiança:** CONFIRMADA (inventário do disco, excluindo `bin/`, `obj/`, `node_modules/`).

## Árvore adaptada à arquitetura real

```text
FM_API
│
├── Aplicações
│   ├── FmMarketUpdater.Api          src/FmMarketUpdater.Api/
│   └── fm-market-updater-ui         frontend/
│
├── Bibliotecas
│   └── FmMarketUpdater.Core         src/FmMarketUpdater.Core/
│
├── Módulos (dentro de Core)
│   ├── Domain
│   ├── Application
│   └── Infrastructure
│       ├── Http
│       ├── ApiFootball
│       ├── Sportmonks
│       ├── ISports
│       ├── Transfermarkt
│       ├── Mapping
│       ├── FmXml
│       ├── FmMemory
│       └── Persistence
│
├── Banco
│   ├── Schema EF                    Infrastructure/Persistence/SqliteStore.cs
│   ├── Ficheiro runtime             %LOCALAPPDATA%/FmMarketUpdater/app.db
│   └── Catálogos JSON               Core/Data/mapping/*.json
│
├── Testes
│   └── FmMarketUpdater.Core.Tests   tests/FmMarketUpdater.Core.Tests/
│
├── Integrações
│   ├── API-Football / Bzzoiro / Sportmonks / iSports / Transfermarkt
│   ├── FMME mapping                 Data/mapping + NOTICE.txt
│   └── PGE XML (saída)              EditorXmlExporter
│
├── Configuração
│   ├── appsettings*.json
│   ├── launchSettings.json
│   ├── vite.config.js
│   └── .gitignore
│
└── Documentação
    ├── docs/FM26-MARKET-UPDATER-ANALYSIS.md   (plano, não as-built)
    └── docs/architecture/                     (esta base)
```

## Inventário de ficheiros-fonte (código e config)

| Path | Tipo |
|---|---|
| `FmMarketUpdater.slnx` | Solution |
| `.gitignore` | Config |
| `src/FmMarketUpdater.Api/Program.cs` | Entry point API |
| `src/FmMarketUpdater.Api/FmMarketUpdater.Api.csproj` | Projeto |
| `src/FmMarketUpdater.Api/FmMarketUpdater.Api.http` | Script HTTP |
| `src/FmMarketUpdater.Api/appsettings.json` | Config |
| `src/FmMarketUpdater.Api/appsettings.Development.json` | Config |
| `src/FmMarketUpdater.Api/Properties/launchSettings.json` | Config launch |
| `src/FmMarketUpdater.Core/FmMarketUpdater.Core.csproj` | Projeto |
| `src/FmMarketUpdater.Core/ServiceCollectionExtensions.cs` | DI |
| `src/FmMarketUpdater.Core/Application/Contracts.cs` | Interfaces + DTOs app |
| `src/FmMarketUpdater.Core/Application/FootballDataRouter.cs` | Resolução da fonte |
| `src/FmMarketUpdater.Core/Application/PlayerIdentityBinder.cs` | Body identidade (legado + novo) |
| `src/FmMarketUpdater.Core/Application/TransferExportService.cs` | Serviço |
| `src/FmMarketUpdater.Core/Application/MatchScorer.cs` | Scoring |
| `src/FmMarketUpdater.Core/Application/NameNormalizer.cs` | Normalização |
| `src/FmMarketUpdater.Core/Domain/Models.cs` | Records de domínio |
| `src/FmMarketUpdater.Core/Domain/FmId.cs` | Value object |
| `src/FmMarketUpdater.Core/Domain/FmEditorConstants.cs` | Constantes PGE |
| `src/FmMarketUpdater.Core/Infrastructure/Http/ResilientHttp.cs` | Retry 429/5xx + gate |
| `src/FmMarketUpdater.Core/Infrastructure/Http/FootballJson.cs` | Parse JSON flexível |
| `src/FmMarketUpdater.Core/Infrastructure/ApiFootball/ApiFootballProvider.cs` | Cliente + options |
| `src/FmMarketUpdater.Core/Infrastructure/Sportmonks/SportmonksProvider.cs` | Cliente plano Free |
| `src/FmMarketUpdater.Core/Infrastructure/ISports/ISportsProvider.cs` | Cliente trial + cache dump |
| `src/FmMarketUpdater.Core/Infrastructure/Transfermarkt/TransfermarktProvider.cs` | Cliente wrapper REST |
| `src/FmMarketUpdater.Core/Infrastructure/Mapping/JsonNameMapCatalog.cs` | Catálogo |
| `src/FmMarketUpdater.Core/Infrastructure/FmXml/EditorXmlExporter.cs` | Exporter |
| `src/FmMarketUpdater.Core/Infrastructure/Persistence/SqliteStore.cs` | EF + store |
| `src/FmMarketUpdater.Core/Data/mapping/club.json` | Dados (~90 764) |
| `src/FmMarketUpdater.Core/Data/mapping/nation.json` | Dados (226) |
| `src/FmMarketUpdater.Core/Data/mapping/competition.json` | Dados (1825) |
| `src/FmMarketUpdater.Core/Data/mapping/NOTICE.txt` | Proveniência FMME |
| `tests/FmMarketUpdater.Core.Tests/CatalogAndXmlTests.cs` | Testes ID/catalog/XML |
| `tests/FmMarketUpdater.Core.Tests/ProviderParserTests.cs` | Parsers + router + binder |
| `tests/FmMarketUpdater.Core.Tests/FmMarketUpdater.Core.Tests.csproj` | Projeto teste |
| `frontend/package.json` | npm |
| `frontend/package-lock.json` | Lock |
| `frontend/vite.config.js` | Build/dev |
| `frontend/index.html` | Shell HTML |
| `frontend/src/main.jsx` | Entry React |
| `frontend/src/App.jsx` | UI |
| `frontend/src/styles.css` | Estilos |
| `docs/FM26-MARKET-UPDATER-ANALYSIS.md` | Plano |

## Ausências confirmadas

Não existem no repositório (pesquisa por extensão/nome):

- `.sql`, `.prisma`, migrations EF
- `Dockerfile`, `docker-compose*`
- `.github/`, pipelines
- autenticação de servidor (o login da SPA não verifica senha)
- workers, jobs, filas, mensageria
- testes de frontend (há `tests/FmMarketUpdater.Api.Tests/`)

## Cópia de dados no build

`club.json` / `nation.json` / `competition.json` são `Content` com `CopyToOutputDirectory=PreserveNewest` em **Api**, **Core** e **Tests**. Em runtime o catálogo é localizado por `JsonNameMapCatalog.ResolveMappingDirectory()` (vários candidatos relativos a `AppContext.BaseDirectory`). `competition.json` não tem país nem tipo. Esses campos medem-se no `fm.exe` com `tools/FmPeopleCensus --competitions`.

## Hierarquia de cada componente

Ver [03-modules.md](03-modules.md) e [indexes/components.md](indexes/components.md).
