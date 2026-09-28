# Mapeamento ao vivo da database

Documento técnico da aba **Mapear database**. Descreve o que o código faz hoje, medido em `FmLiveDatabaseReader` e `DatabaseMapService`. Não é um plano.

Como usar esta aba, e como a Revisão mapeia jogador e time de outra forma, está em [`mapeamento.md`](mapeamento.md).

A aba não abre o ficheiro `.fmf`. A extração pede ao Football Manager, já em execução, que tenha a database materializada na memória, lê essa memória em modo só de leitura e grava jogadores e clubes no SQLite local. O mapeamento seguinte usa essa cópia, até cinco, e cruza com as transferências de uma revisão salva. O jogo pode estar fechado. O produto final é o mesmo XML de mudança de clube que o Pre-Game Editor já importa.

## Onde começa

| Peça | Ficheiro |
|---|---|
| Aba | `frontend/src/pages/DatabasePage.jsx` |
| Consulta | `frontend/src/pages/BrowsePage.jsx`, `GET /databases/{id}/browse` |
| Extração | `POST /databases/extract` |
| Cópias salvas | `GET /databases`, `DELETE /databases/{id}` — no máximo 5 |
| Pedido de cruzamento | `POST /database/map` com `reviewId` e `databaseId` |
| Orquestração | `SavedDatabaseArchive.ExtractAsync`, `DatabaseMapService.MapReviewAsync` |
| Leitura do processo | `FmLiveDatabaseReader.Read`, só na extração |
| Persistência | `saved_databases`, `saved_database_players`, `saved_database_clubs` em `app.db` |
| Cruzamento | `DatabaseMapJoiner.Join` |
| XML | `EditorXmlExporter.ExportClubChanges` |

A UI deixa escolher **Jogo aberto** ou uma database já gravada. A primeira leitura com o jogo aberto grava jogadores, clubes e UIDs. **Mapear** com uma cópia escolhida não abre o processo. O proxy do Vite para `/databases` e `/database` tem timeout de 300 segundos, porque a leitura da memória leva dezenas de segundos.

**Gerar XML** usa a mesma escolha: jogo aberto, ou uma cópia salva. Sem cópia, o jogo tem de estar aberto.

## Sequência

```text
fm.exe aberto, database carregada
        ↓
POST /databases/extract
        ↓
OpenProcess só leitura (0x1410)
        ↓
SHA-256 + versão do executável
        ↓
censo de pessoas e clubes
        ↓
SQLite: até 5 databases salvas
        ↓
POST /database/map { reviewId, databaseId }
        ↓
cópia salva + transferências da revisão
        ↓
XML <record> / db_changes do Pre-Game Editor
```

A extração é a única etapa que precisa do `fm.exe`. O cruzamento lê a cópia. Nada neste caminho escreve no processo do jogo nem nos `.dat` oficiais. A cópia também não substitui `fm_players`.

## 1. Abrir o processo

`FmLiveDatabaseReader` só corre em Windows. Procura um processo chamado `fm`. Se não houver, a API responde erro e a aba mostra a mensagem.

Abre o processo com a máscara `0x1410`:

```text
PROCESS_QUERY_INFORMATION
PROCESS_QUERY_LIMITED_INFORMATION
PROCESS_VM_READ
```

Não pede `PROCESS_VM_WRITE`, `PROCESS_VM_OPERATION` nem acesso total. Cada leitura passa por `ReadProcessMemory`. Se a leitura vier incompleta, o endereço é descartado. O handle fecha no fim.

Em seguida lê o caminho do executável, a file version, a product version e o SHA-256 do ficheiro `fm.exe` (não da `game_plugin.dll`).

A build em que a cadeia foi medida, e para a qual a procura para cedo, é:

```text
File version:     6000.0.52.8888375
Product version:  6000.0.52f1-fm26-05f1 (87a0370e9917)
SHA-256:          3653C97F9CCEC2BE28EDC4FAAE67304B5B6C26733F2F07DEA3E7C591D3B9FF73
Arquitetura:      x64
Módulo:           game_plugin.dll
```

