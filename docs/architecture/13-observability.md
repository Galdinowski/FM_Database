# 13 — Observabilidade

## Logging

| O quê | Onde | Confiança |
|---|---|---|
| Config níveis | `appsettings.json` Default=Information, Microsoft.AspNetCore=Warning | CONFIRMADA |
| Único log de aplicação | `ResilientHttp` `LogWarning` em 429 e 5xx (`{Provider}`, `{Path}` **sem query**) | CONFIRMADA |
| ILogger injetado | quatro providers (via ResilientHttp) | CONFIRMADA |

Não há Serilog, Application Insights, OpenTelemetry, Sentry, métricas Prometheus, audit trail.

Eventos do plano (`SYNC_STARTED`, `PROVIDER_REQUEST`, `PLAYER_MATCHED`, `CHANGE_CREATED`, `EXPORT_COMPLETED`) **não existem**. CONFLITO DOC.

O `LogWarning` usa `FootballJson.PathWithoutQuery` — sem token na query. CONFIRMADO.

## Tracing / metrics / telemetry

Ausentes.

## Frontend

Erros de `fetch` vão para `useState` `error` e render `.err`. Sem analytics. `App.jsx` L50–52, L134–136.

## Onde os erros nascem, tratam-se e propagam

```text
FmId.FromShort/FromLong          → ArgumentOutOfRange / ArgumentException
                                 → não capturado pelo middleware (só InvalidOperationException)
                                 → 500 se chegar à API (ex. FromRaw em /export/xml com valor inválido de FromLong)

JsonNameMapCatalog.ctor          → FileNotFoundException se JSON em falta
ResolveMappingDirectory          → DirectoryNotFoundException
                                 → startup falha (AddFmMarketUpdater)

EditorXmlExporter                → ArgumentException lista vazia
                                 → InvalidOperationException from==to → middleware 400

ApiFootballProvider.EnsureConfigured → InvalidOperationException → 400
Sportmonks / iSports / Transfermarkt idem
ResilientHttp status ≠ 2xx     → InvalidOperationException → 400
ThrowIfApiError / envelope iSports → InvalidOperationException → 400
EnsureSuccessStatusCode após retries → HttpRequestException → 500 (não tratado)

Sqlite / EF                      → exceções EF → 500

Program /clubs etc.              → sem try próprio

frontend api()                   → throw Error(data.error) → UI
```

`FmId.TryFromRaw` engole qualquer `Exception` e devolve false — **não é usado** pelos endpoints (eles chamam `FromRaw`). CONFIRMADO.

## Audit

Não há histórico de quem exportou o quê. XML tem data/hora local e `db_random_id` aleatório.
