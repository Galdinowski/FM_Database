# FM26 Market Updater — Plano técnico

Documento de análise e planeamento. **Não é implementação.**  
Nada abaixo autoriza escrever código até aprovação explícita deste plano.

Idioma de trabalho: português do Brasil.

---

## 1. Decisões fechadas (grelha)

| Tema | Decisão |
|---|---|
| Job | Atualizar o **database pré-jogo** via pack de Editor, para **novo save**. |
| Write-path | Gerar **XML** importável no Pre-Game Editor. O utilizador importa, grava **FMF**, carrega no jogo. Sem patch de `.dat`. |
| Produto agora | App **local**: ASP.NET + React. Sem pack público, sem SaaS, sem comercial. |
| Dados | **€0.** Uma fonte: **API-Football** free. **BYOK** (o utilizador cola a chave dele). |
| Transfermarkt | Fora. Sem adapter. |
| Catálogo FM | Export **XML do PGE**, alinhado à DB **2620** (a mesma do jogo). |
| Matching | Nome + nascimento + nacionalidade + clube. Revisão obrigatória. Sem auto-apply. |
| UI v1 | Dois ecrãs: rever matches / gerar XML. |
| Código | 2 projetos C# (`Api` + `Core`) + React (Vite). Nível júnior/pleno. |
| Kill switch | Se o XML não for aceite pelo Editor, ou não aparecer no jogo 26.2, o projeto **para**. |
| Fora deste plano | Pack para download, web comercial, 4 providers, 7 assemblies, parser de `.dat`. |

“Posso publicar um `.fmf` no futuro” fica como risco **teu**, fora da arquitetura atual.

---

## 2. O que existe nesta máquina

Instalação **Epic Games**, não Steam. Sem Workshop. Sem saves. Sem pasta `Documents\Sports Interactive`.

| Item | Caminho / facto |
|---|---|
| Jogo | `E:\Program Files\Epic Games\FootballManager26\fm.exe` (~7,5 GB) |
| Editor | `E:\Program Files\Epic Games\FM26PreGameEditor\editor.exe` (~0,67 GB) |
| DB do jogo (ativa) | `...\FootballManager26\shared\data\database\db\2620\2620_fm\` — versão **26.2.0** |
| DB do Editor (atual) | `...\FM26PreGameEditor\shared\data\database\db\2600\2600_fm\` — versão **26.0.0** |
| Preferência do jogo | `...\Football Manager 26\Preferences\...\database_location.xml` → `2620_fm` |
| Preferência do Editor | `...\Editor 26\Preferences\...\database_location.xml` → `2600_fm` |
| Editor data do utilizador | `C:\Users\Arthu\AppData\Local\Sports Interactive\Football Manager 26\cloud\editor data\` (só `config.xml`) |

**Ação obrigatória antes do primeiro export (Q32 A):** apontar o PGE à pasta `2620` do jogo, ou copiar `db\2620` do jogo para o Editor (com backup da `2600`). Sem isto, os Unique IDs do catálogo podem não ser os do jogo que jogas.

---

## 3. Formatos encontrados

### 3.1 Database oficial (não mexer)

Dentro de `2620_fm`:

- `2620_fm.xml` — metadados (nome, autor SI, versão). Não é o plantel.
- `people_db.dat`, `basic_people_db.dat`, `client_db.dat`, `server_db.dat`, `summary.dat`, históricos `pl_hist_*` / `non_pl_hist_*` — binário SI (`tad.`) + compressão zstd (`28 B5 2F FD`).
- Pastas `lnc` / `dbc` / `edt` — patches de nomes, licenças e regras. Os `.lnc` do FMScout têm *alguns* Unique IDs, sem nascimento/clube. **Não são catálogo.**

**Leitura:** não há biblioteca madura e fiável para FM26 destes `.dat`. Não vamos escrever um parser.

**Escrita:** proibida neste projeto (Q4). Risco de corromper o jogo.

### 3.2 Pack de Editor (write-path)

Caminho oficial SI ([suporte SEGA](https://support.sega.com/hc/en-gb/articles/14960434210321-What-is-the-Football-Manager-Pre-Game-Editor-and-How-do-I-use-it)):

1. Alterar no PGE (ou importar XML).
2. `File > Save Editor Data As…` com FMF.
3. Colocar na pasta `editor data`.
4. Novo jogo → selecionar o ficheiro.

A comunidade FM26 (ex.: packs Pr0/FMTU) distribui `.fmf` nessa pasta. O jogo também historicamente lista **XML** em `editor data`.

Nesta máquina a pasta efetiva é a de **AppData Local / cloud**, não `Documents`. A app **não assume caminho fixo**: descobre (registo Epic, preferências, pastas conhecidas) e deixa o utilizador confirmar.

### 3.3 XML do Editor

O PGE exporta **alterações** (e registos que marcaste), não um dump oficial de 100k pessoas. O XML usa Unique IDs longos; a comunidade documenta a relação com o UID in-game via constante de Fermat `4294967297` (validar no XML **real** que exportares — não tratar post de fórum como schema).

O schema exato do FM26 **só fica fechado** quando existir um export teu de 2620. Até lá, o exporter é uma hipótese.

`.fmf` de editor data: contentor proprietário. Gerar FMF sem o Editor está **fora da v1**.

---

## 4. Estratégia de exportação (comparada)

| Estratégia | Viável agora? | Notas |
|---|---|---|
| A. Patchar `.dat` do jogo | Não | Q4 + risco + formato fechado |
| B. Editor Data FMF direto | Depois | Precisa de gerador FMF maduro; não há um em que assentar |
| C. XML → import no PGE → FMF | **Sim (v1)** | Única porta documentada pela SI |
| D. Biblioteca open source `.fmf` | Não para v1 | Avaliar de novo só depois de C funcionar |
| E. Automatizar UI do Editor | Não | Frágil; não é write-path |
| F. Plugin / memória do save | Não | Outro produto (save a correr), outro ToS |

**Recomendação:** só C até o kill-switch passar.

---

## 5. APIs

Orçamento €0 + BYOK. Uma implementação.

### API-Football (única fonte deste plano)

- Auth: chave no header / query. A chave **nunca** vai para o React. Fica em config local / user-secrets / env da máquina.
- Transfers: `GET /transfers?player=` **ou** `GET /transfers?team=`. Não existe “todas as transferências desde data”.
- Free: **100 pedidos/dia**, endpoints iguais ao pago; histórico mais curto.
- Implicação: o sync é **por clube** (lote da liga do catálogo), com cache, não um varrimento mundial.
- Paginação / 429: tratar; não disparar `Task.WhenAll` sem limite.
- ToS: a API-Football **não concede licença de publicação** dos dados em produtos/sites. Por isso este plano **não** publica pack gerado com essa chave.

Sportmonks, iSports: interfaces podem existir no papel (`ITransferProvider`); **não implementar**.  
football-data.org: sem transfers no free.  
Transfermarkt: excluído.

---

## 6. Arquitetura

```text
React (Vite)  ──HTTP──►  FmMarketUpdater.Api
                              │
                              ▼
                       FmMarketUpdater.Core
                         Domain
                         Application (services)
                         Infrastructure
                            ├── ApiFootballProvider
                            ├── FmCatalogImporter (XML PGE)
                            ├── EditorXmlExporter
                            └── Sqlite (matches, identidades)
                              │
                              ▼
                    XML  →  (tu) PGE  →  FMF  →  jogo
