# 09 — Integrações externas

Nenhum token, chave ou connection string real é reproduzido aqui. Campos de secret no repo estão vazios; ver [12-security.md](12-security.md).

---

## 1. API-Football (api-sports)

```text
Sistema: API-Football v3
    ↓
Componente: ApiFootballProvider : IFootballDataProvider
    ↓
Métodos: SearchTeamsAsync, GetPlayersByTeamAsync, SearchPlayersAsync,
         GetTransfersByTeamAsync, GetTransfersByPlayerAsync
    ↓
Enviado: GET relativo; header x-apisports-key; query team/player/season/search/page
    ↓
Recebido: JSON { response: [...], errors: ... } → records Domain External*
    ↓
Config: ApiFootball:BaseUrl, ApiFootball:ApiKey
        env ApiFootball__ApiKey (citado na exceção)
```

| Campo | Valor | Confiança |
|---|---|---|
| Base default | `https://v3.football.api-sports.io` | CONFIRMADA `ApiFootballOptions` + `appsettings.json` |
| Auth | header `x-apisports-key` | CONFIRMADA |
| Timeout | 30s | CONFIRMADA DI |
| Quota free | 100 req/dia | INFERIDA (plano + docs do vendor; não enforced no código) |
| ToS redistribuição | plano proíbe pack público | DOC, não código |

Parse relevante:

- Teams: `response[].team.{id,name}`
- Players: `response[].player.{id,name,birth.date,nationality}` + primeiro `statistics[].team`
- Transfers: `response[].player` + `transfers[]` com `teams.out` / `teams.in`

Erros da API (`errors` não vazio) → `InvalidOperationException`.

---

## 2. FMME mapping codes (local)

```text
Sistema: Football Manager Massive Editor (GitHub AlessandroCarcangiu/fm-pre-game-massive-editor)
    ↓
Componente: ficheiros Data/mapping + JsonNameMapCatalog
    ↓
Métodos: ctor / Resolve / All
    ↓
Enviado: nenhum (leitura local)
    ↓
Recebido: mapa nome → id FM
    ↓
Config: paths candidatos em ResolveMappingDirectory
```

Não há chamada de rede ao GitHub em runtime. São cópias no repo. CONFIRMADO `NOTICE.txt`.

---

## 3. Football Manager Pre-Game Editor / jogo

```text
Sistema: PGE + FM26
    ↓
Componente responsável: EditorXmlExporter (gera); utilizador (importa)
    ↓
Métodos: ExportClubChanges
    ↓
Dados enviados: XML record/db_changes (clube do jogador)
    ↓
Dados recebidos: nenhum (fora de processo)
    ↓
Config: FmEditorConstants
```

A app **não** localiza pastas do Epic/Steam nem escreve em `editor data`. O plano descrevia descoberta de pastas; **código não faz isso**. CONFLITO DOC.

---

## 4. Vite dev proxy

Não é um sistema de negócio. Encaminha o browser `localhost:5173` para `localhost:5107`. Sem proxy, a UI dependeria de CORS (já permitido para essas origens).

---

## Integrações ausentes (procuradas)

| Tipo | Resultado |
|---|---|
| SOAP / GraphQL / gRPC | Não |
| Filas / eventos / webhooks | Não |
| Storage cloud | Não |
| OAuth / Identity Server | Não |
| Pagamento / fiscal | Não |
| Transfermarkt / Sportmonks | Explicitamente fora do plano; sem código |

---

## Superfície HTTP interna (não externa)

A API é o backend local. Contrato útil para agentes:

Ver tabela de endpoints em [05-call-graph.md](05-call-graph.md).
