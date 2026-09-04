# 00 — Visão do sistema

**Confiança desta secção:** CONFIRMADA (código + csproj + frontend).

## Nome e propósito

**FM26 Market Updater** é uma aplicação **local** que:

1. Lê transferências de futebol em **providers** intercambiáveis (API-Football, Sportmonks, iSports, Transfermarkt wrapper). Só planos gratuitos / trial.
2. Resolve nomes de clubes para Unique IDs do Football Manager via JSON copiado do **FMME**.
3. Exige um vínculo manual (fonte + id externo) → Unique ID curto do FM (`player_identities`).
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
| Vários providers de mercado | Sim | `IFootballDataRouter` + 4 adapters |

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
    ├── FootballDataRouter → API-Football / Sportmonks / iSports / Transfermarkt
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

- `source` + `teamId` / `playerId` da fonte escolhida
- Unique ID curto do FM (digitado na UI)
- Opcionalmente lista de `ClubChange` em `POST /export/xml`
- Chaves `ApiFootball:ApiKey`, `Sportmonks:ApiToken`, `ISports:ApiKey`; flag `Transfermarkt:Enabled`

**Saídas**

- JSON de health, providers, clubes, nações, jogadores, transfers, identidades
- XML PGE (`application/xml` ou campo `xml` no JSON de export)
- Ficheiro `fm26-transfers.xml` (download no browser)

## Tamanho

Projeto **pequeno** em código. Dados **grandes** em `club.json` (~4,9 MB, ~90 764 entradas). Um contexto: **transferência de clube FM**.
