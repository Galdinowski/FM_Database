# FM26 Market Updater

Aplicação **local** para atualizar o database pré-jogo do Football Manager 2026: busca transferências em APIs de futebol (planos gratuitos / trial), mapeia clubes para Unique IDs do FM e gera **XML** importável no Pre-Game Editor.

O utilizador importa o XML no Editor, grava um ficheiro **FMF** e carrega-o num **save novo**. Este projeto **não altera** os `.dat` oficiais do jogo.

Repositório: [Galdinowski/FM_Database](https://github.com/Galdinowski/FM_Database).

## O que faz

1. Lê transferências atuais (ou por clube/jogador) numa fonte configurada (chave do próprio utilizador — BYOK).
2. Resolve o **time** para um Unique ID do FM. Na Revisão isso vem do `club.json` do [FMME](https://github.com/AlessandroCarcangiu/fm-pre-game-massive-editor), com correção pelo nome na ficha. No Mapear database o nome tem de ser igual ao da database aberta no `fm.exe`.
3. Resolve o **jogador**. Na Revisão usa o catálogo importado (Genie Scout, Blog ou JSON), um vínculo já gravado, ou o Unique ID curto escrito na ficha. No Mapear database exige um único nome igual na memória do jogo.
4. Exporta só mudanças de clube (`contract.club`) no formato do PGE FM26 (database **2620**).

O procedimento, com os dois caminhos e o que fazer quando o nome não bate, está em [`docs/mapeamento.md`](docs/mapeamento.md).

A UI tem **Mercado**, **Revisão** (sync + candidatos + Confirmar/Rejeitar), **Gerar XML** (só confirmados) e **Mapear database**. Esta última lê os jogadores na memória do `fm.exe`, cruza o nome com as transferências recentes e gera o XML sem passar pela fila de confirmação. A leitura de memória está em [`docs/database-map.md`](docs/database-map.md).

## Fontes (só modelo gratuito)

| Fonte | Plano gratuito | Config | Notas |
|---|---|---|---|
| **Bzzoiro** | Sim (registo) | `Bzzoiro__ApiToken` | Football API gratuita: 30+ ligas (Big 5 incluídas). Feed global `GET /transfers/`. 7.500 req/dia |
| **API-Football** | 100 req/dia | `ApiFootball__ApiKey` | Transfers só por `teamId` ou `playerId` — sem feed global |
| **Sportmonks** | Free forever | `Sportmonks__ApiToken` | Só Superliga Dinamarquesa e Scottish Premiership. Sem rumores/odds |
| **iSports** | Trial 15 dias (não há free permanente) | `ISports__ApiKey` | `/transfer` 1 chamada / 300s; dump atual cacheado |
| **Transfermarkt** | Sem API oficial | `Transfermarkt__Enabled=true` | Cliente do REST gratuito [transfermarkt-api](https://github.com/felipeall/transfermarkt-api) (self-host ou demo). **Não raspa** transfermarkt.com. Desliga-se sem recompilar |

Nenhuma chave vai para o frontend. Qualquer fonte pode ser omitida: o router só usa as configuradas.

## Requisitos

- [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0)
- [Node.js](https://nodejs.org/) 18+ (para a UI)
- Pelo menos uma fonte configurada (ver tabela)
- Football Manager 2026 + Pre-Game Editor (para importar o XML)

## Como executar

### 1. Chaves (BYOK)

Não commits chaves. PowerShell:

```powershell
$env:ApiFootball__ApiKey = "COLE_A_CHAVE"
$env:Bzzoiro__ApiToken = "COLE_O_TOKEN"
$env:Sportmonks__ApiToken = "COLE_O_TOKEN"
$env:ISports__ApiKey = "COLE_A_CHAVE"
$env:Transfermarkt__Enabled = "true"
$env:Transfermarkt__BaseUrl = "http://localhost:8000"  # self-host do transfermarkt-api
```

Ou preenche as secções em `src/FmMarketUpdater.Api/appsettings.Development.json` **só na tua máquina**.

### 2. API (.NET)

```powershell
dotnet run --project src/FmMarketUpdater.Api/FmMarketUpdater.Api.csproj
```

- API e Swagger: http://localhost:5107/swagger
- Health + fontes: http://localhost:5107/health
- Lista de providers: http://localhost:5107/providers

Identidades (fonte + id externo ↔ FM) ficam em `%LOCALAPPDATA%\FmMarketUpdater\app.db`.

### 3. UI (React / Vite)

```powershell
cd frontend
npm install
npm run dev
```

Abre http://localhost:5173. O Vite faz proxy para a API na porta 5107.

### 4. Testes

```powershell
dotnet test FmMarketUpdater.slnx
```

xUnit + FluentAssertions: unitários e SQLite em `tests/FmMarketUpdater.Core.Tests/`; API com `WebApplicationFactory` em `tests/FmMarketUpdater.Api.Tests/`.

## Fluxo no Editor

Há dois modos de chegar ao XML. Os passos 4 e 5 são comuns. O detalhe de jogadores e times está em [`docs/mapeamento.md`](docs/mapeamento.md).

**Revisão** (escolhe o que entra):

1. Importa jogadores do FM com Unique ID (Genie Scout, Blog ou `POST /catalog/players`). Sem isso o matching não tem catálogo. Os clubes já vêm do `club.json`.
2. Na aba Revisão, sincroniza o mercado, um `teamId` ou um `playerId` da fonte.
3. Em cada ficha, confirma o jogador. Se a pontuação não achou ninguém, escreve o Unique ID **curto**. Se o time ficou “a resolver” ou veio o clube errado, escreve o nome como está na database e escolhe-o na lista.
4. Confirma. Sem jogador e sem os dois clubes, Confirmar recusa a linha.

**Mapear database** (varredura, sem confirmação):

1. Abre o FM26 com a database carregada.
2. Abre a aba. Ela lê o `fm.exe` e cruza o mercado recente. Só entra no XML quem tem nome único na database e cujo clube de origem e de destino coincidem com o nome completo ou curto.
3. Descarrega `fm26-database-map.xml`. Homónimos e clubes por resolver ficam de fora; esses tratam-se na Revisão.

**Nos dois casos:**

4. No Pre-Game Editor, importa o XML, confirma as alterações e usa **File → Save Editor Data As…** (FMF).
5. Coloca o FMF na pasta `editor data` do FM26 e inicia um **jogo novo** com esse ficheiro.

O PGE precisa de estar alinhado à database **2620** do jogo. Se o Editor ainda apontar para `2600`, os Unique IDs podem não bater com o save.

## Endpoints principais

| Método | Caminho | Uso |
|---|---|---|
| `GET` | `/health` | Estado, catálogos, providers |
| `GET` | `/providers` | Fontes, se estão configuradas, nota do plano gratuito |
| `GET` | `/clubs?q=` | Busca clube FM |
| `GET` | `/teams?source=&q=` | Busca clube na fonte |
| `GET` | `/transfers?source=` (`team`, `league`, `player`, `page`) | Pesquisa paginada (20/página). Sem filtros = mercado atual |
| `GET` / `POST` / `DELETE` | `/identities` | Vínculos fonte + id externo ↔ Unique ID FM |
| `POST` | `/sync/transfers` | Sync + matching (`source`; `teamId`/`playerId` opcionais = mercado atual; `force`) |
| `GET` | `/matches` | Matches persistidos (`status`, `source`, scope) |
| `POST` | `/matches/bind` | Vincular Unique ID FM (continua em revisão) |
| `POST` | `/matches/confirm` · `/matches/reject` | Decisão de review |
| `GET` / `POST` | `/catalog/players` | Jogadores FM para o matching |
| `POST` | `/export/confirmed` | XML só de matches confirmados |
| `POST` | `/export/from-transfers` | Sync + relatório; XML só se houver confirmados |
| `POST` | `/export/xml` | XML a partir de IDs FM já conhecidos |
| `POST` | `/database/map` | Lê a database ao vivo do `fm.exe`, cruza transferências recentes e devolve o XML |
| `GET` | `/paths` · `/metrics` | Pasta editor data + contadores locais |

## Estrutura

```text
src/FmMarketUpdater.Api/     Minimal API ASP.NET Core 8
src/FmMarketUpdater.Core/    Domínio, providers, XML, SQLite, mappings
tests/FmMarketUpdater.Core.Tests/
tests/FmMarketUpdater.Api.Tests/
frontend/                    React + Vite
docs/                        Plano e análise de arquitetura
```

## Fora do âmbito

- Patch dos `.dat` oficiais
- Endpoints pagos (Sportmonks rumours/odds, iSports live animation, etc.)
- Pack FMF público / SaaS
- Apply automático na aba Revisão (nada entra no XML desse ecrã sem Confirmar). A aba Mapear database é a exceção: exporta por nome único e clubes resolvidos, sem confirmação manual. Ver [`docs/database-map.md`](docs/database-map.md)
- Scraper HTML do Transfermarkt / API não oficial do SofaScore
- football-data.org (não expõe transfers)

Detalhe do desenho: [`docs/mapeamento.md`](docs/mapeamento.md), [`docs/FM26-MARKET-UPDATER-ANALYSIS.md`](docs/FM26-MARKET-UPDATER-ANALYSIS.md), [`docs/database-map.md`](docs/database-map.md) e [`docs/architecture/`](docs/architecture/).
