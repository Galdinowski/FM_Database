# Como mapear jogadores e times

Guia de uso. A UI publica uma janela da Bzzoiro, guarda uma revisão e só então liga o nome da API a um jogador e a um clube lidos do `fm.exe`.

Há **dois ecrãs** que geram o mesmo tipo de XML. Os dois usam `DatabaseMapJoiner`. Diferem na lista de transferências.

| | **Gerar XML** | **Mapear database** |
|---|---|---|
| Onde | Aba Gerar XML | Aba Mapear database |
| Lista | Faixa completa da revisão salva: nome de jogador e os dois clubes no texto da fonte | A revisão inteira, incluindo incompletos |
| Jogador | Nome normalizado **único** na cópia (ou no jogo aberto) | O mesmo |
| Time | Nome completo ou curto da cópia, não o `club.json` | O mesmo |
| Confirmação | Não há botão Confirmar | Não há |
| Grava o quê | Até 5 revisões (`saved_reviews`) | Até 5 cópias (`saved_databases` e filhos) |

O desenho da leitura de memória está em [`database-map.md`](database-map.md).

## Fluxo na UI

1. Mercado, como admin: período de no máximo 365 dias, **Puxar** (`POST /window/fetch`, retoma se a Bzzoiro cortar) e **Publicar** (`POST /window/save`). O usuário só vê `GET /window`.
2. Revisão: filtro de time, liga ou jogador sobre o publicado. A faixa do XML exige nome, origem e destino (ou rescisão). Incompletos ficam de fora dessa faixa, com motivo `sem-jogador`, `sem-origem`, `sem-destino` ou `sem-clubes`. **Salvar** recusa a sexta revisão.
3. Mapear database: com o FM aberto e a database carregada, extrair. A cópia fica em `%LOCALAPPDATA%\FmMarketUpdater\app.db`. Com 5 cópias, a extração recusa. **Ver database** lista UID curto e longo sem abrir o jogo.
4. Gerar XML: revisão salva + jogo aberto ou uma cópia. Sem cópia, o jogo tem de estar aberto. O ficheiro entra no Pre-Game Editor, vira FMF e um save novo.

O login não verifica senha. Admin e usuário partilham as mesmas revisões e cópias nesta máquina. Usuário não publica.

O número que se vê no jogo é o Unique ID **curto**. O XML usa o longo, `curto × 4_294_967_297` (`FmId.FromShort`). Origem e destino têm de ser clubes diferentes. Rescisão (`No team`, `Without Club`, `sem clube`, `livre`) grava `DBID` `-1`.

O `club.json` continua na API para `/clubs` e para o pipeline antigo de matching. **Não** resolve o clube deste XML.

## Pipeline antigo na API

A SPA não chama `/sync/transfers`, `/matches/confirm` nem `/export/confirmed`. Esses endpoints ainda existem: catálogo `fm_players`, `player_identities` e Confirmar. O import Genie Scout / Blog abaixo alimenta esse pipeline, não a aba Revisão atual.

## O que “mapear” quer dizer

Uma transferência da fonte traz três textos: nome do jogador, clube de origem, clube de destino. O Pre-Game Editor não importa esses textos. O XML precisa de três números:

- Unique ID **longo** do jogador;
- Unique ID longo do clube de origem (`odvl`);
- Unique ID longo e curto do clube de destino (`new_value`).

## Preparar

1. API em http://localhost:5107 e UI em http://localhost:5173 ([README](../README.md)).
2. Token da Bzzoiro. Sem ele o admin não publica.
3. Football Manager 2026 no Windows para extrair a cópia ou usar o editor ao vivo.
4. Pre-Game Editor na database **2620**. Um Editor em `2600` usa outros Unique IDs.

O rodapé mostra **Jogadores FM** (`fm_players`, pipeline antigo) e **Clubes** (`club.json`). O XML da UI não depende desses dois números: depende da cópia extraída.

---

### Encher o catálogo de jogadores (só esse pipeline)

Sem linhas em `fm_players`, a sincronização não tem com quem comparar. A ficha aparece na mesma, com pontuação baixa, e o Unique ID fica por preencher. Há três formas de meter jogadores no catálogo. A mais forte ganha em reimportação: Genie Scout, depois Football Manager Blog, depois FMME, depois o que foi escrito à mão. O Unique ID de um registo já gravado não é substituído.

#### Genie Scout 26 (o ficheiro do teu save)

Exporta do Genie Scout em CSV, TXT ou HTML. A primeira linha é o cabeçalho. Para jogadores a coluna obrigatória é **Unique ID** (também aceita `uniqueid`, `uid`, `fm uid`, `id`) e **Name** (também `player` ou `nome`). Quanto mais colunas destas vierem, melhor o matching:

