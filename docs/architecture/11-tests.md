# 11 — Testes

**Confiança:** CONFIRMADA por `tests/FmMarketUpdater.Core.Tests/` (`CatalogAndXmlTests.cs`, `ProviderParserTests.cs`).

Não há pasta de testes na API nem no frontend.

## Inventário

| Classe de teste | O que cobre |
|---|---|
| `FmIdTests` | Fermat City 679 ↔ 2916282794663; PSG long → 868 |
| `NameNormalizerTests` | men/acentos/hífen |
| `ClubCatalogTests` | Resolve Manchester City e PSG |
| `EditorXmlExporterTests` | Shape XML Kolomuani |
| `PlayerIdentityBinderTests` | alias apiFootballPlayerId; recusa id vazio |
| `FootballDataRouterTests` | default = primeira fonte configurada; fonte desconhecida |
| `ProviderParserTests` | parse JSON API-Football, Sportmonks, iSports, Transfermarkt |

Framework: xUnit. Última execução local: **16 passed**.

## Sem testes no repositório

`TransferExportService`, `MatchScorer`, HTTP vivo, SQLite, WebApplicationFactory, frontend.
