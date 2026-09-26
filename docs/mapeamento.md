# Como mapear jogadores e times

Guia de uso. Explica o que a aplicação faz quando liga uma pessoa da API a um jogador do Football Manager, e um nome de clube da API a um clube da database.

Há **dois caminhos**. Eles não partilham a mesma regra e o resultado de um não corrige o outro.

| | **Revisão** | **Mapear database** |
|---|---|---|
| Onde | Aba Revisão, depois Gerar XML | Aba Mapear database |
| Jogador | Catálogo `fm_players`, vínculo já gravado, ou Unique ID escrito à mão | Nome normalizado **único** lido na memória do `fm.exe` |
| Time | `club.json` (FMME), com correção pelo nome na aba | Nome completo ou nome curto **igual** ao da database aberta |
| Confirmação | Obrigatória. Sem Confirmar, a linha não entra no XML | Não há. O que passou nas regras sai no XML |
| Grava o quê | `player_matches`, `player_identities`, `fm_players` | Nada. A resposta é a tabela e o XML |

O desenho da leitura de memória (offsets, RTTI, SHA da build) está em [`database-map.md`](database-map.md). Este ficheiro é o procedimento.

## O que “mapear” quer dizer

Uma transferência da fonte traz três textos: nome do jogador, clube de origem, clube de destino. O Pre-Game Editor não importa esses textos. O XML precisa de três números:

- Unique ID **longo** do jogador;
- Unique ID longo do clube de origem (`odvl`);
- Unique ID longo e curto do clube de destino (`new_value`).

O número que se vê no jogo e que se escreve na aba Revisão é o Unique ID **curto**. A aplicação converte para o longo com `curto × 4_294_967_297` (`FmId.FromShort`). Não escreva o longo no campo da UI.

Origem e destino têm de ser clubes diferentes. A mesma linha com os dois lados iguais não entra no XML.

## Preparar

1. API em http://localhost:5107 e UI em http://localhost:5173 ([README](../README.md)).
2. Pelo menos uma fonte com chave. A Bzzoiro é a que tem feed global.
3. O rodapé da UI mostra **Jogadores FM** (linhas em `fm_players`) e **Clubes** (entradas de `club.json`, cerca de 90 mil). O segundo número sobe ao arrancar a API. O primeiro só sobe depois de importar ou vincular jogadores.
4. O Pre-Game Editor tem de estar na database **2620**. Um Editor ainda em `2600` usa outros Unique IDs.

O `club.json` já vem no projeto (`src/FmMarketUpdater.Core/Data/mapping/club.json`). Não é preciso importar os times para a aba Revisão funcionar. O catálogo de **jogadores** começa vazio.

---

## Caminho 1 — Revisão

Use este caminho quando quiser escolher o jogador, corrigir um time e só então gerar o XML.

### 1. Encher o catálogo de jogadores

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

O filtro **Incompletos** mostra fichas a que falta o jogador ou um dos dois clubes. Completa essas antes de gerar o XML: a aba Gerar XML só lê movimentos confirmados, e Confirmar recusa a ficha incompleta.

### 5. Gerar o XML deste caminho

Aba **Gerar XML**. Só entram linhas confirmadas, com jogador e os dois clubes. Importa o XML no Pre-Game Editor, **File → Save Editor Data As…** (FMF), põe o FMF na pasta `editor data` e começa um **save novo**.

---

## Caminho 2 — Mapear database

Use este caminho para varrer o mercado recente contra a database que está aberta no jogo, sem preencher Unique IDs à mão. Não uses o resultado para “ensinar” a aba Revisão: esta leitura não grava identidades nem `fm_players`.

### 1. Abrir o jogo

1. Windows. O leitor procura um processo chamado `fm`.
2. Football Manager 2026 aberto, com a database já carregada (ecrã em que o jogo já materializou pessoas e clubes). Não é preciso estar dentro de um save para esta aba. A aba Editor ao vivo é que pede um save.
3. Deixa o jogo quieto durante a leitura. São dezenas de segundos, muitas vezes cerca de um minuto. A UI avisa isso.

A leitura é só de leitura (`PROCESS_VM_READ`). Não grava no processo, nos `.dat`, nem no SQLite de matches.

### 2. Deixar a aba trabalhar

Abre **Mapear database**. A UI escolhe a fonte de transferências recentes que esteja configurada e envia `POST /database/map` sozinha. **Mapear de novo** repete o pedido.