Essa constante está em `FmLiveDatabaseReader.MeasuredSha256`. Um executável com outro SHA não é recusado à partida. Entra no varrimento mais largo descrito abaixo e só é aceite se a pontuação estrutural e a contagem de nomes passarem.

## 2. Achar a tabela global de pessoas

O leitor não usa o manager humano, o clube gerido nem o elenco. Também não varre a heap à procura do vtable de um jogador do plantel.

O que procura é uma tabela de catálogos dentro da imagem de `game_plugin.dll`. A hipótese de layout (slots e a indireção `+0x80`) veio do leitor FM26 do FM AI Assistent e foi aceite neste processo só depois da pontuação abaixo fechar e os nomes saírem legíveis. Os números não são copiados de outra versão como se já estivessem provados.

Slots lidos a partir da base da tabela:

| Slot | Offset | Papel na pontuação |
|---|---:|---|
| City | `0x0F0` | 1.000–500.000 |
| Club | `0x0F8` | 1.000–200.000 |
| Competition | `0x100` | 100–80.000 |
| Continent | `0x108` | 5–12 (10 pontos) |
| Nation | `0x110` | 100–500 |
| Currency | `0x118` | 20–400 |
| People | `0x150` | 20.000–1.500.000 |
| Region | `0x160` | 20–40 (10 pontos) |
| Stadium | `0x168` | 1.000–300.000 |
| Team | `0x180` | 5.000–400.000 |
| Agreement | `0x1A0` | 0–5.000 |

Cada slot é um ponteiro. O vetor está em `slot + 0x80`. Os dois qwords seguintes são início e fim. A contagem é `(fim - início) / 8`, e a diferença tem de ser múltiplo de 8. Acima de 2.000.000 ponteiros o candidato é rejeitado (teto de segurança, não um tamanho esperado da database).

Um candidato só pontua se os onze slots fecharem. Continentes e regiões pesam mais. A tabela é aceite se a pontuação for pelo menos 35 e o vetor de pessoas tiver pelo menos 1.000 ponteiros. Se vários endereços pontuarem, fica o de maior pontuação.

Na build medida, o único candidato com pontuação 47 foi:

```text
game_plugin.dll base + RVA 0x4E49490
        ↓
slot People +0x150
        ↓
+0x80 → vetor
        ↓
101.748 ponteiros
```

Os outros hits na mesma região eram o mesmo bloco lido fora do alinhamento e pontuaram 0. O resto da imagem gravável de `game_plugin.dll` não teve segundo vetor com essa pontuação. Essa medição é desta build, não uma garantia para um patch futuro.

Procura:

- SHA igual ao medido: só os primeiros `0x5200000` bytes do módulo. A tabela medida cabe nessa janela, e o resto da imagem já foi varrido uma vez sem outro candidato.
- SHA diferente: a mesma janela e, se a pontuação ficar abaixo de 35, as regiões graváveis do módulo inteiro.

Os ponteiros dos slots têm de cair em memória privada committed (heap), não no código do módulo. A tabela em si está na imagem da DLL.

## 3. Separar jogador de pessoa

Cada entrada do vetor é um ponteiro para um objeto. O primeiro qword é o vtable. O descritor RTTI do MSVC está em `vtable - 8`:

- assinatura `1`;
- o campo `+4` é o deslocamento deste subobjeto dentro do objeto completo;
- o campo `+12` é o RVA do nome do tipo;
- o campo `+20` tem de apontar de volta para o próprio descritor (`pSelf`).

Se essa verificação falha, o ponteiro não entra na classificação.

Nomes lidos nesta build, com o deslocamento medido no descritor:

| Quantidade medida | Deslocamento | Tipo |
|---:|---:|---|
| 46.454 | `0x288` | `ACTUAL_PLAYER` |
| 92 | `0x380` | `ACTUAL_PLAYER_AND_NON_PLAYER` |
| 1.555 | `0x30` | `VIRTUAL_PLAYER` |
| 21.770 | `0x100` | `ACTUAL_NON_PLAYER` |
| 2 | `0x450` | `HUMAN_NON_PLAYER` |
| 2.242 | `0x138` | `OFFICIAL` |
| 1.857 | `0x88` | `SUPPORT_STAFF` |
| 447 | `0x88` | `JOURNALIST` |
| 417 | `0xC0` | `AGENT` |
| 26.792 | `0` | `RETIRED_PERSON_NAME_STRINGS` |
| 120 | `0` | `RETIRED_PERSON_NAME_POINTERS` |