```

Dois projetos C#:

- `src/FmMarketUpdater.Api` — Minimal APIs, CORS localhost, nada de regra de negócio.
- `src/FmMarketUpdater.Core` — pastas Domain / Application / Infrastructure.

React: `frontend/`.

Interfaces **só** onde há (ou vai haver) duas implementações reais:

- `ITransferProvider`
- `IFmCatalog`
- `IEditorXmlExporter`
- `IPlayerMatchStore` (SQLite)

Sem `IRepository<T>` genérico. Repository **só** para SQLite. Gerar XML é `IEditorXmlExporter`, não repositório. Sem MediatR, AutoMapper, 7 `.csproj`.

Estado local: **SQLite** no perfil do utilizador (catálogo importado, identidades externas, decisões de review, lastSync).

---

## 7. Modelo interno (mínimo)

Não usar DTOs da API-Football no domínio.

- `FmPlayer` — UniqueId, nomes, BirthDate, Nationality, ClubUniqueId, Position
- `FmClub` — UniqueId, Name, Nation
- `ExternalPlayer` / `ExternalClub` — Ids da API-Football + dados normalizados
- `PlayerExternalIdentity` — FmUniqueId ↔ ApiFootballId (quando confirmado)
- `PlayerMatch` — candidatos, score, fatores, estado (`Review` / `Confirmed` / `Rejected`)
- `Transfer` — player, from, to, date, type, fee (normalizado)
- `ChangeSet` — transferências confirmadas a exportar
- `TransferEvidence` — nesta v1, uma fonte só; o campo existe para não pintar o modelo num canto

Preservar sempre o nome original **e** o normalizado (Unicode, sem acentos, lowercase, tokens; partículas `da/de/dos` não se apagam do original).

---

## 8. Matching

Não: `players.First(x => x.Name == apiName)`.

Ordem:

1. Identidade já gravada (`ApiFootballId` → FM UniqueId) → não rematch.
2. Bloqueio em lote: dicionários por data de nascimento, nacionalidade, clube, nome normalizado.
3. Fuzzy **só** dentro do bloco (não contra 100k).
4. Score **configurável**, conservador. Pesos iniciais a calibrar no lote real — não copiar 100/40/30 de slide.

Direção (não valores finais):

- Identidade conhecida: fecha o match.
- Nascimento igual: peso alto.
- Nome exacto normalizado: médio-alto.
- Nome fuzzy: médio, nunca suficiente sozinho.
- Nacionalidade: baixo-médio.
- Clube atual: médio (cuidado com B/academia/nome parecido).
- Posição: baixo.

Limiares **v1**:

- Nada de `AUTOMATIC_MATCH`. Tudo que pontuar vai a **REVIEW**.
- Abaixo de um mínimo: `NO_MATCH` (não sugerir).
- Empate ou dois candidatos próximos: `REVIEW` com os dois.

Falso positivo é pior do que deixar para revisão.

Anti-N+1: carregar catálogo e identidades de uma vez; lookup em memória; HTTP da API-Football por **clube** em lote, com cache e limite de concorrência (ex.: 2–4); SQLite em bulk; `AsNoTracking` nas leituras.

---

## 9. Cache, sync, resiliência

- Cache persistente (SQLite) de respostas por `provider + endpoint + params`, TTL por tipo (clubes/jogadores longos; transfers mais curtos, ex. 12–24 h).
- Incremental: `lastSyncAt` por clube. A API não tem cursor global; o “incremental” é “não voltar a pedir o mesmo clube dentro do TTL”.
- Timeout, retry com backoff + jitter, respeito a 429, `CancellationToken`, teto de concorrência. Sem 10 mil requests em paralelo.
- 100 req/dia: o primeiro corte é **uma liga / um conjunto de clubes**, não o mundo.

---

## 10. Frontend

Duas rotas:

1. **Revisão de matches** — lado API vs lado FM, score, fatores, Confirmar / Rejeitar.
2. **Gerar XML** — lista do changeset (só confirmados), exportar, pasta de saída.

Sem dashboard de 27 métricas. Sem chaves no frontend.

---

## 11. Segurança do database FM

```text
DB oficial 2620  →  não se escreve
     ↓
