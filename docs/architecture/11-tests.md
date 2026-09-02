# 11 — Testes

**Confiança:** CONFIRMADA pelo único ficheiro `tests/FmMarketUpdater.Core.Tests/CatalogAndXmlTests.cs` e pelo csproj.

Não há pasta de testes na API nem no frontend. Não há fixtures partilhadas, mocks, factories nem test utilities além de `LoadClubs()` local.

## Inventário

| Classe de teste | Tipo | O que cobre | Linhas |
|---|---|---|---|
| `FmIdTests` | unitário | Fermat City 679 ↔ 2916282794663; PSG long → 868 | 8–22 |
| `NameNormalizerTests` | unitário (Theory) | men/acentos/hífen | 25–34 |
| `ClubCatalogTests` | unitário + dados reais `club.json` | Resolve Manchester City e PSG | 37–63 |
| `EditorXmlExporterTests` | unitário | Shape XML (UIDs, property, orvs, lista não vazia) | 65–88 |

Framework: xUnit. `coverlet.collector` referenciado; sem pipeline que o execute.

## Componentes com testes

| Componente | Testado? | Como |
|---|---|---|
| `FmId` | Sim | IDs fixos do XML Kolomuani |
| `NameNormalizer.Normalize` | Sim | 3 casos |
| `JsonNameMapCatalog.Resolve` (clubes) | Sim | 2 nomes |
| `EditorXmlExporter.ExportClubChanges` | Sim | 1 change PSG→City |

## Componentes sem testes no repositório

Verificado em `tests/` + `frontend/` (sem `*.test.*` / `*.spec.*`):

| Componente | Notas |
|---|---|
| `TransferExportService` | Fluxo principal do produto |
| `MatchScorer` | Incluindo `ScoreNames` e `ScoreKnownIdentity` |
| `ApiFootballProvider` | Sem HTTP mock |
| `SqlitePlayerIdentityStore` / `AppDbContext` | Sem teste de persistência |
| `Program.cs` endpoints | Sem WebApplicationFactory |
| `JsonNameMapCatalog` nation/competition | Não |
| `ResolveByShortId`, fuzzy score ≥ 20 | Não exercitados explicitamente |
| `frontend` `App.jsx` | Sem testes |
| `NameNormalizer.Tokens` | Só indireto via catalog se o resolve fuzzy fosse o caminho; os testes usam exact |

## O que o plano pedia vs o que existe

Plano §14: unit de scorer, integração import catálogo, provider mockado, teste manual kill-switch.

Código: **não** há testes de scorer, import, provider nem API. Há testes de ID/normalizer/catalog/XML alinhados à Fase 1 parcial.

## Como os testes acham o mapping

`ClubCatalogTests.LoadClubs` chama `JsonNameMapCatalog.ResolveMappingDirectory`. O csproj de testes copia `Data/mapping/*.json` para o output. CONFIRMADO.
