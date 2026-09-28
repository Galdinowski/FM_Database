# 16 — Riscos arquiteturais e conflitos

## Conflitos de fonte (plano vs código)

Prioridade: código > config > testes > `docs/FM26-MARKET-UPDATER-ANALYSIS.md`.

| Tema | Plano | Código | Severidade |
|---|---|---|---|
| Catálogo FM | Import XML PGE (`FmCatalogImporter`) | JSON FMME `club/nation/competition.json` | Alta (modelo de dados diferente) |
| Transfermarkt / Sportmonks | fora do plano original (Q11) | no código como adapters desligáveis; TM não oficial | Média |
| Nomes de portas | `ITransferProvider` | `IFootballDataProvider` + `IFootballDataRouter` | Baixa |
| Matching | Nome+nascimento+nação+clube; só review | Implementado; export só Confirmed | Resolvido no código |
| Persistência | cache HTTP, lastSync, decisões review | SQLite matches/cache/cursors + iSports memória | Resolvido no código |
| UI | Confirmar / Rejeitar | SPA publica janela, filtra e cruza com a cópia. Confirmar ficou na API | Divergência |
| Polly | mencionado | retry artesanal + jitter | Baixa |
| Logs estruturados | lista de eventos | `AppLog` + ILogger | Resolvido no código |
| Descoberta pasta editor | sim | `GET /paths` | Resolvido no código |
| Api sem regra | sim | `NameNormalizer` em `Program.cs` | Baixa |
| `ICompetitionCatalog` | implícito no catálogo | carregado, não usado | Baixa |

## Riscos do as-built

| Risco | Porquê | Acoplamento relacionado |
|---|---|---|
| XML não determinístico | Mitigado: `db_random_id` SHA-256 estável | EditorXmlExporter |
| IDs FMME ≠ DB 2620 do jogo | NOTICE + plano avisam; `competition.json` chama Premier League ao id da liga de Gana nesta database | Mapping |
| Falso positivo de clube | fuzzy token score ≥ 20 | JsonNameMapCatalog.Resolve |
| Sem jogador no catálogo FM | Matching precisa de `POST /catalog/players`; sem isso só identidade/UID manual | Catalog |
| Quota APIs | cada “Carregar” é HTTP real; Sportmonks cap de páginas; iSports 300s | Providers |
| `EnsureCreated` + SQL one-shot | evolução futura da PK ainda pode exigir intervenção | Persistence |
| Wrapper Transfermarkt | demo fly.dev instável; ToS do site; `Enabled=false` por omissão | TransfermarktProvider |
| Swagger + API sem auth | uso local assumido | Api |
| Código morto enganoso | `ICompetitionCatalog` ainda sem consumidores; país e tipo estão no vetor ao vivo | DI |
| Frontend vs API | SPA usa `/window`, `/reviews`, `/databases`, `/editor`. `/sync` e `/matches` continuam na API sem ecrã | pages |
| Login confundido com auth | senha não é verificada; perfil não chega ao servidor | LoginPage, role.js |
| Editor escreve memória | único caminho com `WriteProcessMemory`; build medida não é a única aceite | FmLiveEditor |
| Duas formas de XML | `/reviews/{id}/xml` usa a faixa completa; `/database/map` com `reviewId` usa a revisão inteira. Sem `reviewId`, o map ainda lê o snapshot da fonte | ReviewArchive, DatabaseMapService |
| Core = composition + infra | troca de adapter exige editar a library | ServiceCollectionExtensions |
| `FromRaw` em `/export/xml` | `ArgumentException` → 400 | Program + FmId |

## Dependências invertidas / fugas

Ver [06-architecture.md](06-architecture.md). Principal: Infrastructure → `NameNormalizer`.

## Pontos de alto impacto se alterados

1. `NameNormalizer.Normalize` — quebra resolve + testes City/PSG.
2. `FmId.FermatFactor` — quebra XML e testes.
3. `FmEditorConstants` — kill-switch PGE.
4. Shape JSON mapping (chave = nome).
5. Contrato JSON de `/export/from-transfers` (UI acoplada a `items`, `willExport`, `source`).
6. Path SQLite / PK `Source`+`ExternalPlayerId`.
7. Nomes de fonte (`api-football`, `sportmonks`, `isports`, `transfermarkt`).

## O que não é risco (confirmado)

- Ciclo de projetos: não há.
- Chave API no React: não há.
- Escrita em `.dat` do jogo: não há.

## Manutenção desta base

Qualquer implementação futura deve atualizar este ficheiro e os índices se mudar fluxos, tabelas, endpoints ou integrações.