Catálogo = export XML do PGE (cópia de leitura)
     ↓
Working copy do XML gerado por nós (pasta da app + timestamp)
     ↓
Tu importas no PGE, validas, grava FMF
     ↓
Jogo carrega o FMF num save NOVO
```

Rollback = não usar aquele FMF / voltar ao XML anterior na pasta da app. Sem “undo” dentro dos `.dat`.

Validar antes de exportar: jogador e clubes existem no catálogo importado; IDs do lote 2620; data coerente; sem duplicar a mesma pessoa no changeset; origem/destino diferentes (exceto retorno de empréstimo, quando modelado). Inconsistência → não exporta essa linha.

---

## 12. Observabilidade

Log estruturado (sem API keys): `SYNC_STARTED`, `PROVIDER_REQUEST` (URL sem query secreta), `PLAYER_MATCHED`, `CHANGE_CREATED`, `EXPORT_COMPLETED`, `ERROR`.

Métricas locais simples: pedidos, 429, matches em review, XML gerados.

---

## 13. Fases de implementação (só após aprovação)

### Fase 0 — Alinhar 2620 (tu)

1. Backup da `2600` do Editor.
2. PGE a carregar `2620_fm` do jogo.
3. Export XML de um lote pequeno (1 clube ou 1 liga) + **um** jogador com alteração dummy de clube, para termos o schema real.

**Aceite:** o XML abre no bloco de notas e volta a importar no PGE.

### Fase 1 — Kill-switch XML

- `Core`: modelo `FmPlayer` / `FmClub`, importador do XML da Fase 0, exporter que reproduz **uma** alteração de clube.
- `Api`: `POST /catalog/import`, `POST /export/xml`.
- Testes: importar o teu XML; gerar de novo; diff estrutural.

**Aceite:** importas o XML gerado no PGE (2620), gravas FMF, **novo jogo** mostra o jogador no clube novo.  
**Se falhar: para.**

### Fase 2 — Matching + API-Football

- `ApiFootballProvider` (BYOK).
- Normalização de nomes, índices, score, persistência de identidades.
- Sync por clubes do catálogo importado.
- Testes unitários do normalizer/scorer; teste de integração com a API **mockada**; um teste manual com a chave real.

**Aceite:** para o lote da Fase 0, as transferências da API aparecem com candidatos FM e fatores. Nada se aplica sozinho.

### Fase 3 — React

- Ecrã de review.
- Ecrã de gerar XML (só confirmados).

**Aceite:** confirmas 1–N matches, geras XML, o fluxo da Fase 1 ainda funciona.

### Fase 4 — Endurecer

- Cache, 429, limites, validação de changeset, logs.
- Teste de carga no catálogo real do lote (não 100k inventados se o lote for 2k).

Não há “Sprint 8: quatro APIs e rollback de `.dat`”.

---

## 14. Testes planeados

- Unit: `NameNormalizer`, `MatchScorer`, `EditorXmlExporter` (com fixtures do teu XML).
- Integração: import catálogo; SQLite; provider com HTTP mock.
- Manual: kill-switch no jogo (Fase 1).
- Performance: no tamanho **real** do lote importado (1 clube / 1 liga). Não prometemos 100k até existir catálogo de 100k.

---

## 15. Complexidade (ordem de grandeza)

- Import catálogo: O(n).
- Índices em memória: O(n).
- Exact / identidade: O(1) médio.
- Fuzzy: O(k × m) com k = bloco (nascimento+nação+clube), não n.
- HTTP: O(clubes do lote), ≤ 100/dia no free.

Memória: catálogo de uma liga (milhares) cabe folgado em RAM. SQLite dezenas de MB.

---

## 16. Riscos e limitações

| Risco | Porque | Mitigação |
|---|---|---|
| Schema XML FM26 ≠ o que imaginamos | Só vemos depois do teu export | Fase 0 + kill-switch |
| 2600 vs 2620 | Editor e jogo já estão dessincronizados | Q32 A, obrigatório |
| Unique ID longo vs UID in-game | Conversão de fórum, não docs SI | Validar no XML real |
| 100 req/dia | Modelo da API | Lote pequeno + cache |
| ToS da API se um dia publicares pack | Redistribuição de dados | Fora deste plano |
| Falso positivo | Homónimos | Só review; pesos conservadores |
| Editor 2620 instável após cópia | Workaround da comunidade | Backup; se o PGE não abrir 2620, reportar e parar |
| Licenciamento (nomes falsos) | `.lnc` já no jogo | Matching pelo UID, não pelo nome licenciado só |

---

## 17. Dependências

- .NET 8+ (SDK na máquina de desenvolvimento).
- Node LTS (Vite + React).
- SQLite.
- HttpClient + Polly (ou equivalente mínimo) para retry/429.
- Conta free API-Football (fase 2).
- FM26 + PGE (já instalados).
- Pacotes: EF Core SQLite **ou** Dapper — escolher um na implementação; não os dois.

Sem parser `.dat`. Sem lib FMF. Sem Selenium no Editor.

---

## 18. Critérios de aceite do produto v1

1. PGE em 2620; catálogo importado a partir do teu XML.
2. Um XML nosso importa no PGE e o **novo save** no FM 26.2 mostra a mudança.
3. Sync API-Football (BYOK) só para clubes do catálogo; ≤ quota.
4. Nenhum match aplica-se sem Confirmar no React.
5. Chave da API não aparece no frontend nem em logs.
6. Database oficial do jogo intacta.
7. Sem Transfermarkt, sem segundo provider, sem pack alojado por nós.

---

## 19. Fontes

- Instalação local (Epic, pastas, magic bytes, XML de metadados, preferências) — 2026-09-01.
- [SEGA — Pre-Game Editor](https://support.sega.com/hc/en-gb/articles/14960434210321-What-is-the-Football-Manager-Pre-Game-Editor-and-How-do-I-use-it)
- [API-Football — guia e `/transfers`](https://www.api-football.com/news/post/how-to-get-started-with-api-football-the-complete-beginners-guide)
- [API-Football — termos](https://www.api-football.com/terms)
- [FM Scout — PGE FM26](https://www.fmscout.com/a-fm26-official-pre-game-editor.html)
- Comunidade (tratar como pista, não schema): [Sortitoutsi — install FMF/XML](https://sortitoutsi.net/installation-instructions/4/how-to-install-fmf-and-xml-editor-data-files-in-football-manager), [diferença editor vs jogo 2620](https://sortitoutsi.net/content/75638/how-to-fix-the-fm26-pre-game-editor-when-using-the-steam-beta-track), [export XML / Unique IDs](https://sortitoutsi.net/content/66128/stadium-uid-list), packs Pr0/FMTU como prova de que o jogo carrega FMF de `editor data`.

---

## 20. Próximo passo

1. **Tu aprovas este plano** (ou marcas o que recusas).
2. **Tu fazes a Fase 0** (PGE em 2620 + XML de amostra). Sem esse ficheiro o exporter é chute.
3. Só depois começa a Fase 1 no código.

Se algo deste documento divergir da grelha, a grelha ganha até reabrirmos a decisão por escrito.
