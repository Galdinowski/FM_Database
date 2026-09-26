# Índice — Integrations

| Sistema | Tipo | Componente | Finalidade |
|---|---|---|---|
| API-Football v3 | REST HTTPS oficial | `ApiFootballProvider` | free 100/dia, teams/players/transfers por clube |
| Bzzoiro Sports Data | REST HTTPS oficial | `BzzoiroProvider` | free; feed global de transfers atuais |
| Sportmonks v3 | REST HTTPS oficial | `SportmonksProvider` | Free 2 ligas |
| iSports | REST HTTPS oficial | `ISportsProvider` | trial 15 dias; dump transfers cacheado |
| Transfermarkt wrapper | REST não oficial | `TransfermarktProvider` | self-host/demo; `Enabled=false` default |
| FMME mapping_codes | Ficheiros JSON locais | `JsonNameMapCatalog` | Nome → Unique ID FM |
| FM26 Pre-Game Editor | XML offline | `EditorXmlExporter` + utilizador | Importar mudanças de clube |
| Vite proxy | Dev gateway | `vite.config.js` | SPA → API :5107 |
| ASP.NET Swagger | Dev UI | Swashbuckle | Explorar rotas |
| FM26 jogo | Consumidor humano do FMF | fora do repo | Novo save |