Para `ACTUAL_PLAYER`, o objeto completo foi confirmado em `pessoa - 0x288`: o vtable nesse endereço tem deslocamento 0 e o nome `.?AVACTUAL_PLAYER@db@@`. Para `ACTUAL_NON_PLAYER`, a checagem do objeto completo falhou; a classe ficou a do vtable do próprio ponteiro, que já diz `ACTUAL_NON_PLAYER`.

O censo marca como jogador quem tem `ACTUAL_PLAYER` ou `VIRTUAL_PLAYER` no nome RTTI. Staff, árbitros, agentes e registos de nomes reformados ficam de fora dessa marca.

## 4. Ler UID e nome

Isto só é usado para quem passou como jogador. Os offsets foram medidos na build acima; uma amostra de 40 ponteiros espalhados pela tabela deu 40 UIDs distintos e diferentes de zero, e os nomes em `+0x50` / `+0x58` saíram como nomes reais (incluindo Kylian Mbappé, UID `85139014`).

| Campo | Onde | Forma |
|---|---|---|
| UID | pessoa `+0x0C` | `u32`. É o Unique ID curto do FM. O XML usa a forma longa `uid * 4_294_967_297` (`FmId.FromShort`) |
| Nome | pessoa `+0x50` | ponteiro → ponteiro → `u32` comprimento + UTF-8 |
| Sobrenome | pessoa `+0x58` | a mesma cadeia |
| Nome comum | pessoa `+0x60` | a mesma cadeia. Vazio na maior parte das pessoas; só entra se tiver letra, no máximo 40 caracteres e no máximo 4 palavras |

Comprimento 0 ou acima de 96, caractere de controlo, ou texto sem letra: o campo fica vazio. O nome comum em `+0x60` falhou o limiar de 20 em 40 porque a maioria dos jogadores não tem apelido separado. O censo lê o campo na mesma e usa-o quando o texto é plausível.

`VIRTUAL_PLAYER` entra no censo como jogador, mas o par `+0x50` / `+0x58` veio vazio nos 1.555 casos medidos. `DatabaseMapJoiner.IsNamedActual` exige o texto `ACTUAL_PLAYER` no tipo e pelo menos uma letra no nome. Virtuais ficam de fora do cruzamento. Entram `ACTUAL_PLAYER` e `ACTUAL_PLAYER_AND_NON_PLAYER`.

Depois do censo, se houver menos de 1.000 jogadores com nome, a leitura falha por inteiro. Não se exporta uma tabela que não tenha validado os nomes.

O clube atual do jogador é o UID do clube do time em que ele está: ponteiro de time em `pessoa - 0x158`, ou, se esse time não estiver no vetor, o time do contrato em `registration + 0x10` (`registration` em `pessoa + 0xA8`). Serve para desempatar homónimos. O catálogo de clubes continua a vir do slot `+0x0F8`: UID em `+0x0C`, nome completo em `+0xC0` e nome curto em `+0xC8`. CA, PA, atributos, nacionalidade e posições não entram neste cruzamento.

## 5. Transferências que entram no cruzamento

A aba envia sempre `reviewId`. `DatabaseMapService.MapReviewAsync` lê a revisão salva inteira (`IReviewArchive.TransfersAsync`: faixa do XML e incompletos) e junta com a cópia. Não volta a pedir a Bzzoiro. A página de 20 do Mercado não entra nesta conta.

`POST /reviews/{id}/xml` (aba Gerar XML) lê só a faixa `xml` dessa revisão e usa o mesmo `DatabaseMapJoiner`.

Sem `reviewId`, `MapAsync` ainda existe: chama `ITransferSearchService.ListAllAsync` no snapshot da fonte. A UI não usa esse ramo. Se a fonte falhar, a cópia já gravada mantém-se e a resposta traz `transferError`.

