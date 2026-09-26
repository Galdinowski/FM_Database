# 00 — Visão do sistema

**Confiança desta secção:** CONFIRMADA (código + csproj + frontend).

## Nome e propósito

**FM26 Market Updater** é uma aplicação **local** que:

1. Lê transferências de futebol em **providers** intercambiáveis (API-Football, Bzzoiro, Sportmonks, iSports, Transfermarkt wrapper). Só planos gratuitos / trial.
2. Resolve nomes de clubes para Unique IDs do Football Manager. Na Revisão, via JSON copiado do **FMME** (`club.json`), com correção manual na ficha. No Mapear database, por nome completo ou curto lido na memória do `fm.exe`.
3. Resolve o jogador da fonte para o Unique ID curto do FM. Na Revisão: catálogo `fm_players`, vínculo em `player_identities`, ou UID escrito na ficha; o XML desse ecrã só sai depois de Confirmar. No Mapear database: nome normalizado único, sem confirmação. Procedimento: [`../mapeamento.md`](../mapeamento.md).
4. Gera **XML** no formato do Pre-Game Editor (PGE) FM26, só com mudanças de clube (`contract.club`).
5. O utilizador importa o XML no PGE, grava FMF e carrega num **save novo**.

Não escreve na database oficial `.dat` do jogo.

## Tipo de arquitetura encontrada

Não é monorepo de pacotes, não é microsserviços, não é biblioteca publicável.

É um **híbrido local**:

```text
SPA React (Vite, porta 5173)
        HTTP (proxy / CORS)
ASP.NET Core Minimal API (porta 5107)
        referências de projeto
Class library Core (domínio + aplicação + infra)
        ficheiros JSON + SQLite local
```

A solution `FmMarketUpdater.slnx` contém Api, Core e os dois projetos de teste. O frontend é um pacote npm **fora** da solution.

## O que o produto faz hoje (código)

| Capacidade | Existe? | Evidência |
|---|---|---|
| Listar/buscar clubes FM | Sim | `GET /clubs` |
| Listar/buscar nações FM | Sim | `GET /nations` |
| Listar providers e plano gratuito | Sim | `GET /providers`, `/health` |
| Buscar clubes na fonte | Sim | `GET /teams?source=&q=` |
| Buscar jogadores/transfers na fonte | Sim | `GET /players`, `GET /transfers` |
| CRUD de identidades fonte↔FM | Sim (list + upsert + delete) | `GET/POST/DELETE /identities` |
| Export XML a partir de IDs FM | Sim | `POST /export/xml` |
| Export XML a partir de transfers | Sim; XML só confirmados | `POST /export/from-transfers`, `/export/confirmed` |
| UI de revisão + gerar XML | Sim | `frontend/src/App.jsx` (Confirmar / Rejeitar) |
| Importar catálogo XML do PGE | Não | `POST /catalog/players` (JSON) em vez de XML PGE |
| Cache HTTP genérico / lastSync | Sim | SQLite `http_cache` + `sync_cursors`; iSports ainda cacheia o dump |
| Confirmar / rejeitar match | Sim | `POST /matches/confirm`, `/matches/reject` |
| Matching por nome/nascimento/nação/clube | Sim | `MatchScorer.ScorePlayer` + catálogo `fm_players` |
| Mapear a database ao vivo e gerar XML | Sim | `POST /database/map`; ver [`../database-map.md`](../database-map.md) |
| Vários providers de mercado | Sim | `IFootballDataRouter` + 5 adapters |

## Fronteira do sistema

```text
[Utilizador]
    │
    ├─ React UI
    ├─ Swagger / .http
    │
    ▼
FmMarketUpdater.Api
    │
    ├── FootballDataRouter → API-Football / Bzzoiro / Sportmonks / iSports / Transfermarkt
    ├── club.json (RAM)
    └── SQLite (identidades, fm_players, player_matches, http_cache, sync_cursors)
            │
            ▼
    PlayerMatchService → review Confirm/Reject
            │
            ▼
    TransferExportService (só confirmados)
            │
            ▼
    XML string / download
            │
            ▼
    import manual no PGE → FMF → FM26 (save novo)
```

## Inventário de entrada / saída

**Entradas**

- `source` + opcionalmente `teamId` / `playerId` da fonte escolhida (sem IDs = mercado atual)
- Unique ID curto do FM (digitado na UI)
- Opcionalmente lista de `ClubChange` em `POST /export/xml`
- Chaves `ApiFootball:ApiKey`, `Bzzoiro:ApiToken`, `Sportmonks:ApiToken`, `ISports:ApiKey`; flag `Transfermarkt:Enabled`

**Saídas**

- JSON de health, providers, clubes, nações, jogadores, transfers, identidades
- XML PGE (`application/xml` ou campo `xml` no JSON de export)
- Ficheiro `fm26-transfers.xml` (download no browser)

## Tamanho

Projeto **pequeno** em código. Dados **grandes** em `club.json` (~4,9 MB, ~90 764 entradas). Um contexto: **transferência de clube FM**.
