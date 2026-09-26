# 06 — Arquitetura

Documenta o que **existe**, não um target Clean Architecture.

## Fronteiras reais

```text
┌─────────────────────────────────────────────┐
│ frontend (processo Node/Vite ou static)     │
│  App / ReviewPage / XmlPage                 │
└──────────────────┬──────────────────────────┘
                   │ HTTP JSON
┌──────────────────▼──────────────────────────┐
│ FmMarketUpdater.Api                         │
│  Program.cs  (rotas + CORS + Swagger)       │
└──────────────────┬──────────────────────────┘
                   │ DI / ProjectReference
┌──────────────────▼──────────────────────────┐
│ FmMarketUpdater.Core                        │
│  Domain │ Application │ Infrastructure │ DI │
└─────────────────────────────────────────────┘
```

Um único bounded context: **mapear transferência externa para mudança de clube FM e emitir XML**.

Não há módulos de utilizadores, faturação, filas, multi-tenant.

## Camadas dentro de Core

```text
Domain          modelos + FmId + constantes PGE
     ▲
Application     contratos + TransferExportService + MatchScorer + NameNormalizer
     ▲
Infrastructure  JSON / HTTP / XML / SQLite
     ▲
ServiceCollectionExtensions   (composition, conhece tudo)
```

**Quem depende de quem (CONFIRMADO)**

- Domain: ninguém interno.
- Application → Domain.
- Infrastructure → Application (interfaces) + Domain + `NameNormalizer`.
- Api → Core (tudo público) + Application + Domain + Persistence (`AppDbContext` no startup).
- Tests → Domain + Application + Mapping + FmXml.

**Quem deveria depender de quem (pelo desenho de pastas)**

- Infrastructure não deveria referenciar tipos concretos de Application (`NameNormalizer`).
- Api não deveria implementar busca/normalização; deveria delegar a um serviço.
- Composition root costuma viver no host (`Api`), não na library.

Estas são observações de consistência interna, não um pedido de refactor nesta tarefa.

## Abstrações

Existem interfaces **só** para adapters com (potencial) substituição:

| Abstração | Impl atual | Segunda impl? |
|---|---|---|
| `IClubCatalog` / `INationCatalog` / `ICompetitionCatalog` | `JsonNameMapCatalog` | Não |
| `IFootballDataProvider` | `ApiFootballProvider`, `BzzoiroProvider`, `SportmonksProvider`, `ISportsProvider`, `TransfermarktProvider` | Sim (5) |
| `IFootballDataRouter` | `FootballDataRouter` | Não |
| `IEditorXmlExporter` | `EditorXmlExporter` | Não |
| `IPlayerIdentityStore` | `SqlitePlayerIdentityStore` | Não |
| `IFmPlayerCatalog` | `SqliteFmPlayerCatalog` | Não |
| `IPlayerMatchStore` | `SqlitePlayerMatchStore` | Não |
| `IPlayerMatchService` | `PlayerMatchService` | Não |
| `IHttpResponseCache` | `SqliteHttpCache` | Não |
| `IChangeSetValidator` | `ChangeSetValidator` | Não |
| `ITransferExportService` | `TransferExportService` | Não |
| `MatchScorer` | concreto | — |

`INameMapCatalog` é a base comum. Três interfaces vazias distinguem o papel no DI.

## Adapters

| Porta | Adapter | Direção |
|---|---|---|
| Catálogo FM | `JsonNameMapCatalog` | inbound dados estáticos |
| Mercado | 5× `IFootballDataProvider` + router | outbound REST |
| Persistência | identidades, `fm_players`, matches, cache, cursors | outbound SQLite |
| Pack editor | `EditorXmlExporter` | outbound XML (ficheiro lógico) |

O PGE/FM26 **não** é chamado pela app. O utilizador é o adapter humano.

## Violações / fugas (as-built)

| Item | Tipo | Confiança |
|---|---|---|
| `JsonNameMapCatalog` usa `NameNormalizer` | Infra → Application concreto | CONFIRMADA |
| `Program.cs` filtra catálogo com `NameNormalizer` | Host contém regra de matching textual | CONFIRMADA |
| Plano fala em `ITransferProvider` | Código usa `IFootballDataProvider` + router | CONFLITO DOC (nomes) |

## Dependências invertidas?

DIP clássico: Application define portas; Infrastructure implementa. **Sim, na maior parte.**

Exceção: `NameNormalizer` está em Application e é usado por Infrastructure — a direção de dependência está invertida em relação a “helpers de domínio/aplicação não usados por infra”. Alternativa estrutural seria mover normalização para Domain. **Não foi feito.**

## Singletons e estado partilhado

| Singleton | Estado | Impacto |
|---|---|---|
| 3× `JsonNameMapCatalog` | ~90k clubes + nações + competições em RAM | CRÍTICO memória/startup |
| `EditorXmlExporter` | stateless (usa `Random.Shared`) | baixo |
| `MatchScorer` | pesos via `Matching` options | baixo |
| `IAppMetrics` / `HttpCachePolicy` | contadores + TTL | baixo |
| `ApiFootballProvider` / Bzzoiro / Sportmonks / iSports / Transfermarkt | `SemaphoreSlim` via ResilientHttp + HttpClient | concorrência HTTP |

`AppDbContext` / store / `TransferExportService` / `FootballDataRouter` são **Scoped**.
Typed clients + `IFootballDataProvider` são **Transient**.

## Estilo de API

Minimal APIs + records no mesmo ficheiro `Program.cs` (`ExportXmlRequest`, etc.). Sem pasta `Controllers/`. Sem versionamento. Swagger sempre ligado (não só Development).
