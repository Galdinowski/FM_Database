# 12 — Segurança (visão arquitetural)

App local sem utilizadores. Não inventar um modelo de auth que não existe.

## Autenticação e autorização

| Mecanismo | Presente? |
|---|---|
| Login / cookies / JWT | Não |
| ASP.NET Identity / roles | Não |
| Policies / guards / `[Authorize]` | Não |
| API key na API própria | Não |

Qualquer processo na máquina que alcance `:5107` usa a API. CORS restringe **browsers** a origens Vite; clientes não-browser (curl, outras apps) não são bloqueados por CORS.

`AllowedHosts: *` em `appsettings.json`. CONFIRMADO.

## Secrets

Procurado: `password`, `secret`, `token`, `api_key`, `ApiKey`, connection strings, private keys.

| Local | Conteúdo documentável |
|---|---|
| `appsettings.json` `ApiFootball:ApiKey` | `SENSITIVE_VALUE_PRESENT` (campo existe; valor no repo é string vazia) |
| `appsettings.Development.json` `ApiFootball:ApiKey` | `SENSITIVE_VALUE_PRESENT` (vazio) |
| `ApiFootballProvider` header `x-apisports-key` | usa options em memória; **não logar** |
| Connection string SQLite | `Data Source={dbPath}` — path local, sem password |
| Frontend | **não** envia nem lê a chave da API-Football. CONFIRMADO `App.jsx` |

A chave real deve viver em user-secrets / env `ApiFootball__ApiKey` na máquina do utilizador (BYOK). Não há ficheiro de secrets commitado com valor preenchido **neste** snapshot.

Não copiar valores se no futuro o campo for preenchido.

## Criptografia

Nenhuma (sem hash de password, sem TLS custom). HTTPS do perfil `https` é Kestrel dev cert — opcional.

## Armazenamento de credenciais

- Options pattern + header HTTP outbound.
- SQLite só identidades (api id, fm id, nome) — não é credencial.
- `club.json` contém IDs de jogo, não contas de utilizador.

## Superfície de risco local

| Risco | Motivo | Confiança |
|---|---|---|
| API aberta na LAN se bind `0.0.0.0` | `applicationUrl` atual é localhost | PROVÁVEL seguro em launchSettings; `AllowedHosts *` não ajuda se bind mudar |
| CORS any method/header | esperado para SPA local | CONFIRMADA |
| Swagger em todos os ambientes | `UseSwagger` sem `if (Development)` | CONFIRMADA |
| Quota / abuso da chave BYOK | UI pode disparar `/export/from-transfers` repetido; sem cache | CONFIRMADA ausência de cache |

## Middleware

Único middleware custom: captura `InvalidOperationException` e devolve 400 JSON `{ error: message }`. Pode vazar mensagem da API-Football (`errors` serializado) para o cliente. CONFIRMADO `ThrowIfApiError` + middleware. Não há stack trace intencional.
