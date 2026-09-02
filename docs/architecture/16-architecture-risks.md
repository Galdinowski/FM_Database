# 16 — Riscos arquiteturais e conflitos

## Conflitos de fonte (plano vs código)

Prioridade: código > config > testes > `docs/FM26-MARKET-UPDATER-ANALYSIS.md`.

| Tema | Plano | Código | Severidade |
|---|---|---|---|
| Catálogo FM | Import XML PGE (`FmCatalogImporter`) | JSON FMME `club/nation/competition.json` | Alta (modelo de dados diferente) |
| Transfermarkt / Sportmonks | fora do plano original (Q11) | no código como adapters desligáveis; TM não oficial | Média |
| Nomes de portas | `ITransferProvider` | `IFootballDataProvider` + `IFootballDataRouter` | Baixa |
| Matching | Nome+nascimento+nação+clube; só review | Identidade manual; `ScoreNames` morto; export sem Confirm | Alta (comportamento) |
| Persistência | cache HTTP, lastSync, decisões review | identidades + cache memória iSports `/transfer` | Alta |
| UI | Confirmar / Rejeitar | Vincular FM UID | Alta |
| Polly | mencionado | retry artesanal | Baixa |
| Logs estruturados | lista de eventos | um `LogWarning` 429 | Média |
| Descoberta pasta editor | sim | não | Média |
| Api sem regra | sim | `NameNormalizer` em `Program.cs` | Baixa |
| `ICompetitionCatalog` | implícito no catálogo | carregado, não usado | Baixa |

## Riscos do as-built

| Risco | Porquê | Acoplamento relacionado |
|---|---|---|
| XML não determinístico | `Random.Shared` em `db_random_id` | EditorXmlExporter |
| IDs FMME ≠ DB 2620 do jogo | NOTICE + plano avisam; sem validação runtime | Mapping |
| Falso positivo de clube | fuzzy token score ≥ 20 | JsonNameMapCatalog.Resolve |
| Sem jogador no catálogo FM | UID é digitado à mão; erro silencioso até o PGE | Identities |
| Quota APIs | cada “Carregar” é HTTP real; Sportmonks cap de páginas; iSports 300s | Providers |
| `EnsureCreated` + SQL one-shot | evolução futura da PK ainda pode exigir intervenção | Persistence |
| Wrapper Transfermarkt | demo fly.dev instável; ToS do site; `Enabled=false` por omissão | TransfermarktProvider |
| Swagger + API sem auth | uso local assumido | Api |
| Código morto enganoso | `ScoreNames`, `Confirmed`/`Rejected`, competitions | MatchScorer / DI |
| Frontend vs API | várias rotas órfãs; UI não lista identidades | App.jsx |
| Sem git / CI | regressões só com testes Core parciais | repo |
| Core = composition + infra | troca de adapter exige editar a library | ServiceCollectionExtensions |
| `FromRaw` em `/export/xml` | IDs malformados podem 500 (`ArgumentException` não mapeada) | Program + FmId |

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