## 6. Como um movimento entra no XML

`DatabaseMapJoiner.Join` não usa o `MatchScorer` da aba Revisão. O censo não traz data de nascimento nem nacionalidade. O cruzamento usa o nome legal, o nome comum e o clube atual lidos na memória:

1. Normaliza com `NameNormalizer`: minúsculas, sem acentos, espaços colapsados. `"Kylian Mbappé"` e `"Kylian Mbappe"` caem na mesma chave.
2. Indexa cada jogador pelo nome legal (`primeiro + apelido`), pelo nome comum, e por cada palavra desses nomes com 3 ou mais letras. Partículas (`de`, `da`, `dos`, `van`) não contam como palavra.
3. Resolve origem e destino no `LiveClubIndex` antes de escolher a pessoa, para o clube poder desempatar.
4. Com duas ou mais palavras, olha primeiro o plantel do clube de origem. Entra quem tem o primeiro nome e o último nome da API, com nome do meio ou partícula no meio (`Pedro Lima` casa com `Pedro Henrique de Lima`). Se houver o nome exato e uma variação mais longa, fica o exato. Dois no mesmo clube de origem: `nome ambíguo na database`. Sem ninguém na origem, segue a chave inteira e o clube de destino.
5. Sem chave inteira, e com duas ou mais palavras: entra o jogador cujo nome contém todas as palavras da API (`Iago Borduchi` dentro de `Iago Amaral Borduchi`). Se ninguém contiver todas, aceita o nome da database quando é o da API menos uma palavra do meio e o primeiro e o último token coincidem (`Alan Franco` para `Alan Javier Franco`). Outra vez, o clube atual desempata.
6. Uma palavra só (`Maik`, `Moreira`, `Marcão`) não faz busca por inclusão. Tem de ser o nome comum, o apelido ou o primeiro nome. `Maik` não casa com `Maikon`.
7. Sem candidato: `sem jogador na database`. Vários candidatos que o clube não separa: `nome ambíguo na database`.
8. Percorre as transferências da data mais recente para a mais antiga. Se o UID já entrou, a mais antiga fica `já coberto por transferência mais recente`.
9. `LiveClubIndex` traduz origem e destino para o UID do vetor de clubes. Clubes femininos ficam de fora. A chave exata do nome completo ou curto continua a valer. Se falhar, compara de novo sem sufixo de base (`U20`, `Sub-20`) e sem designação (`FC`, `CF`, `SC`, `EC`). `Getafe` acerta `Getafe CF`. `São Paulo U20` acerta `São Paulo`. `FC København` também procura `FC Copenhagen` / `Copenhaga`. `Wolverhampton` também procura `Wolves`. Se ainda assim só um clube masculino contiver as palavras (ou o nome do clube couber nas palavras da API), usa esse. Dois masculinos com o mesmo nome: o de reputação estritamente maior. Empate, ou destino vazio que não é saída (`Unknown`, `Retired`): `clube FM não resolvido`. `No team`, `Without Club`, `sem clube` ou `livre`: rescisão. O XML grava `contract.club` com `DBID` `-1` (sem clube) e a origem no `odvl`. O jogador fica sem time. Origem e destino no mesmo UID: `mesmo clube na database`. Subir da base para o time principal não muda o clube no FM. O `club.json` não entra neste caminho.
10. Caso contrário gera um `ClubChange` e a linha fica `exportado`.

O clube do XML vem do vetor de clubes da database aberta, não do `club.json`. O clube atual da pessoa só escolhe qual homónimo é o jogador. `São Paulo` acerta o masculino cujo nome curto é esse; o feminino é ignorado.

Na execução medida: 411 exportados, 85 ambíguos, 3.955 sem jogador na database, 1.010 com clube por resolver. A resposta HTTP devolve todas as linhas. A aba pagina de 40 em 40 e filtra por jogador, clube, liga, estado e datas em cima dessa lista, sem reler o `fm.exe`. O XML leva todos os `ClubChange`.

## 7. Forma do XML

