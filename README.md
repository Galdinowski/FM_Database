# FM26 Market Updater

Aplicação **local** para atualizar o database pré-jogo do Football Manager 2026: busca transferências na [API-Football](https://www.api-football.com/), mapeia clubes para Unique IDs do FM e gera **XML** importável no Pre-Game Editor.

O utilizador importa o XML no Editor, grava um ficheiro **FMF** e carrega-o num **save novo**. Este projeto **não altera** os `.dat` oficiais do jogo.

Repositório: [Galdinowski/FM_Database](https://github.com/Galdinowski/FM_Database).

## O que faz

1. Lê transferências por clube ou jogador (chave da API-Football do próprio utilizador — BYOK).
2. Resolve nomes de clubes para IDs do FM via JSON copiado do [FMME](https://github.com/AlessandroCarcangiu/fm-pre-game-massive-editor).
3. Exige um vínculo **manual** jogador API → Unique ID curto do FM.
4. Exporta só mudanças de clube (`contract.club`) no formato do PGE FM26 (database **2620**).

A UI tem dois ecrãs: **Revisão de matches** e **Gerar XML**.

## Requisitos

- [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0)
- [Node.js](https://nodejs.org/) 18+ (para a UI)
- Conta gratuita na API-Football e a chave (`x-apisports-key`)
- Football Manager 2026 + Pre-Game Editor (para importar o XML)

## Como executar

### 1. Chave da API

Não commits a chave. Define-a por variável de ambiente (PowerShell):

```powershell
$env:ApiFootball__ApiKey = "COLE_A_CHAVE_AQUI"
```

Ou preenche `ApiFootball:ApiKey` em `src/FmMarketUpdater.Api/appsettings.Development.json` **só na tua máquina**.

### 2. API (.NET)

Na raiz do repositório:

```powershell
dotnet run --project src/FmMarketUpdater.Api/FmMarketUpdater.Api.csproj
```

- API e Swagger: http://localhost:5107/swagger
- Health: http://localhost:5107/health

As identidades jogador API ↔ FM ficam em `%LOCALAPPDATA%\FmMarketUpdater\app.db`.

### 3. UI (React / Vite)

Noutro terminal:

```powershell
cd frontend
npm install
npm run dev
```

Abre http://localhost:5173. O Vite faz proxy dos endpoints para a API na porta 5107.

### 4. Testes

```powershell
dotnet test FmMarketUpdater.slnx
```

## Fluxo no Editor

1. Na UI, carrega transferências (ex.: teamId `50` = Manchester City na API-Football).
2. Vincula cada jogador ao Unique ID curto do FM (o que vês no Editor).
3. Gera e descarrega o XML.
4. No Pre-Game Editor, importa o XML, confirma as alterações e usa **File → Save Editor Data As…** (FMF).
5. Coloca o FMF na pasta `editor data` do FM26 e inicia um **jogo novo** com esse ficheiro.

O PGE precisa de estar alinhado à database **2620** do jogo. Se o Editor ainda apontar para `2600`, os Unique IDs podem não bater com o save.

## Endpoints principais

| Método | Caminho | Uso |
|---|---|---|
| `GET` | `/health` | Estado e tamanho dos catálogos |
| `GET` | `/clubs?q=` | Busca clube FM |
| `GET` | `/transfers?teamId=` ou `?playerId=` | Transferências na API-Football |
| `GET` / `POST` | `/identities` | Vínculos API ↔ Unique ID FM |
| `POST` | `/export/from-transfers` | XML + relatório de matches |
| `POST` | `/export/xml` | XML a partir de IDs FM já conhecidos |

## Estrutura

```text
src/FmMarketUpdater.Api/     Minimal API ASP.NET Core 8
src/FmMarketUpdater.Core/    Domínio, API-Football, XML, SQLite, mappings
tests/FmMarketUpdater.Core.Tests/
frontend/                    React + Vite
docs/                        Plano e análise de arquitetura
```

## Fora do âmbito

- Patch dos `.dat` oficiais
- Transfermarkt ou outros providers
- Pack FMF público / SaaS
- Matching automático sem revisão (sem Unique ID gravado não exporta)

Detalhe do desenho e das decisões: [`docs/FM26-MARKET-UPDATER-ANALYSIS.md`](docs/FM26-MARKET-UPDATER-ANALYSIS.md) e [`docs/architecture/`](docs/architecture/).