| Coluna no ficheiro | Para quê |
|---|---|
| `Date Of Birth` / `dob` / `nascimento` | O bloco de candidatos começa por aqui |
| `Nation` / `nationality` | Soma pontos e, junto com o clube, limita o bloco |
| `Club` | Nome do clube atual |
| `Club ID` | Unique ID curto do clube atual; entra no ponto de “mesmo clube” |
| `Position` | Guardado no catálogo; o scorer não o usa |

Um CSV só com nome e clube, sem Unique ID, é rejeitado.

No PowerShell, com a API a correr:

```powershell
curl.exe -X POST "http://localhost:5107/api/admin/football-manager/import/file" `
  -F "file=@C:\caminho\plantel.csv" `
  -F "entityType=player" `
  -F "source=GenieScout26"
```

`entityType` omisso vale `player`. A resposta traz o lote (`importId`, inseridos, atualizados). Se o envio parar a meio, reenvia o **mesmo** ficheiro com `-F "resumeImportId=<guid>"`. O serviço salta os registos já processados. O ficheiro não fica gravado no disco.

Para uma lista de **clubes** do Genie Scout, o cabeçalho precisa de Unique ID e Name, e o campo é `entityType=club`. Esse import enche `fm_clubs` (proveniência). A resolução de nome na Revisão continua a usar o `club.json`, não esta tabela.

#### Um jogador ou um clube pelo nome

A busca do [Football Manager Blog](https://database.footballmanagerblog.org) devolve o `fm_uid` oficial da base, não o do teu save editado.

```powershell
curl.exe -X POST "http://localhost:5107/api/admin/football-manager/import/players?q=Kylian%20Mbappe"
curl.exe -X POST "http://localhost:5107/api/admin/football-manager/import/clubs?q=Sao%20Paulo"
```

Sem `q` em `/import/clubs`, a fonte passa a ser o `club.json` local (import em massa para `fm_clubs`). Confirma o estado do lote em `GET /api/admin/football-manager/import/{importId}`.

#### JSON direto

Quando já tens o Unique ID curto:

```powershell
curl.exe -X POST "http://localhost:5107/catalog/players" `
  -H "Content-Type: application/json" `
  -d "{\"players\":[{\"shortId\":85139014,\"name\":\"Kylian Mbappé\",\"birthDate\":\"1998-12-20\",\"nationality\":\"France\",\"position\":\"ST\"}]}"
