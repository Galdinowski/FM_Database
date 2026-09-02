# 15 — Dependências circulares

## Projeto → projeto

```text
Api → Core
Tests → Core
Core → (nenhum projeto da solution)
```

**Nenhum ciclo.** CONFIRMADO por `FmMarketUpdater.slnx` e `ProjectReference`.

Frontend não entra no grafo MSBuild.

## Namespace / módulo

```text
Domain        → ∅
Application   → Domain
Infrastructure.* → Application + Domain
Core (DI)     → Application + Infrastructure + Domain
Api           → Core
```

```text
Application ─x─► Infrastructure     (sem using)
Infrastructure ──► Application      (unidirecional)
```

Não há ciclo Application ↔ Infrastructure. Há **dependência concreta** Infra → `NameNormalizer`, mas Application não referencia Infra.

## Tipos

Não foi encontrado ciclo A→B→C→A entre classes do `src/`.

`JsonNameMapCatalog` implementa `IClubCatalog`, `INationCatalog` e `ICompetitionCatalog` em simultâneo — isso é **fan-in de interfaces**, não um ciclo de instâncias (há 3 objetos).

`TransferExportService` → `IEditorXmlExporter` → `EditorXmlExporter` (não volta ao serviço).

## Ciclos “aparentes” a ignorar

| Aparência | Realidade |
|---|---|
| UI chama export que pede identities que a UI grava | Fluxo de dados, não ciclo de compilação |
| Catalog usa NameNormalizer e API também | Diamante para um static helper, não ciclo |

## Resumo

| Ciclo | Componentes | Origem | Destino | Motivo | Risco |
|---|---|---|---|---|---|
| — | — | — | — | Nenhum ciclo estrutural encontrado | — |

Procura feita por referências de projeto e `using`/injeção no código-fonte. Sem Roslyn live graph; para um repo deste tamanho a inspeção manual é suficiente. Confiança: **CONFIRMADA** ao nível de projeto; **PROVÁVEL** ao nível de método (não se correu compilador de grafo).
