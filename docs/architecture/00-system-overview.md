# 00 — Visão do sistema

**Confiança desta secção:** CONFIRMADA (código + csproj + frontend).

## Nome e propósito

**FM26 Market Updater** é uma aplicação **local** que:

1. O admin publica uma janela de transferências da **Bzzoiro** (período até 365 dias, com retoma se a quota cortar). O usuário lê só o publicado. Outros providers continuam na API.
2. A Revisão filtra essa janela e grava até 5 listas. A faixa que pode ir para o XML é a que traz nome de jogador e os dois lados do clube no texto da fonte.
3. Cruza essa lista com uma cópia da database lida do `fm.exe` (até 5 cópias). O jogador entra por nome único; o clube, pelo nome completo ou curto da cópia. Procedimento: [`../mapeamento.md`](../mapeamento.md).
4. Gera **XML** no formato do Pre-Game Editor (PGE) FM26, só com mudanças de clube (`contract.club`).
5. O utilizador importa o XML no PGE, grava FMF e carrega num **save novo**.
6. À parte, o **Editor ao vivo** lê e grava a ficha do jogador na memória do `fm.exe`. O save fica a cargo do jogo.

Não escreve na database oficial `.dat`. A extração e o mapeamento só leem o processo. O editor pede `PROCESS_VM_WRITE`.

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
| Login e perfil Admin/Usuário | Só na UI | `localStorage`; a senha não é verificada; a API não autentica |
| Publicar janela Bzzoiro | Sim | `PUT /window/period`, `POST /window/fetch`, `POST /window/save`, `GET /window` |
| Revisão do publicado (até 5) | Sim | `GET /reviews/preview`, `POST /reviews` |
| Gerar XML de uma revisão salva | Sim | `POST /reviews/{id}/xml` |
| Consultar cópia salva | Sim | `GET /databases/{id}/browse` |
| Editor ao vivo (escreve no `fm.exe`) | Sim | `GET /editor/roster`, `PUT /editor/players/{uid}` |
| Importar catálogo XML do PGE | Não | `POST /catalog/players` (JSON) em vez de XML PGE |
| Cache HTTP genérico / lastSync | Sim | SQLite `http_cache` + `sync_cursors`; iSports ainda cacheia o dump |
| Confirmar / rejeitar match | API sim, SPA não | `POST /matches/confirm`, `/matches/reject` |
| Matching por nome/nascimento/nação/clube | API sim, SPA não | `MatchScorer` + `fm_players` |
| Mapear a database ao vivo e gerar XML | Sim | `POST /databases/extract` grava até 5 cópias; `POST /database/map` cruza uma cópia com a revisão. Ver [`../database-map.md`](../database-map.md) |
| Vários providers de mercado | Sim na API | A janela publicada usa só `IBzzoiroWindowFeed` |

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
    ├── PublishedWindowService → Bzzoiro (período, retoma, rascunho, publicado)
    ├── ReviewArchive → até 5 revisões do publicado
    ├── SavedDatabaseArchive → leitura de fm.exe (até 5 cópias)
    ├── DatabaseMapJoiner → XML PGE
    ├── FmLiveEditor → leitura e escrita na memória do fm.exe
    ├── FootballDataRouter → API-Football / Bzzoiro / Sportmonks / iSports / Transfermarkt
    ├── club.json (RAM)
    └── SQLite (janela, revisões, cópias, identidades, matches, cache)
            │
            ▼
    XML (PGE → FMF → save novo)  ou  gravação no processo + save no jogo
```

## Inventário de entrada / saída

**Entradas**

- Período `dateFrom` / `dateTo` e filtros `team`, `league`, `player` na janela publicada
- `reviewId` e, opcionalmente, `databaseId` de uma cópia já extraída
- Ficha do editor (`FmPlayerWrite`) com o `fm.exe` aberto
- Chaves `ApiFootball:ApiKey`, `Bzzoiro:ApiToken`, `Sportmonks:ApiToken`, `ISports:ApiKey`; flag `Transfermarkt:Enabled`

**Saídas**

- JSON da janela publicada, das revisões, das cópias e da ficha do editor
- XML PGE no campo `xml` (`fm26-database-map.xml` no browser)
- Alteração na memória do `fm.exe` quando o editor grava

## Tamanho

Projeto **pequeno** em código. Dados **grandes** em `club.json` (~4,9 MB, ~90 764 entradas). Um contexto: **transferência de clube FM**.
