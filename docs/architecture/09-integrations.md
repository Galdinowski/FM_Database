# 09 — Integrações externas

Nenhum token, chave ou connection string real é reproduzido aqui. Campos de secret no repo estão vazios; ver [12-security.md](12-security.md).

Todas as fontes de mercado implementam `IFootballDataProvider`. O host resolve via `IFootballDataRouter` (`source` na query/body). Providers sem chave **não** são chamados.

Retry 429/5xx e gate de concorrência: `ResilientHttp` (partilhado). Logs de 429 omitem query string (para não vazar `api_token` / `api_key`).

---

## 1. API-Football (api-sports) — oficial, free 100 req/dia

```text
ApiFootballProvider
    ↓ GET + header x-apisports-key
https://v3.football.api-sports.io
```

| Campo | Valor |
|---|---|
| Config | `ApiFootball:BaseUrl`, `ApiFootball:ApiKey` / `ApiFootball__ApiKey` |
| Concorrência | 3 |
| Endpoints usados | `teams?search`, `players?team&season&page`, `players?search`, `transfers?team`, `transfers?player` |
| Envelope | `{ response, errors }` |

---

## 2. Sportmonks Football API v3 — oficial, Free forever (2 ligas)

```text
SportmonksProvider
    ↓ GET + query api_token
https://api.sportmonks.com/v3/
```

| Campo | Valor |
|---|---|
| Config | `Sportmonks:ApiToken` / `Sportmonks__ApiToken`; `MaxTransferPages` default 4 |
| Concorrência | 2 |
| Cobertura free | Superliga Dinamarquesa e Scottish Premiership. Sem rumours, odds, xG |
| Endpoints usados | `football/teams/search/{name}`, `football/players/search/{name}`, `football/teams/{id}?include=players.player.nationality`, `football/transfers?include=player;fromTeam;toTeam` (páginas capadas + filtro in-memory por team id), `football/players/{id}?include=transfers.fromTeam;transfers.toTeam` |

Não há N+1: transfers por clube vêm do endpoint paginado de transfers, não de um GET por jogador.

---

## 3. iSports API — oficial, **sem** free permanente (trial 15 dias)

```text
ISportsProvider
    ↓ GET + query api_key
https://api.isportsapi.com/
```

| Campo | Valor |
|---|---|
| Config | `ISports:ApiKey` / `ISports__ApiKey`; `TransferLookbackDays` 30; `TransferCacheMinutes` 6 |
| Concorrência | 1 |
| Envelope | `{ code, message, data }` — HTTP 200 mesmo em erro; `code != 0` → exceção |
| Endpoints usados | `sport/football/team/search`, `sport/football/player/search`, `sport/football/player?teamId=`, `sport/football/transfer?day=` |
| Rate `/transfer` | 1 chamada / 300s. Dump cacheado em memória e filtrado por team/player **sem** segundo HTTP |

---

## 4. Transfermarkt — **não oficial**; wrapper REST gratuito

Não existe API pública da Transfermarkt. A app **não raspa** HTML de transfermarkt.com.

```text
TransfermarktProvider
    ↓ GET (opcional X-API-Key)
Transfermarkt:BaseUrl  (default https://transfermarkt-api.fly.dev)
```

Contrato: [felipeall/transfermarkt-api](https://github.com/felipeall/transfermarkt-api) (`/clubs/search`, `/clubs/{id}/players`, `/clubs/{id}/profile`, `/players/search`, `/players/{id}/transfers`).

| Campo | Valor |
|---|---|
| Ligado? | Só se `Transfermarkt:Enabled=true` **e** BaseUrl preenchido |
| Concorrência | 1 |
| Transfers por clube | Parse de `arrivals`/`departures`/`transfers` no profile, se existirem; senão lista vazia (o wrapper não tem feed de mercado por clube) |
| Remoção | `Enabled=false` — o router deixa de a oferecer |

---

## 5. FMME mapping codes (local)

Cópia em `Data/mapping`. Sem rede ao GitHub em runtime. Ver `NOTICE.txt`.

---

## 6. Football Manager Pre-Game Editor / jogo

`EditorXmlExporter` gera XML; o utilizador importa. A app **não** escreve em `editor data` nem em `.dat`.

---

## 7. Vite dev proxy

Encaminha `/health`, `/providers`, `/teams`, `/clubs`, `/nations`, `/players`, `/transfers`, `/identities`, `/export`, `/matches`, `/sync`, `/catalog`, `/metrics`, `/paths` para `:5107`.

---

## Integrações ausentes

SOAP / GraphQL / gRPC / filas / webhooks / OAuth / pagamento: não.

Endpoints **pagos** (Sportmonks Transfer Rumours, iSports live animation/odds): **não** implementados de propósito.