```

`shortId` e `name` são obrigatórios. O resto é opcional e melhora a pontuação.

Consulta: `GET /catalog/players?q=mbappe` e `GET /api/football-manager/players/search?q=mbappe`.

### 2. Sincronizar

Na aba **Revisão**:

1. Escolhe a fonte.
2. Deixa `teamId` e `playerId` vazios para o mercado atual (só fontes com feed global, como a Bzzoiro). A API-Football exige um dos dois.
3. `teamId` e `playerId` são os ids **da fonte**, não os Unique IDs do FM. Se os dois estiverem preenchidos, o jogador ganha.
4. **Sincronizar**. A primeira vez de um mercado grande pode demorar. **Ignorar cache** volta a pedir à API.

Cada movimento vira uma ficha. O lado esquerdo é o texto da API. O lado direito é o que a aplicação achou no FM.

### 3. Como o jogador é escolhido

A chave gravada para a próxima vez é `fonte + id do jogador na API` (`player_identities`).

1. Se esse par já existe, a ficha fica com esse Unique ID e pontuação 100 (`external_id`). Continua em revisão. Não confirma sozinha.
2. Se não existe, o catálogo é cortado a um bloco, nesta ordem, e para no primeiro que tiver gente:
   - mesma data de nascimento;
   - senão, o mesmo nome normalizado;
   - senão, o plantel do clube de destino (ou de origem, se o destino não resolveu), e só se esse plantel tiver entre 1 e 120 jogadores no catálogo;
   - senão, a interseção nacionalidade + esse clube.
3. Cada pessoa do bloco soma pontos:

| Sinal | Pontos |
|---|---:|
| Data de nascimento igual | 40 |
| Nome normalizado igual | 30 |
| Só o último nome igual | 20 |
| Nacionalidade igual | 10 |
| O clube do catálogo é a origem ou o destino resolvidos | 15 |

4. Abaixo de 50 a ficha fica sem jogador (`NoMatch`). A partir de 50 entra em revisão. Se dois candidatos ficam a 8 pontos ou menos, a ficha mostra o fator `tie` e não escolhe sozinha: confirma o que estiver proposto ou escreve o UID certo.
5. Nome sozinho vale 30. Sem nascimento, nacionalidade ou clube no catálogo, o jogador **não** passa dos 50. Por isso o export do Genie Scout com data de nascimento muda o resultado.

A normalização é a mesma em todo o projeto: minúsculas, sem acentos, `(women)` / `(men)` / `(w)` removidos, pontuação virada em espaço. `Kylian Mbappé` e `Kylian Mbappe` são a mesma chave.

**Vincular UID**, na ficha, grava o par fonte + id da API → Unique ID curto e mete esse jogador em `fm_players`. Na sincronização seguinte ele entra pelo passo 1, com 100 pontos. O estado continua revisão até Confirmar.

Confirmar exige Unique ID, os dois clubes, e origem diferente de destino. Ao confirmar, o vínculo fica gravado de novo. Rejeitar tira a linha do XML e, numa sincronização seguinte do mesmo âmbito, essa decisão é mantida.

### 4. Como o time é escolhido

Na sincronização, o nome que a API mandou (`from` / `to`) passa por `club.json`:

1. Se o texto não contém `women` nem `(w)`, procura primeiro a variante masculina (`nome` + ` men`).
2. Se contém, procura a feminina.
3. Senão, o nome normalizado exato.
4. Senão, o clube cujas palavras coincidem melhor. A pontuação é `palavras em comum × 10`, menos a diferença de número de palavras. Abaixo de 20 o clube fica por resolver.
5. Se o mesmo nome normalizado existir no masculino e no feminino, fica o masculino.

Isto é um palpite. `São Paulo` tende a acertar o masculino do `club.json`. `Paris` pode acertar o clube errado se a sobreposição de palavras passar de 20. Quando a ficha diz **clube a resolver**, ou o nome do lado direito não é o clube da database, corrige à mão.

Na ficha, **Origem na database** e **Destino na database**:

1. Apaga o texto e escreve o nome como está no FM (o nome do clube na database, não o apelido da API). A partir de duas letras a UI chama `GET /clubs?q=`.
2. Se o resolvedor do passo acima achar um clube, a lista traz **só esse**. Não é uma pesquisa de vários resultados.
3. Se não achar, a lista são os clubes cujo nome normalizado contém o que escreveste, até 50.
4. Clica num. Isso grava `POST /matches/clubs` com o `shortId` desse clube no lado que editaste. O outro lado não muda.
5. Se alterares um movimento já confirmado, ele volta a revisão. Confirma outra vez.

---

## Mapear database

Varre uma revisão salva contra uma database extraída do jogo. Não preenche Unique ID à mão e não grava `fm_players` nem `player_identities`.

### 1. Primeira leitura com o jogo aberto

1. Windows. O leitor procura um processo chamado `fm`.
2. Football Manager 2026 aberto, com a database já carregada (ecrã em que o jogo já materializou pessoas e clubes). Não é preciso estar dentro de um save para esta aba.
3. Em **Mapear database**, deixa **Jogo aberto (fm.exe)** e clica em **Mapear**. A primeira vez grava jogadores, clubes e UIDs. São dezenas de segundos, muitas vezes cerca de um minuto.
4. A cópia fica em `%LOCALAPPDATA%\FmMarketUpdater\app.db`. Há lugar para 5. **Extrair do fm.exe** grava outra cópia sem cruzar a revisão. Com 5, a extração recusa até apagares uma.

Esta aba só lê (`PROCESS_VM_READ`). Não grava no processo nem nos `.dat`. Quem escreve na memória é o **Editor ao vivo**, noutra aba, e o save continua a ser o do jogo.

### 2. Clicar em Mapear

Escolhe **Jogo aberto** ou uma database salva, e a revisão salva. Com uma cópia escolhida, **Mapear** não abre o `fm.exe`. **Mapear de novo** repete o pedido sobre a mesma origem.

A janela de datas é a da revisão. O cruzamento usa os jogadores e clubes gravados na extração, não a página de 20 linhas da aba Mercado.

Se a revisão não existir, o pedido falha e a cópia da database mantém-se.

### 3. Como o jogador entra

O leitor classifica as pessoas pelo tipo na memória. Entram no cruzamento `ACTUAL_PLAYER` e `ACTUAL_PLAYER_AND_NON_PLAYER` que tenham pelo menos uma letra no nome. Staff, árbitros, agentes e jogadores virtuais ficam de fora. Se houver menos de 1.000 jogadores com nome, a leitura falha por inteiro e não há XML.

Para cada transferência, da data mais recente para a mais antiga:

| Situação | Estado na tabela | No XML |
|---|---|---|
| Nenhuma pessoa com esse nome, nem pelo nome comum, nem pelas palavras do nome | `sem jogador na database` | Não |
| Várias pessoas no clube de origem com o mesmo primeiro e último nome | `nome ambíguo na database` | Não |
| Uma pessoa, mas uma transferência mais recente dela já foi tratada | `já coberto por transferência mais recente` | Não |
| Uma pessoa, e o destino é saída (`No team`, `Without Club`, `sem clube`, `livre`) | `exportado`, destino `sem clube` | Sim. `DBID` `-1` rescinde o contrato |
| Uma pessoa, e a origem ou o destino não resolvem | `clube FM não resolvido` | Não |
| Uma pessoa, e a origem e o destino são o mesmo clube (base para o principal) | `mesmo clube na database` | Não |
| Uma pessoa e os dois clubes resolvidos e diferentes | `exportado` | Sim |

O nome da API é comparado com o nome legal e com o nome comum (`+0x60`). `Iago Borduchi` encontra `Iago Amaral Borduchi` se for o único, ou o que já está no São Paulo se houver vários. `Marcão` encontra o apelido, mesmo que o nome legal seja outro. `Maik` não encontra `Maikon`. Homónimo que o clube não separa continua de fora. Não há campo para escrever um Unique ID. Homónimo que o clube não separa fica de fora. O pipeline antigo da API (`POST /matches/bind`) ainda aceita um UID escrito à mão; a SPA não o mostra.

### 4. Como o time entra

O clube do XML **não** vem do `club.json`. Vem do vetor de clubes da database aberta. O clube gravado na pessoa só serve para escolher o jogador quando o nome sozinho não chega.

Para cada clube masculino a aplicação indexa o nome completo e o nome curto. A igualdade normalizada continua a valer primeiro. Se falhar, tira base (`U20`, `Sub-20`) e designação (`FC`, `CF`, `SC`, `EC`) e compara outra vez. `Getafe` acerta `Getafe CF`. `São Paulo U20` acerta `São Paulo`. `FC København` também procura Copenhagen / Copenhaga. `Wolverhampton` também procura `Wolves`.

- `São Paulo` acerta o masculino cujo nome curto normalizado é `sao paulo`. O feminino com o mesmo texto é ignorado.
- Se dois masculinos partilham o nome, fica o de reputação estritamente maior, e só se essa reputação for maior que zero.
- Empate de reputação ou nome vazio: `clube FM não resolvido`.
- Origem e destino no mesmo UID: `mesmo clube na database`.

Nesta aba não há caixa para corrigir o clube nem para escrever um UID. Homónimo e clube por resolver ficam de fora do XML.

### 5. Ler a tabela e descarregar

Os contadores do topo (pessoas, jogadores com nome, transferências, no XML, ambíguos, sem jogador, clube a resolver) são do mercado inteiro. Os filtros de jogador, clube, liga, estado e datas só recortam a tabela, de 40 em 40. Não alteram o XML.

**Baixar XML** grava `fm26-database-map.xml` com todos os `exportado`. A importação no Editor é a mesma do caminho 1: XML → FMF → `editor data` → save novo.

Uma build do `fm.exe` diferente da que foi medida não é recusada à partida. Entra num varrimento mais largo e só é aceite se a estrutura da tabela de catálogos e a contagem de nomes passarem. O detalhe está em [`database-map.md`](database-map.md).

---

## Ligas e campeonatos

O nome da liga no feed (Premier League, Libertadores) não chega para achar o id do FM. O `competition.json` só tem nome e id, e o mesmo nome curto existe em mais de um país. A fonte com país, continente, tipo e gênero é o vetor de competições do `fm.exe` aberto. O layout, os ids medidos e a sonda `tools/FmPeopleCensus --competitions` estão em [`database-map.md`](database-map.md).

## Qual ecrã usar

- Queres o XML só dos movimentos que já trazem nome e os dois clubes no texto: **Gerar XML**.
- Queres a tabela de quem ficou de fora (ambíguo, sem jogador, clube por resolver), sobre a revisão inteira: **Mapear database**.
- Queres mudar CA, contrato ou clube dentro do save aberto: **Editor ao vivo**. Isso não gera XML.
- Os dois XML não se fundem. Cada download é o cruzamento daquela chamada.

## Onde fica cada coisa

| Dado | Sítio |
|---|---|
| Vínculo fonte + id externo → Unique ID | `%LOCALAPPDATA%\FmMarketUpdater\app.db`, tabela `player_identities` |
| Jogadores importados ou vinculados | mesma base, `fm_players` |
| Revisões da UI (até 5) | mesma base, `saved_reviews` e `saved_review_rows` |
| Janela publicada | mesma base, `window_slots` e `window_rows` (`published`) |
| Decisões do pipeline antigo | mesma base, `player_matches` (a SPA não grava) |
| Nomes de clube do pipeline antigo | `club.json` em memória |
| Leitura do Mapear database | `%LOCALAPPDATA%\FmMarketUpdater\app.db`, tabelas `saved_databases`, `saved_database_players`, `saved_database_clubs` (até 5). A aba **Ver database** lista jogadores e times com UID |
