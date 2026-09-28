# FM26 Market Updater

Aplicação **local** para atualizar o database pré-jogo do Football Manager 2026: busca transferências em APIs de futebol (planos gratuitos / trial), mapeia clubes para Unique IDs do FM e gera **XML** importável no Pre-Game Editor.

O utilizador importa o XML no Editor, grava um ficheiro **FMF** e carrega-o num **save novo**. O projeto não altera os `.dat` oficiais. O Editor ao vivo escreve na memória do `fm.exe`; quem grava o save é o jogo.

Repositório: [Galdinowski/FM_Database](https://github.com/Galdinowski/FM_Database).

## O que faz

1. O admin define um período (no máximo 365 dias), puxa o feed da **Bzzoiro** e **publica** essa janela. O usuário só consulta o que foi publicado.
2. A Revisão filtra essa janela (time, liga, jogador) e separa movimentos com nome e os dois clubes no texto dos incompletos. Cabem **5 revisões** salvas. Isso ainda não é o Unique ID do FM.
3. **Gerar XML** e **Mapear database** cruzam uma revisão salva com jogadores e clubes lidos do `fm.exe` (ou de uma das 5 cópias). O nome tem de ser único e os clubes têm de bater com a cópia. O XML muda só o clube do contrato (`contract.club`) no PGE FM26 (database **2620**).
4. **Ver database** lista a cópia (UID curto e longo). **Editor ao vivo** altera o jogador na memória do processo.

O procedimento está em [`docs/mapeamento.md`](docs/mapeamento.md). A leitura de memória está em [`docs/database-map.md`](docs/database-map.md). Ligas e copas (nome, país, tipo) saem do vetor de competições do `fm.exe`, descrito nessa mesma leitura.

A UI tem **Mercado**, **Revisão**, **Gerar XML**, **Mapear database**, **Ver database**, **Editor ao vivo** e **Integrações**. O login aceita qualquer nome e senha. O perfil Admin/Usuário fica no browser e a API não autentica. Usuário não vê Integrações nem publica o mercado.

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

O detalhe de jogadores e times está em [`docs/mapeamento.md`](docs/mapeamento.md).

1. No Mercado, como admin, define o período, puxa a Bzzoiro e publica.
2. Na Revisão, filtra e salva a lista (até 5).
3. Com o FM26 aberto e a database carregada, extrai uma cópia em **Mapear database** (até 5). Depois o jogo pode ficar fechado.
4. **Gerar XML** usa a faixa completa da revisão salva contra o jogo aberto ou uma cópia. **Mapear database** usa a revisão inteira e mostra quem ficou de fora (homónimo, sem jogador, clube por resolver).
5. No Pre-Game Editor, importa o XML e usa **File → Save Editor Data As…** (FMF). Coloca o FMF na pasta `editor data` e inicia um **jogo novo**.

O PGE precisa de estar alinhado à database **2620**. Se o Editor ainda apontar para `2600`, os Unique IDs podem não bater com o save.

O **Editor ao vivo** é outro caminho: com um save aberto, altera o jogador na memória do `fm.exe` e o utilizador grava o jogo. Não gera XML.

## Endpoints principais

| Método | Caminho | Uso |
|---|---|---|
| `GET` | `/health` | Estado, catálogos, providers |
| `GET` | `/providers` | Fontes, se estão configuradas, nota do plano gratuito |
| `GET` | `/clubs?q=` | Busca clube FM |
| `GET` | `/teams?source=&q=` | Busca clube na fonte |
| `GET` / `PUT` / `POST` | `/window/state`, `/window/period`, `/window/fetch`, `/window/save` | Período, pesquisa Bzzoiro com retoma, rascunho e publicação |
| `GET` | `/window`, `/window/draft` | Lista publicada ou rascunho (`team`, `league`, `player`, `page`, 20/página) |
| `GET` / `POST` / `DELETE` | `/reviews`, `/reviews/preview` | Pré-visualiza, grava (máx. 5) e apaga revisões do mercado publicado |
| `POST` | `/reviews/{id}/xml` | XML da faixa completa dessa revisão contra o jogo ou uma cópia (`databaseId`) |
| `POST` | `/databases/extract` | Lê o `fm.exe` e grava uma cópia (máx. 5) |
| `GET` / `DELETE` | `/databases`, `/databases/{id}/browse` | Lista, apaga e consulta jogadores ou clubes da cópia |
| `POST` | `/database/map` | Cruza uma revisão salva (`reviewId`) com uma cópia (`databaseId` opcional = jogo aberto) |
| `GET` / `PUT` | `/editor/roster`, `/editor/players/{uid}` | Lê e grava o jogador na memória do `fm.exe` |
| `GET` | `/paths` · `/metrics` | Pasta editor data + contadores locais |

A API ainda expõe o pipeline antigo de matching (`/sync/transfers`, `/matches/confirm`, `/export/confirmed`, `/identities`, `/catalog/players`). A SPA não o chama.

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

- Patch dos `.dat` oficiais. O Editor ao vivo escreve na memória do processo; o Mapear database só lê
- Endpoints pagos (Sportmonks rumours/odds, iSports live animation, etc.)
- Pack FMF público / SaaS
- Autenticação real. O ecrã de login não verifica senha e o perfil não protege a API
- Scraper HTML do Transfermarkt / API não oficial do SofaScore
- football-data.org (não expõe transfers)

Detalhe do desenho: [`docs/mapeamento.md`](docs/mapeamento.md), [`docs/FM26-MARKET-UPDATER-ANALYSIS.md`](docs/FM26-MARKET-UPDATER-ANALYSIS.md), [`docs/database-map.md`](docs/database-map.md) e [`docs/architecture/`](docs/architecture/).
