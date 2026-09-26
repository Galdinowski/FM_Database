# Mapeamento ao vivo da database

Documento técnico da aba **Mapear database**. Descreve o que o código faz hoje, medido em `FmLiveDatabaseReader` e `DatabaseMapService`. Não é um plano.

Como usar esta aba, e como a Revisão mapeia jogador e time de outra forma, está em [`mapeamento.md`](mapeamento.md).

A aba não abre o ficheiro `.fmf`. Pede ao Football Manager, já em execução, que tenha a database materializada na memória, lê essa memória em modo só de leitura e cruza o resultado com as transferências recentes da fonte escolhida. O produto final é o mesmo XML de mudança de clube que o Pre-Game Editor já importa.

## Onde começa

| Peça | Ficheiro |
|---|---|
| Aba | `frontend/src/App.jsx`, `DatabasePage` |
| Pedido | `POST /database/map` em `src/FmMarketUpdater.Api/Program.cs` |
| Orquestração | `DatabaseMapService.MapAsync` |
| Leitura do processo | `FmLiveDatabaseReader.Read` |
| Cruzamento | `DatabaseMapJoiner.Join` |
| XML | `EditorXmlExporter.ExportClubChanges` |

Ao abrir a aba, a UI espera a fonte de transferências mais recentes (a que `supportsLatestTransfers` e está configurada) e envia um `POST` com `{ "source": "..." }`. O proxy do Vite para `/database` tem timeout de 300 segundos, porque a leitura da memória leva dezenas de segundos. O cruzamento usa o snapshot inteiro já salvo; a paginação fica na tabela da aba. **Mapear de novo** repete o mesmo pedido.

O fluxo de **Revisão** e **Gerar XML** continua separado: esse caminho exige confirmação manual e não usa esta leitura de memória.

## Sequência

```text
fm.exe aberto, database carregada
        ↓
OpenProcess só leitura (0x1410)
        ↓
SHA-256 + versão do executável
        ↓
game_plugin.dll
        ↓
tabela de catálogos (pontuação estrutural)
        ↓
vetor global de pessoas
        ↓
RTTI: ACTUAL_PLAYER / resto
        ↓
UID + nome + sobrenome
        ↓
transferências recentes da fonte
        ↓
nome normalizado único + nome completo ou curto do vetor de clubes
        ↓
XML <record> / db_changes do Pre-Game Editor
```

Nada neste caminho escreve no processo do jogo, no SQLite de matches, nem nos `.dat` oficiais.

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

Comprimento 0 ou acima de 96, caractere de controlo, ou texto sem letra: o campo fica vazio. O nome comum em `+0x60` foi sondado e não passou (4 em 40); o código não o lê.

`VIRTUAL_PLAYER` entra no censo como jogador, mas o par `+0x50` / `+0x58` veio vazio nos 1.555 casos medidos. `DatabaseMapJoiner.IsNamedActual` exige o texto `ACTUAL_PLAYER` no tipo e pelo menos uma letra no nome. Virtuais ficam de fora do cruzamento. Entram `ACTUAL_PLAYER` e `ACTUAL_PLAYER_AND_NON_PLAYER`.

Depois do censo, se houver menos de 1.000 jogadores com nome, a leitura falha por inteiro. Não se exporta uma tabela que não tenha validado os nomes.

O clube atual do jogador não é lido do objeto da pessoa. O catálogo de clubes é lido do slot `+0x0F8`: UID em `+0x0C`, nome completo em `+0xC0` e nome curto em `+0xC8`. CA, PA, atributos, contrato, nacionalidade e posições também não.

## 5. Transferências recentes

Com a lista de jogadores em mão, `DatabaseMapService` chama `ITransferSearchService.SearchAsync` sem filtro de clube, liga ou jogador. A fonte é a do pedido, ou a fonte padrão de feed atual (`DefaultLatestSource`) se o corpo vier vazio.

