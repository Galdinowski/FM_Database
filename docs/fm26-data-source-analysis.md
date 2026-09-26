# Análise de fontes de dados FM26

Data da investigação: 9 de setembro de 2026.
Âmbito: identificadores oficiais do Football Manager (`FmUid`) para jogadores e clubes, para ingestão local no FM26 Market Updater.

O identificador do jogo **não** é o UUID interno da aplicação. O Unique ID curto do FM já existe no projeto como `FmId.ShortId` / `FmPlayer.ShortId`. A ingestão persiste o mesmo valor como `FmUid`.

---

## Fontes investigadas

### 1. Football Manager Blog Database

Site: https://database.footballmanagerblog.org/fm26

| Item | Resultado |
|---|---|
| Conteúdo público | ~510 216 jogadores, ~29 931 clubes, ~200 204 staff, snapshot FM 26.3.2 (men's database) |
| Unique IDs oficiais | Sim. Metodologia: relações usam “official numeric FM UIDs”. URLs canónicas: `/fm26/players/{uid}-{slug}`, `/fm26/clubs/{uid}` |
| API oficial documentada | **Não.** Sem OpenAPI, Swagger, GraphQL público, CSV em massa ou pacote de download |
| API SI / SEGA | **Não existe** API pública do jogo para este catálogo |
| Exportação oficial | **Não.** Sem botão de dump CSV/JSON da base inteira |
| Endpoint estruturado do frontend | **Sim.** Autocomplete JSON (ver abaixo) |
| Autenticação na busca | Nenhuma para `entity-search` |
| Cloudflare | Sim (`Server: cloudflare`). Sem CAPTCHA no fluxo de busca testado |
| robots.txt | `Allow: /` nas páginas. **`Disallow: /api/`**. Também bloqueia `/fm26/my-shortlist` |
| Termos | Disclaimer de fã; não há licença de dump em massa. Sinais `ai-train=no` |

#### Endpoint JSON encontrado

Usado pelo combobox de clubes do próprio site (`club-combobox-*.js`):

```http
GET /api/entity-search?type=club&q={texto}
GET /api/entity-search?type=player&q={nome ou FM UID}
```

- Content-Type: `application/json`
- Cache: `Cache-Control: public`; header `X-FMB-Search-Cache` em hits
- Sem paginação. Resposta de autocomplete (~8–12 itens)
- `q` inexistente ou sem match: HTTP 200 `{ "results": [] }` (não 404)
- Sem API key

Exemplo jogador (`type=player&q=85139014`):

```json
{
  "results": [
    {
      "fm_uid": 85139014,
      "name": "Kylian Mbappé",
      "club_name": "Real Madrid",
      "nation": "France",
      "position_summary": "AML, ST",
      "current_rating": 97,
      "potential_rating": 98
    }
  ]
}
```

Exemplo clube (`type=club&q=city`): `fm_uid`, `name`, `competition_uid`, `competition_name`. Sem país/cidade.

Limites observados: não há cursor, `page` ou dump. Não serve para importar 510 mil jogadores. `type=staff` devolveu `{ "results": [] }` no teste pontual — **não** implementado.

Caminhos testados e **inexistentes** (404 HTML): `/api/`, `/api/fm26/players`, `/api/v1/players`, `/graphql`, `/openapi.json`, `/swagger.json`, `/fm26/players.json`, `/fm26/export`, `/fm26/players/{uid}.json`.

Listagens HTML (`/fm26/players?sort=&page=`) incluem `FM UID` no markup, mas são HTML paginado (~30 linhas). Scraping dessas páginas foi descartado (ver alternativas).

### 2. Genie Scout 26

Fontes: guia oficial FM Scout, página GS26, FAQ GS26g, tópicos de exportação (GS11–GS26).

| Item | Resultado |
|---|---|
| Formatos confirmados | **HTML**, **TXT**, **CSV** (utilizadores GS26 falam em “CSV format”; o guia histórico chama a opção de spreadsheet “Excel”) |
| XML | **Não confirmado.** Sem importer XML |
| XLS/XLSX nativo | **Não confirmado** como ficheiro binário. A opção “Excel” historicamente gera tabela para spreadsheet; na prática chega CSV. Sem importer Excel |
| Unique ID do **jogador** | **Sim**, coluna `Unique ID` nas exportações básicas desde versões antigas; não é atributo bloqueado pela EULA |
| Unique ID do **clube** | **Sim**, coluna `Club ID` no export de jogadores. Listas de clubes usam `Unique ID` do clube |
| Free vs G | G: sem anúncios, Top Lists, facepacks, progress rate. **A restrição de exportação é a EULA SI/SEGA**, não a edição. CA/PA e atributos 1–20 **não** saem no ficheiro |
| Documentação de colunas | Informal (guia + fóruns). Sem spec oficial de CSV |

Colunas históricas que **chegam** ao ficheiro (exportação “basic information”):

`Name`, `Nation`, `Club`, `Age`, `Date Of Birth`, `Position`, `Unique ID`, `Club ID`, mais ratings/contrato que o EULA ainda permite. CA, PA e atributos individuais são omitidos de propósito.

Isto é suficiente para o problema de mapeamento: o UID do FM está no ficheiro. Um CSV só com nome/clube **sem** Unique ID **não** resolve o mapeamento e é rejeitado pelo importer.

### 3. Outras fontes

| Fonte | Papel |
|---|---|
| **FMME `club.json`** já no repositório (~90 764 clubes, Unique ID curto) | Melhor dump **local** de clubes. Proveniência: Football Manager Massive Editor |
| `nation.json` / `competition.json` | Já carregados em RAM; nações úteis como auxiliar, não como catálogo de jogadores |
| Tabela SQLite `fm_players` | Já existe; matching usa `ShortId` = Unique ID curto |
| API oficial Sports Interactive | Não existe |
| Plugin “FM26 Player Export” (BepInEx) | CSV/HTML a partir do jogo; Unique ID só se a coluna estiver visível. Não é Genie Scout; fica como fonte futura |
| FMInside / wrappers pagos | Terceiros; fora de âmbito |

---

## Formatos do Genie Scout encontrados

Implementados **apenas** os confirmados:

1. **CSV** — delimitador `,` ou `;`, cabeçalho com `Unique ID`
2. **TXT** — delimitador tab ou `,` / `;`
3. **HTML** — tabela (`<table>` / `<th>` / `<td>`)

Não implementados: XML, XLS, XLSX, formatos proprietários.

---

## APIs encontradas

### Football Manager Blog — busca JSON

| Campo | Valor |
|---|---|
| Endpoint | `GET https://database.footballmanagerblog.org/api/entity-search` |
| Query | `type=player\|club`, `q=` (nome ou UID) |
| Auth | Nenhuma |
| Paginação | Nenhuma (autocomplete) |
| Limites | Sem documentação de quota. Cloudflare + cache. `robots.txt` pede para crawlers não indexarem `/api/` |
| Estrutura | `{ "results": [ { "fm_uid", "name", ... } ] }` |

Uso **apropriado**: as mesmas buscas que a UI faz (nome ou UID pontual), com timeout, retry, concorrência 1 e `CancellationToken`.

Uso **inapropriado**: varrer o alfabeto ou páginas HTML para clonar 510 mil jogadores.

### Sports Interactive

Nenhuma.

---

## Solução escolhida

Arquitetura de ingestão **multi-provider**, encaixada no Core existente (Domain / Application / Infrastructure / SQLite), sem projeto paralelo.

```text
Genie Scout 26 (CSV/TXT/HTML do utilizador)  →  File Importer     ─┐
FM Blog entity-search (JSON, busca pontual)  →  Web Importer      ─┤
FMME club.json (já no disco)                 →  Mapping Importer  ─┤
                                                                   ▼
                         Normalizer + FmUid validation + merge por FmUid
                                                                   ▼
                         SQLite: fm_players, fm_clubs, fm_import_batches
                                                                   ▼
                         IFmPlayerCatalog (matching de transferências)
```

**Porquê esta combinação**

1. **Genie Scout** é a única fonte confirmada em que o utilizador possui um ficheiro com Unique ID do **save**. Precedência alta para dados do save.
2. **FMME `club.json`** já está no produto e cobre ~90 mil clubes sem HTTP. É o dump em massa de clubes.
3. **FM Blog `entity-search`** é JSON estruturado com `fm_uid`, sem HTML scrape, adequado para **completar** um jogador/clube por nome ou UID — não para clonar o site.
4. A chave de integração é sempre `FmUid`. Reimportar faz upsert. Nome nunca altera o UID.

Precedência configurável (omissão):

```text
GenieScout26 > FootballManagerBlog > Fmme > Manual
```

`FmUid` nunca é sobrescrito. Campos nulos da fonte mais fraca não apagam valores da mais forte. `LastSeenAt` atualiza em qualquer reimportação.

### Retoma

- Ficheiro: o upload não fica no disco. Uma falha a meio grava `ProcessedRecords` no lote. Retoma = reenviar o **mesmo** ficheiro com `resumeImportId`; o serviço salta os primeiros N registos válidos.
- FMME: checkpoint por índice de chunk no lote; retoma sem ficheiro.
- Busca Blog: lotes pequenos; retoma desnecessária.

---

## Alternativas descartadas

| Alternativa | Motivo |
|---|---|
| Scraping HTML de `/fm26/players?page=` | Último recurso. ~17 mil páginas, Cloudflare, sem licença de dump. Há JSON de busca e ficheiros GS/FMME |
| Varrer `entity-search` letra a letra | Abuso de autocomplete; `Disallow: /api/` para crawlers; não é API de catálogo |
| Burlar Cloudflare / CAPTCHA / sessão | Proibido pelo pedido e inútil: a busca JSON já responde 200 sem login |
| Importer XML / Excel binário | Formatos **não** confirmados no GS26 |
| Depender só do Blog ou só do Genie Scout | O Blog não dá dump; o GS não dá a base geral de 500 mil jogadores |
| API oficial FM | Não existe |
| `SaveChanges` por jogador | Inviável em centenas de milhares de linhas |
| Duplicar por nome | O mesmo `FmUid` tem de ser um único registo |

---

## Como isto mapeia para o código atual

- `NameNormalizer` já faz lowercase, remove acentos e compacta espaços (`Vinícius Júnior` → `vinicius junior`).
- `IFmPlayerCatalog` / `fm_players` já usam Unique ID curto como PK.
- `IClubCatalog` (`club.json`) continua a resolver nomes na exportação XML; o novo `fm_clubs` guarda proveniência e upsert.
- Sem autenticação na API local (app de máquina única). Rotas `/api/admin/...` seguem o mesmo modelo aberto em localhost.
- HTTP: reutiliza `HttpClientFactory` + `ResilientHttp` (timeout, retry 429/5xx, semáforo).
