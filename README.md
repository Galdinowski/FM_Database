# FM26 Market Updater

Aplicação **local** para atualizar o database pré-jogo do Football Manager 2026: busca transferências em APIs de futebol (planos gratuitos / trial), mapeia clubes para Unique IDs do FM e gera **XML** importável no Pre-Game Editor.

O utilizador importa o XML no Editor, grava um ficheiro **FMF** e carrega-o num **save novo**. Este projeto **não altera** os `.dat` oficiais do jogo.

Repositório: [Galdinowski/FM_Database](https://github.com/Galdinowski/FM_Database).

## O que faz

1. Lê transferências por clube ou jogador numa fonte configurada (chave do próprio utilizador — BYOK).
2. Resolve nomes de clubes para IDs do FM via JSON copiado do [FMME](https://github.com/AlessandroCarcangiu/fm-pre-game-massive-editor).
3. Exige um vínculo **manual** jogador da fonte → Unique ID curto do FM.
4. Exporta só mudanças de clube (`contract.club`) no formato do PGE FM26 (database **2620**).

A UI tem dois ecrãs: **Revisão de matches** e **Gerar XML**. A fonte escolhe-se no seletor (só as que tiverem chave/flag).

## Fontes (só modelo gratuito)

| Fonte | Plano gratuito | Config | Notas |
|---|---|---|---|
| **API-Football** | 100 req/dia | `ApiFootball__ApiKey` | Transfers por `teamId` ou `playerId` |
| **Sportmonks** | Free forever | `Sportmonks__ApiToken` | Só Superliga Dinamarquesa e Scottish Premiership. Sem rumores/odds |
| **iSports** | Trial 15 dias (não há free permanente) | `ISports__ApiKey` | `/transfer` 1 chamada / 300s; a app cacheia o dump |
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

## Fluxo no Editor

1. Na UI, escolhe a fonte, carrega transferências (ex.: API-Football `teamId` `50` = Manchester City).
2. Vincula cada jogador ao Unique ID curto do FM (o que vês no Editor).
3. Gera e descarrega o XML.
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
| `GET` | `/transfers?source=&teamId=` ou `playerId=` | Transferências |
| `GET` / `POST` | `/identities` | Vínculos fonte + id externo ↔ Unique ID FM |
| `POST` | `/export/from-transfers` | XML + relatório (`source`, `teamId` / `playerId`) |
| `POST` | `/export/xml` | XML a partir de IDs FM já conhecidos |

## Estrutura

```text
src/FmMarketUpdater.Api/     Minimal API ASP.NET Core 8
src/FmMarketUpdater.Core/    Domínio, providers, XML, SQLite, mappings
tests/FmMarketUpdater.Core.Tests/
frontend/                    React + Vite
docs/                        Plano e análise de arquitetura
```

## Fora do âmbito

- Patch dos `.dat` oficiais
- Endpoints pagos (Sportmonks rumours/odds, iSports live animation, etc.)
- Pack FMF público / SaaS
- Matching automático sem revisão (sem Unique ID gravado não exporta)
- Scraper HTML do Transfermarkt

Detalhe do desenho: [`docs/FM26-MARKET-UPDATER-ANALYSIS.md`](docs/FM26-MARKET-UPDATER-ANALYSIS.md) e [`docs/architecture/`](docs/architecture/).
