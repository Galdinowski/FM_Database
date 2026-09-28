# Base de conhecimento arquitetural — FM26 Market Updater

Análise **as-built** do repositório `FM_API`. Primeira leitura em 2026-09-01. O fluxo da SPA (janela publicada, revisões, editor ao vivo) foi alinhado ao código em 2026-09-28.

Este diretório descreve a arquitetura **realmente implementada**. Não é um plano. O plano original está em [`../FM26-MARKET-UPDATER-ANALYSIS.md`](../FM26-MARKET-UPDATER-ANALYSIS.md) e **diverge** do código em vários pontos (ver [16-architecture-risks.md](16-architecture-risks.md)).

## Fonte de verdade

```text
Código executável / compilável
        ↓
Configuração efetivamente utilizada
        ↓
Testes
        ↓
Documentação (incluindo este diretório e o plano)
```

Antes de alterar comportamento, confirme a relação no código-fonte atual. Esta pasta é um índice de navegação.

## Manutenção

Ao final de **toda** implementação, atualize os documentos afetados neste diretório (índices, call graph, banco, integrações, riscos e `AI_INDEX.md`). Não deixe a base de conhecimento ficar atrás do código.

## Ponto de entrada para IA

Comece em [`AI_INDEX.md`](AI_INDEX.md).

## Documentos

| Arquivo | Conteúdo |
|---|---|
| [00-system-overview.md](00-system-overview.md) | O que o sistema faz e o que não faz |
| [../mapeamento.md](../mapeamento.md) | Como mapear jogadores e times na Revisão e na aba Mapear database |
| [../database-map.md](../database-map.md) | Como a aba Mapear database lê o `fm.exe` e gera o XML |
| [01-technology-stack.md](01-technology-stack.md) | Linguagens, pacotes, runtime |
| [02-project-structure.md](02-project-structure.md) | Árvore e inventário |
| [03-modules.md](03-modules.md) | Módulos e responsabilidades |
| [04-dependencies.md](04-dependencies.md) | Dependências entre projetos, módulos e tipos |
| [05-call-graph.md](05-call-graph.md) | Fluxos de execução e endpoints |
| [06-architecture.md](06-architecture.md) | Camadas, fronteiras, violações |
| [07-business-rules.md](07-business-rules.md) | Onde estão as regras |
| [08-database.md](08-database.md) | SQLite + catálogos JSON |
| [09-integrations.md](09-integrations.md) | API-Football, FMME, PGE |
| [10-configuration.md](10-configuration.md) | Config, DI, carga dinâmica |
| [11-tests.md](11-tests.md) | Cobertura real |
| [12-security.md](12-security.md) | Auth, secrets, CORS |
| [13-observability.md](13-observability.md) | Logs e erros |
| [14-critical-components.md](14-critical-components.md) | Pontos de alto impacto |
| [15-circular-dependencies.md](15-circular-dependencies.md) | Ciclos (nenhum de projeto) |
| [16-architecture-risks.md](16-architecture-risks.md) | Riscos e conflitos plano vs código |

## Índices

| Arquivo | Uso |
|---|---|
| [indexes/projects.md](indexes/projects.md) | Projetos / apps |
| [indexes/modules.md](indexes/modules.md) | Módulos |
| [indexes/components.md](indexes/components.md) | Componentes |
| [indexes/classes.md](indexes/classes.md) | Classes e records |
| [indexes/methods.md](indexes/methods.md) | Métodos públicos e chamadores |
| [indexes/database.md](indexes/database.md) | Tabelas e ficheiros de dados |
| [indexes/integrations.md](indexes/integrations.md) | Sistemas externos |
| [indexes/dependencies.md](indexes/dependencies.md) | Arestas origem → destino |

## Grafos

Ficheiros Graphviz em [`graphs/`](graphs/). Renderizar com `dot -Tsvg graphs/system.dot -o system.svg`.