A janela é a do snapshot já salvo da fonte (`TransferDateWindow`): na Bzzoiro, a última atualização do mercado. O cruzamento lê esse snapshot inteiro. A página de 20 do mercado não entra nesta conta. Numa execução de 25 de setembro de 2026 isso foram 5.547 transferências entre 26/08/2026 e 25/09/2026.

Se a fonte falhar (sem chave, sem feed global, erro HTTP), a leitura da memória já feita não se perde. A resposta traz `transferError` e XML vazio. A aba mostra o erro e as contagens de pessoas.

## 6. Como um movimento entra no XML

`DatabaseMapJoiner.Join` não usa o `MatchScorer` da aba Revisão. Nome sozinho pontua 30 nesse scorer, abaixo do mínimo de revisão (50), porque o censo não traz data de nascimento nem nacionalidade. O cruzamento desta aba é outro:

1. Normaliza o nome com `NameNormalizer`: minúsculas, sem acentos, espaços colapsados. `"Kylian Mbappé"` e `"Kylian Mbappe"` caem na mesma chave.
2. Agrupa os jogadores com nome por essa chave.
3. Percorre as transferências da data mais recente para a mais antiga.
4. Sem chave, ou sem ninguém na database com esse nome: `sem jogador na database`.
5. Dois ou mais jogadores com o mesmo nome normalizado: `nome ambíguo na database`. Nenhum deles é exportado. Não se escolhe um ao acaso.
6. Um único jogador: se o UID já entrou por uma transferência mais recente, a mais antiga fica na tabela como `já coberto por transferência mais recente` e não entra no XML.
7. `LiveClubIndex` traduz o nome do clube de origem e o de destino para o Unique ID lido na database aberta. Entram o nome completo (`+0xC0`) e o nome curto (`+0xC8`), ambos normalizados. A chave tem de ser igual. Clubes femininos não entram no índice. Se dois masculinos partilham o nome, fica o de reputação estritamente maior. Empate sem esse desempate, ou IDs iguais nos dois lados: `clube FM não resolvido`. Não há palpite por palavras e o `club.json` não entra neste caminho.
8. Caso contrário gera um `ClubChange` e a linha fica `exportado`.

O clube vem do vetor de clubes da database aberta, não do `club.json`. O nome que a fonte mandou tem de ser igual ao nome completo ou ao nome curto. `São Paulo` acerta o clube masculino cujo nome curto é esse; o feminino é ignorado.

Na execução medida: 411 exportados, 85 ambíguos, 3.955 sem jogador na database, 1.010 com clube por resolver. A resposta HTTP devolve todas as linhas. A aba pagina de 40 em 40 e filtra por jogador, clube, liga, estado e datas em cima dessa lista, sem reler o `fm.exe`. O XML leva todos os `ClubChange`.

## 7. Forma do XML

`EditorXmlExporter` é o mesmo emissor da aba Gerar XML. Cada mudança é um `<record>` dentro de `<list id="db_changes">`:

- `database_table_type` = pessoa (`FmEditorConstants.PersonTableType`, 1);
- `db_unique_id` = Unique ID longo do jogador;
- `property` = clube do contrato (`ClubPropertyId`);
- `new_value` = clube de destino (`Ttea` longo e `DBID` curto);
- `odvl` = clube de origem, só o `Ttea` longo;
- versão, ramo e database **2620** (`orvs` / `svvs`), como no resto do projeto.

A aba descarrega o texto como `fm26-database-map.xml`. A importação no Editor, o FMF e o save novo são manuais, iguais ao fluxo já documentado no README.

## O que esta feature não faz

- Não compara dois snapshots para descobrir jogadores criados por um `.fmf`.
- Não grava a lista lida da memória no SQLite. O catálogo `fm_players` da aba Revisão não é substituído.
- Não confirma matches na fila de revisão.
- Não lê o ponteiro de clube dentro do objeto do jogador. A origem e o destino vêm do nome da transferência, resolvido nos nomes do vetor de clubes.
- Não trata build nova como equivalente a `6000.0.52.8888375` sem a pontuação estrutural e sem pelo menos 1.000 nomes válidos.
- Não escreve na memória do `fm.exe`.
