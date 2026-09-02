# 00 — Visão do sistema

**Confiança desta secção:** CONFIRMADA (código + csproj + frontend).

## Nome e propósito

**FM26 Market Updater** é uma aplicação **local** que:

1. Lê transferências de futebol na **API-Football** (chave do utilizador).
2. Resolve nomes de clubes para Unique IDs do Football Manager via JSON copiado do **FMME**.
3. Exige um vínculo manual jogador API → Unique ID curto do FM (`player_identities`).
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

A solution `FmMarketUpdater.slnx` contém só os três projetos .NET. O frontend é um pacote npm **fora** da solution.

Não há git no repositório (análise de 2026-09-01). Não há Docker, CI/CD nem IaC.

## O que o produto faz hoje (código)

| Capacidade | Existe? | Evidência |
|---|---|---|
| Listar/buscar clubes FM | Sim | `GET /clubs` |
| Listar/buscar nações FM | Sim | `GET /nations` |
| Buscar jogadores/transfers na API | Sim | `GET /players`, `GET /transfers` |
| CRUD de identidades API↔FM | Sim (list + upsert) | `GET/POST /identities` |
| Export XML a partir de IDs FM | Sim | `POST /export/xml` |
| Export XML a partir de transfers | Sim | `POST /export/from-transfers` |
| UI de revisão + gerar XML | Sim | `frontend/src/App.jsx` |
| Importar catálogo XML do PGE | Não | ausente no código |
| Cache HTTP / lastSync | Não | só SQLite de identidades |
| Confirmar / rejeitar match | Não | UI só “Vincular FM UID” |
| Matching automático por nome/nascimento | Código morto | `MatchScorer.ScoreNames` sem chamadores |
| Segundo provider (Transfermarkt etc.) | Não | um único `IFootballDataProvider` |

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
    ├── API-Football
    ├── club.json (RAM)
    └── SQLite identidades
            │
            ▼
    TransferExportService
            │
            ▼
    XML string / download
            │
            ▼
    import manual no PGE → FMF → FM26 (save novo)
```

## Inventário de entrada / saída

**Entradas**

- `teamId` / `playerId` da API-Football
- Unique ID curto do FM (digitado na UI)
- Opcionalmente lista de `ClubChange` em `POST /export/xml`
- Chave `ApiFootball:ApiKey` (config/env)

**Saídas**

- JSON de health, clubes, nações, jogadores, transfers, identidades
- XML PGE (`application/xml` ou campo `xml` no JSON de export)
- Ficheiro `fm26-transfers.xml` (download no browser)

## Tamanho

Projeto **pequeno** em código (~20 ficheiros-fonte relevantes). Dados **grandes** em `club.json` (~4,9 MB, ~90 764 entradas). Análise consolidada, sem divisão extra por bounded context — só existe um contexto: **transferência de clube FM**.
