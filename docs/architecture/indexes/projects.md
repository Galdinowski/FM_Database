# Índice — Projects

| Projeto | Tipo | Tecnologia | Path | Depende de | Dependentes |
|---|---|---|---|---|---|
| FmMarketUpdater.Api | Web API | ASP.NET Core 8 | `src/FmMarketUpdater.Api/` | Core | frontend (HTTP), Swagger, `.http` |
| FmMarketUpdater.Core | Class library | net8.0 | `src/FmMarketUpdater.Core/` | NuGet EF/Http/Options | Api, Tests |
| FmMarketUpdater.Core.Tests | Test | xUnit + FluentAssertions | `tests/FmMarketUpdater.Core.Tests/` | Core | — |
| FmMarketUpdater.Api.Tests | Test | xUnit + FluentAssertions + WAF | `tests/FmMarketUpdater.Api.Tests/` | Api | — |
| fm-market-updater-ui | SPA | React 18 + Vite 5 | `frontend/` | API HTTP | utilizador |
| FmMarketUpdater.slnx | Solution | slnx | `/FmMarketUpdater.slnx` | Api, Core, Tests | — |

Frontend **não** está na solution. CONFIRMADO.