A janela de datas é a do snapshot já guardado dessa fonte. Na Bzzoiro, é a última atualização do mercado. Não é a página de 20 linhas da aba Mercado: o cruzamento usa o snapshot inteiro.

Se a fonte falhar, a leitura da memória mantém-se. A aba mostra o erro em `transferError` e o XML vem vazio. Vê as contagens de pessoas para saberes se o `fm.exe` foi lido.

### 3. Como o jogador entra

O leitor classifica as pessoas pelo tipo na memória. Entram no cruzamento `ACTUAL_PLAYER` e `ACTUAL_PLAYER_AND_NON_PLAYER` que tenham pelo menos uma letra no nome. Staff, árbitros, agentes e jogadores virtuais ficam de fora. Se houver menos de 1.000 jogadores com nome, a leitura falha por inteiro e não há XML.

Para cada transferência, da data mais recente para a mais antiga:

| Situação | Estado na tabela | No XML |
|---|---|---|
| Nenhuma pessoa com esse nome normalizado | `sem jogador na database` | Não |
| Duas ou mais pessoas com o mesmo nome normalizado | `nome ambíguo na database` | Não. Nenhum dos homónimos é escolhido |
| Uma pessoa, mas uma transferência mais recente dela já foi exportada | `já coberto por transferência mais recente` | Não |
| Uma pessoa, e origem ou destino não resolvem, ou são o mesmo clube | `clube FM não resolvido` | Não |
| Uma pessoa e os dois clubes resolvidos e diferentes | `exportado` | Sim |

Não há campo para escrever um Unique ID nesta aba. Homónimo ou nome que a API escreve de outra forma (`Mbappe` na database e `Kylian Mbappe` na API são chaves diferentes) fica de fora. Esses casos resolvem-se na Revisão, com o UID à mão, não aqui.

### 4. Como o time entra

O clube **não** vem do `club.json` e **não** vem do objeto do jogador. Vem do vetor de clubes da database aberta.

Para cada clube masculino (UID > 0, não marcado como feminino) a aplicação indexa o nome completo e o nome curto, ambos normalizados. O nome da API tem de ser **igual** a um desses dois. Não há aproximação por palavras.

- `São Paulo` acerta o masculino cujo nome curto normalizado é `sao paulo`. O feminino com o mesmo texto é ignorado.
- Se dois masculinos partilham o nome, fica o de reputação estritamente maior, e só se essa reputação for maior que zero.
- Empate de reputação, nome vazio, ou origem igual ao destino: `clube FM não resolvido`.

Nesta aba não há caixa para corrigir o clube. O filtro **Clube a resolver** serve para ver quem ficou de fora. Para os meter no XML, usa a Revisão (caminho 1) e aponta o nome da database no campo do clube.

### 5. Ler a tabela e descarregar

Os contadores do topo (pessoas, jogadores com nome, transferências, no XML, ambíguos, sem jogador, clube a resolver) são do mercado inteiro. Os filtros de jogador, clube, liga, estado e datas só recortam a tabela, de 40 em 40. Não alteram o XML.

**Baixar XML** grava `fm26-database-map.xml` com todos os `exportado`. A importação no Editor é a mesma do caminho 1: XML → FMF → `editor data` → save novo.

Uma build do `fm.exe` diferente da que foi medida não é recusada à partida. Entra num varrimento mais largo e só é aceite se a estrutura da tabela de catálogos e a contagem de nomes passarem. O detalhe está em [`database-map.md`](database-map.md).

---

## Qual caminho usar

- Queres corrigir um time ou um homónimo, e só exportar o que viste: **Revisão**.
- Queres o grosso do mercado recente, com o jogo aberto, e aceitas perder ambíguos e nomes que não batem certo: **Mapear database**.
- Os dois podem correr no mesmo dia. O XML de um não inclui as linhas do outro. Não há fusão automática.

## Onde fica cada coisa

| Dado | Sítio |
|---|---|
| Vínculo fonte + id externo → Unique ID | `%LOCALAPPDATA%\FmMarketUpdater\app.db`, tabela `player_identities` |
| Jogadores importados ou vinculados | mesma base, `fm_players` |
| Decisões da Revisão | mesma base, `player_matches` |
| Nomes de clube da Revisão | `club.json` em memória, não a base |
| Leitura do Mapear database | só a resposta HTTP; não é persistida |