`EditorXmlExporter` é o mesmo emissor da aba Gerar XML. Cada mudança é um `<record>` dentro de `<list id="db_changes">`:

- `database_table_type` = pessoa (`FmEditorConstants.PersonTableType`, 1);
- `db_unique_id` = Unique ID longo do jogador;
- `property` = clube do contrato (`ClubPropertyId`);
- `new_value` = clube de destino (`Ttea` longo e `DBID` curto). Na rescisão, só `DBID` `-1`;
- `odvl` = clube de origem, só o `Ttea` longo;
- versão, ramo e database **2620** (`orvs` / `svvs`), como no resto do projeto.

A aba descarrega o texto como `fm26-database-map.xml`. A importação no Editor, o FMF e o save novo são manuais, iguais ao fluxo já documentado no README.

## 8. Nome e características da competição

O mesmo bloco de catálogos tem o vetor de competições no slot `+0x100`. Na build medida (`6000.0.52`, SHA-256 `3653C97F…FF73`) esse vetor tinha **8223** objetos `COMP@db`. **8066** tinham nome legível. Cada objeto segue o mesmo padrão dos clubes: UID em `+0x0C`, texto com ponteiro para string de comprimento.

| Offset | Campo | Exemplo |
|---|---|---|
| `+0x0C` | id único curto | Premier League inglesa `11`; Copa Libertadores `102415` |
| `+0x30` | `1` nacional, `0` internacional | Premier League `1`; Libertadores `0` |
| `+0x40` | nome completo | `Copa Libertadores da América`, `Sky Bet Championship` |
| `+0x48` | nome curto | `Copa Libertadores`, `Premier League` |
| `+0x58` | ponteiro de continente | `Europeu`, `Sul Americano` |
| `+0x60` | ponteiro de país | vazio nas copas continentais |
| `+0xF8` | tipo | `0` divisão principal, `1` divisão inferior, `2` copa nacional, `21` copa continental |
| `+0xF9` | gênero | `0` masculino, `1` feminino |

O país traz o nome no idioma da database em `+0x18` (`Inglaterra`) e a sigla estável em `+0x28` (`ENG`). O continente também sai traduzido.

O `competition.json` só tem nome e id (1825 entradas). O nome `Premier League` desse ficheiro é o id `13109924`, que nesta database é a liga de Gana (`First Capital Plus Premier League`). A Premier League de Inglaterra é o id `11`. A Libertadores (`102415`) está no vetor ao vivo e não está nesse JSON. Nomes curtos repetem-se: `Bundesliga` é a da Alemanha no id `22` e a da Áustria no id `136543`.

Para ligar um texto externo ao objeto: compara o nome curto e, se houver mais de um, exige a sigla do país. Sem país, usa o continente e o gênero. `Premier League` + `ENG` é o id `11`. `Libertadores` sem país, continente sul-americano e gênero masculino é o id `102415`. O nome completo traz o patrocinador da database carregada (`Serie A Enilive`, `La Liga Santander` no id `67`).

A sonda, com o `fm.exe` aberto e a database carregada:

```text
dotnet run --project tools/FmPeopleCensus -- --competitions
```

`ICompetitionCatalog` continua sem consumidor na API. O vetor ao vivo é a fonte que tem país, continente, tipo e gênero.

## O que esta feature não faz

- Não compara dois snapshots para descobrir jogadores criados por um `.fmf`.
- Grava o censo lido da memória nas tabelas `saved_databases`, `saved_database_players` e `saved_database_clubs`, no máximo cinco cópias. Não substitui o catálogo `fm_players` da aba Revisão.
- Não confirma matches na fila de revisão.
- Não usa o clube atual da pessoa como origem ou destino do XML. Esse UID só desempata homónimos. Origem e destino continuam a ser os nomes da transferência, resolvidos no vetor de clubes.
- Não trata build nova como equivalente a `6000.0.52.8888375` sem a pontuação estrutural e sem pelo menos 1.000 nomes válidos.
- Não escreve na memória do `fm.exe`. Isso é o Editor ao vivo (`PUT /editor/players/{uid}`, `WriteProcessMemory`). Esta aba continua só com `PROCESS_VM_READ`.
