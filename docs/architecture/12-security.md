# 12 — Segurança (visão arquitetural)

App local. O ecrã de login não autentica. Não tratar o perfil da UI como autorização.

## Autenticação e autorização

| Mecanismo | Presente? |
|---|---|
| Login na SPA | Sim, cosmético: qualquer nome e senha entram (`LoginPage`) |
| Perfil Admin/Usuário | Só `localStorage` (`fm-market-role`). Esconde Integrações e a publicação. A API ignora o perfil |
| Cookies / JWT / ASP.NET Identity / `[Authorize]` | Não |
| API key na API própria | Não |

Qualquer processo na máquina que alcance `:5107` usa a API, incluindo `PUT /editor/players` (escrita no `fm.exe`) e `POST /window/save`. CORS restringe **browsers** a origens Vite; clientes não-browser não são bloqueados por CORS.

`AllowedHosts: *` em `appsettings.json`. CONFIRMADO.

## Secrets

Procurado: `password`, `secret`, `token`, `api_key`, `ApiKey`, connection strings, private keys.

| Local | Conteúdo documentável |
|---|---|
| `appsettings.json` chaves ApiFootball / Sportmonks / ISports / Transfermarkt | `SENSITIVE_VALUE_PRESENT` (valores no repo vazios; Transfermarkt Enabled=false) |
| Headers/query outbound | `x-apisports-key`, `api_token`, `api_key` — **não logar** a query |
| Frontend | **não** envia nem lê chaves. CONFIRMADO `App.jsx` |

A chave real deve viver em user-secrets / env `ApiFootball__ApiKey` na máquina do utilizador (BYOK). Não há ficheiro de secrets commitado com valor preenchido **neste** snapshot.

Não copiar valores se no futuro o campo for preenchido.

## Criptografia

Nenhuma (sem hash de password, sem TLS custom). HTTPS do perfil `https` é Kestrel dev cert — opcional.

## Armazenamento de credenciais

- Options pattern + header HTTP outbound.
- SQLite identidades (`Source`, `ExternalPlayerId`, fm id, nome) — não é credencial.
- `club.json` contém IDs de jogo, não contas de utilizador.

## Superfície de risco local

| Risco | Motivo | Confiança |
|---|---|---|
| API aberta na LAN se bind `0.0.0.0` | `applicationUrl` atual é localhost | PROVÁVEL seguro em launchSettings; `AllowedHosts *` não ajuda se bind mudar |
| CORS any method/header | esperado para SPA local | CONFIRMADA |
| Swagger em todos os ambientes | `UseSwagger` sem `if (Development)` | CONFIRMADA |
| Quota / abuso da chave BYOK | `POST /window/fetch` percorre páginas da Bzzoiro | CONFIRMADA |
| Escrita no processo do jogo | `FmLiveEditor` usa `WriteProcessMemory`; a extração não | CONFIRMADA |
| Perfil tratado como auth | Não é. Um usuário da UI continua a poder chamar a API | CONFIRMADA |

## Middleware

Único middleware custom: captura `InvalidOperationException` → 400 `{ error }`. `ResilientHttp` pode incluir um recorte do body HTTP (sem query) na mensagem. Não há stack trace intencional.
