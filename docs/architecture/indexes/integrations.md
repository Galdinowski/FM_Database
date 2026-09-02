# Índice — Integrations

| Sistema | Tipo | Componente | Finalidade |
|---|---|---|---|
| API-Football v3 | REST HTTPS | `ApiFootballProvider` | teams/players/transfers |
| FMME mapping_codes | Ficheiros JSON locais | `JsonNameMapCatalog` | Nome → Unique ID FM |
| FM26 Pre-Game Editor | XML offline | `EditorXmlExporter` + utilizador | Importar mudanças de clube |
| Vite proxy | Dev gateway | `vite.config.js` | SPA → API :5107 |
| ASP.NET Swagger | Dev UI | Swashbuckle | Explorar rotas |
| FM26 jogo | Consumidor humano do FMF | fora do repo | Novo save (não chamado pela app) |
