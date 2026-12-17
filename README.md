# Bohrer — plugin para Revit 2025 e 2026

Plugin com a aba **Bohrer** na faixa de opções do Revit.

| Painel | Botão | O que faz |
|---|---|---|
| Visualização | **Criar Vistas** | Cria uma ou várias vistas 3D isométricas (nome começando em "3D-IFC-"), cada uma só com os pavimentos marcados e a Design Option escolhida, com modelo de vista opcional. |
| Visualização | **Isolar › Isolar Pavimento** | Na vista 3D ativa, deixa visível só o pavimento escolhido e o que está entre ele e o pavimento de cima. Põe na vista um filtro que já oculta o que for modelado depois em outro pavimento. |
| Visualização | **Isolar › Isolar em Lote** | Tabela com as vistas 3D, o pavimento de cada uma e o pavimento isolado hoje. Isola ou restaura várias vistas de uma vez (um Ctrl+Z desfaz tudo). |
| Visualização | **Restaurar Vista** | Mostra de novo só o que o Isolar Pavimento ocultou e tira o filtro dele (o que foi ocultado à mão continua oculto). |
| Visualização | **Relatório da Vista** | Gera uma planilha (CSV) com cada elemento visível na vista 3D ativa, o nível, as cotas, o pavimento calculado e a regra usada. Serve para entender por que algo continua visível. |
| Visualização | **Vínculos › Ocultar Vínculos** | Oculta na vista ativa todos os vínculos Revit e IFC. |
| Visualização | **Vínculos › Mostrar Vínculos** | Mostra na vista ativa todos os vínculos Revit e IFC ocultos. |
| Verificação | **Parâmetro** | Para cada parâmetro escolhido (padrão: PL-MATERIAL, PL-MATERIAL_02, PL-SETOR, PL-APARTAMENTO), cria a vista "3D-IFC-SEM &lt;parâmetro&gt;" só com os elementos em que ele está vazio, nas categorias marcadas em Configurações. |
| Detalhamento | **Camadas de Acabamento** | Tabela de ambientes: escolha os tipos de reboco, pintura e rodapé de cada um, e o Bohrer cria as camadas coladas nas paredes e pilares. |
| Detalhamento | **Tabicas e Cantoneiras** | Tabela de forros: escolha tabica, cantoneira ou nada em cada um, e o Bohrer cria as peças nas bordas encostadas em parede, pilar ou sanca, com os cantos em meia-esquadria. |
| Documentação | **Cota de Nível** | Em planta, onde o revestimento está sobre o contrapiso: abre a cota de nível do próprio Revit (com a prévia de sempre) e troca cada cota colocada por duas, uma sobre a outra, com NA (topo do revestimento) e NO (base do contrapiso). Os valores se atualizam com o modelo. |
| Bohrer | **Configurações** | Ajustes dos botões, gravados no modelo. Aba Parâmetro: matriz parâmetro × categoria com as categorias conferidas de cada parâmetro. Aba Camadas: o acabamento padrão e o que cada tipo de parede recebe. Aba Cota de nível: as palavras que reconhecem o contrapiso e o revestimento. |
| Bohrer | **Ajuda** | Janela com uma aba por botão, escrita para quem não conhece o plugin: para que serve, o que conferir antes de usar, o passo a passo e as regras que ele segue. A aba Início mostra o que o modelo precisa ter e em que vista cada botão funciona. Fica aberta enquanto se trabalha no Revit. |
| Bohrer | **Sobre** | Versão, autor (Fernando Zanoni) e atalhos para as pastas de logs e configurações. |

**Isolar** e **Vínculos** são botões com seta, como o "3D View" do Revit: clique e escolha o comando na lista.
Comandos da mesma família ficam juntos num botão assim, para a aba não crescer a cada função nova (o grupo de um comando
é o `Group` do `RibbonCommand`; os grupos ficam em `RibbonLayout.Groups`).

## Isolar Pavimento: como decide o que fica visível

Cada elemento pertence a **um único pavimento**. A soma das vistas de todos os pavimentos é o modelo inteiro, sem
elementos repetidos nos IFCs federados. A regra, em ordem:

1. **Posição:** se o elemento cabe inteiro entre o pavimento e o pavimento de cima, ele é desse pavimento.
   Ex.: a cantoneira de forro vinculada ao nível de cima aparece no pavimento de baixo.
2. **Vínculo:** se não cabe, ele segue o nível ao qual está vinculado. Ex.: laje e vigas do pavimento de cima;
   pilares contínuos e prumadas, que aparecem só no nível da base.
3. **Base:** sem vínculo, vale o pavimento onde está a base do elemento.

Detalhes:

- Só contam como pavimento os níveis marcados como **Pavimento da edificação** (o mesmo critério do exportador IFC).
  Se nenhum estiver marcado, todos os níveis são usados. Elementos de níveis auxiliares (ex.: "Forro Térreo")
  vão para o pavimento logo abaixo desse nível. Um nível marcado que fica até 10 cm acima de outro pavimento (ex.:
  "AUX-ESCADA", 2,5 cm acima do 2º pavimento) também é auxiliar dele: a escada desenhada nele fica com o 2º.
- **Tolerância no topo** (padrão 10 cm, ajustável na janela): para contar como "entre os pavimentos", o elemento
  precisa terminar pelo menos essa distância abaixo do pavimento de cima.
- **Pisos, Vigas, Fundações e Telhados** seguem só o vínculo (a regra de posição não vale para eles).
- **Famílias aninhadas compartilhadas** (requadro de porta de elevador, cuba de bancada...) vão para o pavimento da
  família principal. No Revit elas são elementos à parte: ocultar a família principal não as oculta.
- Peças de outro elemento (painéis e montantes de cortina, lances e patamares de escada, corrimãos) somem e aparecem
  junto com o elemento principal.
- A ocultação é permanente ("Ocultar na vista"), então sai no IFC exportado com "somente elementos visíveis na vista".
  O que o Bohrer ocultou fica registrado dentro do .rvt, na própria vista.
- **Filtro do Isolar:** a vista também recebe um filtro de vista do Revit (nome começando em "Bohrer Isolar - ") que
  oculta o que está vinculado ao nível de outro pavimento. Assim, o que for modelado depois em outro pavimento já
  nasce oculto, sem rodar o Isolar de novo. O filtro vai por nível, não pela regra de posição: o que for modelado
  depois no próprio pavimento mas vinculado ao nível de outro (ex.: parede com a base no nível de baixo) também fica
  oculto. Exceção: família ou tubo vinculado ao nível do pavimento de cima e pendurado pelo menos a tolerância do topo
  abaixo dele (cantoneira de forro, luminária, tubo sob a laje) continua visível, como na regra de posição. Os
  elementos que já existem e que o filtro oculta mesmo sendo do pavimento vão para o log.
- O Revit não tem um parâmetro de nível comum a todas as categorias, e não aceita num filtro só regras de parâmetros
  diferentes. Por isso são alguns filtros por pavimento, um por parâmetro: "Bohrer Isolar - 23º PAV. TIPO - Paredes"
  (Restrição da base), "... - Nível" (pisos, forros, portas, janelas), "... - Nível e elevação" (mobiliário, louças,
  luminárias, equipamentos, modelos genéricos, conexões de tubo...), "... - Vigas", "... - Pilares estruturais",
  "... - Escadas", "... - Guarda-corpos" e "... - Telhados". Filtros que nenhuma vista usa mais são apagados.
- **O que o filtro não pega** (o Revit não deixa filtrar pelo nível): tubos, dutos, eletrodutos e eletrocalhas (só
  têm elevação), pilares arquitetônicos, molduras de parede (rodapé), painéis e montantes de cortina, e famílias sem
  nível (hospedadas em parede ou bancada, aninhadas). Esses, se modelados depois em outro pavimento, aparecem: rode o
  Isolar de novo antes de exportar. O log mostra quanto do que foi ocultado o filtro cobre e o que ficou de fora.
- **Camadas de Acabamento** já cuidam do que criam: as camadas e rodapés novos de um pavimento são ocultados nas
  vistas isoladas dos outros pavimentos (e entram no registro delas, para o Restaurar Vista).
- Vista com modelo de vista que controla os filtros: o filtro não é aplicado (aviso no resumo).
- Vínculos não são alterados por esta função (use Ocultar/Mostrar Vínculos, no painel Visualização).
- Se o nome da vista não começa com "3D-IFC-", o Bohrer pergunta antes de isolar.

### Isolar em Lote

A tabela lista as vistas 3D do modelo (por padrão só as que começam com "3D-IFC-"). Para cada vista, escolha o
pavimento na coluna **Pavimento**, ou clique em **Sugerir por nome**, que entende nomes como "3D-IFC-TÉRREO" e
"3D-IFC-PAV02" (→ "2º PAV. TIPO"). A coluna **Isolada hoje** mostra o pavimento aplicado em cada vista e quando.
Marque as vistas e clique em **Isolar marcadas** ou **Restaurar marcadas**.

### Criar Vistas

Clique em **Criar Vistas**. À esquerda fica a lista das vistas a criar; **+ Nova vista** adiciona outra, já com o nome
começando em "3D-IFC-" (é só continuar o texto). À direita, os campos da vista selecionada:

- **Nome:** usado exatamente como digitado. Nome vazio, repetido na lista, igual a uma vista 3D existente ou com
  caracteres proibidos aparece em vermelho e bloqueia a criação.
- **Pavimentos:** marque um ou vários. A vista mostra só os elementos desses pavimentos, com a regra do Isolar
  Pavimento (sem section box, sem mexer nos elementos).
- **Design Options:** uma escolha por conjunto. "Só Main Model" esconde as opções do conjunto; escolher uma opção
  mostra o Main Model e essa opção.
- **Modelo de vista:** opcional (lista só os modelos de vista 3D).
- **Pasta no navegador** (embaixo, vale para todas): valor do parâmetro "Etapas do Projeto"; começa com o da vista ativa.

Todas as vistas são criadas de uma vez (um Ctrl+Z desfaz tudo) e a primeira é aberta. Restaurar Vista e Isolar em
Lote funcionam nelas como em qualquer vista isolada.

Como a opção é escolhida: a API do Revit não altera a aba Design Options do V/G, mas altera o "Visible In Option" da
vista. O Bohrer grava a opção nesse parâmetro (o Revit passa o V/G do conjunto para ela) e depois volta para "all",
para a vista não ficar presa à opção. Se o modelo de vista controlar as Design Options, ele manda; o Bohrer confere e
avisa quando a opção escolhida não aparece na vista.

### Parâmetro

Abra uma vista 3D (ela é a base das vistas criadas) e clique em **Parâmetro**. A lista mostra os parâmetros de projeto
e compartilhados vinculados às categorias conferidas, com busca. Para cada parâmetro marcado, o Bohrer:

- duplica a vista ativa como **3D-IFC-SEM &lt;parâmetro&gt;**, na pasta "13 - COMPATIBILIZAÇÃO" (parâmetro "Etapas do Projeto");
- deixa visíveis só as categorias marcadas para o parâmetro em **Configurações** e oculta os vínculos;
- aplica o filtro "Bohrer - &lt;parâmetro&gt; preenchido" oculto: ao preencher o parâmetro, o elemento some da vista;
- mostra quantos elementos estão sem valor em cada vista.

Rodar de novo atualiza as vistas que já existem. Vazio e nunca preenchido contam como "sem valor". A última seleção é
lembrada.

O Revit não mostra ambientes (Rooms) em vistas 3D. Quando Rooms está marcado, o Bohrer conta os ambientes sem valor no
modelo todo e mostra o número no resumo; um parâmetro marcado só em Rooms não ganha vista.

### Configurações

Botão **Configurações** no painel Bohrer. A aba **Parâmetro** tem uma matriz: cada linha é um parâmetro e cada coluna
uma categoria (Air Terminals, Casework, Ceilings, Columns, Curtain Wall, Doors, Floors, Furniture, Generic Models,
Gutters, Lighting Fixtures, Mechanical Equipment, Planting, Plumbing Fixtures, Railings, Roofs, Rooms, Specialty
Equipment, Stairs, Wall Sweeps, Walls, Windows). Curtain Wall junta Curtain Panels, Curtain Systems e Curtain Wall
Mullions.

- Marque em quais categorias cada parâmetro é conferido. Toda célula pode ser marcada.
- Células cinza: os elementos da categoria não têm o parâmetro. Se marcar, a categoria entra na vista e todos os
  elementos dela contam como sem valor (o resumo avisa, ex.: "sem o parâmetro (todos contam como vazios): Doors").
  Serve para achar categorias em que o parâmetro ainda precisa ser vinculado.
- A caixa ao lado do nome marca as categorias que têm o parâmetro, ou desmarca todas. Clicar no nome da categoria
  marca ou desmarca a coluna (respeita a busca).
- Por padrão ficam marcadas as categorias que têm o parâmetro. Parâmetro novo, ou categoria vinculada depois, já
  entra marcado; só o que foge do padrão fica gravado.
- Fica gravado **no modelo** (vale para todos que abrem o arquivo). Salvar cria uma transação; um Ctrl+Z desfaz.

As colunas ficam em [`CheckColumns.cs`](src/Bohrer.Revit/Features/Verification/ParameterCheck/CheckColumns.cs).

### Relatório da Vista

Gravado em `%AppData%\Bohrer\relatorios` (separador `;`, abre direto no Excel). A coluna **Situação** diz se o
elemento é do pavimento isolado, de outro pavimento (o modelo mudou depois de isolar) ou se ficou fora da análise
(câmeras, elementos sem geometria etc.).

A regra fica em [`src/Bohrer.Core/Storeys/StoreyClassifier.cs`](src/Bohrer.Core/Storeys/StoreyClassifier.cs) e é coberta
pelos testes em [`tests/Bohrer.Core.Tests`](tests/Bohrer.Core.Tests).

## Camadas de Acabamento (Detalhamento)

A tabela lista os ambientes (Rooms) do modelo, com filtro por pavimento e busca. O pavimento segue a regra do Isolar
Pavimento: um ambiente de nível auxiliar (ex.: a escada no "AUX-ESCADA", 2,5 cm acima do 2º) aparece no pavimento de
baixo, e a coluna Pavimento mostra os dois nomes. Em cada linha, escolha:

- **Reboco** e **Pintura**: tipos de parede básica com até 5 cm (os tipos do modelo). Um tipo fino que tem o mesmo
  nome de um tipo mais grosso (ex.: "ENCHIMENTO - 2cm" e "ENCHIMENTO - 10cm", "DRYWALL - 2.5cm" e "DRYWALL - 9.5cm")
  é parede, não camada: recebe pintura e não deixa o ambiente como "Acabamento manual";
- **Alt. reboco / Alt. pintura**: altura em cm a partir do topo do piso; vazio = acompanha a parede;
- **Até o forro**: a pintura para na face de baixo do forro, quando o ambiente tem forro;
- **Rodapé**: tipo de moldura de parede (Wall Sweep).

Clicar no título de uma coluna ordena a tabela por ela; o funil ao lado do título abre a lista de valores da coluna
para filtrar, como no Excel (o funil fica azul enquanto filtra; **Limpar filtro** volta a mostrar tudo). A caixa no
título da primeira coluna marca todas as linhas que aparecem; com todas marcadas, desmarca. Com umas marcadas e outras
não, ela mostra um quadradinho cheio, e o clique marca todas.

Com Design Options no modelo aparece o filtro **Opção**, ao lado do Nível: "Main Model" mostra só os ambientes do Main;
uma opção mostra os ambientes dela e os do Main. Ele só filtra a lista. As camadas nascem na opção ativa no Revit (a
linha embaixo da tabela diz qual), porque a API do Revit não deixa um add-in trocar a opção ativa nem criar elementos
em outra opção.

Escolher um tipo marca a linha. **Copiar para as marcadas** repete as escolhas da linha selecionada (a última em que
você clicou fora da caixa de marcar) nas outras linhas marcadas; a dica do botão diz de qual linha e para quantas. As
escolhas ficam lembradas pelo nome do ambiente (SALA, DORM. 1...) para os outros pavimentos.

**Aplicar padrão** põe nas linhas marcadas o acabamento padrão do modelo (reboco, pintura, rodapé, alturas e "até o
forro"), substituindo o que estava nelas. O padrão se escolhe em **Configurações › Camadas**; sem padrão gravado o
botão fica desligado, e a dica dele mostra o padrão.

### Configurações › Camadas

Gravado no modelo, vale para todos que abrem o arquivo:

- **Padrão de camadas:** uma linha por camada, com os tipos e alturas que o botão Aplicar padrão põe nas linhas
  marcadas. **REBOCO:** tipo, altura e **Parede inteira**. **PINTURA:** tipo, altura, **Parede inteira** e **Até o
  forro**. **RODAPÉ:** tipo. Parede inteira marcada: a camada sobe até o topo da parede (a altura fica vazia e
  desligada). Desmarcada: informe a altura, senão Salvar fica desligado.
- **O que cada parede recebe:** tabela com os tipos de parede do modelo (os de acabamento ficam de fora), com
  colunas **Reboco**, **Pintura** e **Rodapé**. Desmarque o que o tipo não recebe: a alvenaria que só leva reboco (a
  pintura fica para depois), o drywall que não leva reboco. A caixa no título de Reboco, Pintura e Rodapé marca ou
  desmarca a coluna nos tipos que aparecem (quadradinho cheio: misto); o funil de cada coluna filtra, como na janela
  das camadas. Por padrão tudo vem marcado, menos o reboco nos tipos com "DRYWALL" no nome. "Só tipos com paredes no
  modelo" esconde os tipos sem paredes.
- O rodapé vai na camada de fora: a pintura ou, onde o tipo não recebe pintura, o reboco. Um tipo sem reboco nem
  pintura não ganha rodapé.

Como as camadas são criadas:

- **Só o que aparece na vista ativa:** paredes e pilares ocultos na vista onde o comando é aberto (ocultar elemento,
  filtro, categoria, Design Option) não recebem camada. Abra o comando na vista 3D isolada do pavimento (ou na planta
  dele). Numa folha, tabela ou vista de desenho valem todas as paredes. O resumo diz qual vista valeu e quantos
  trechos ficaram sem camada por parede oculta.
- Reboco colado na face da parede ou pilar, pintura colada no reboco e rodapé na base da pintura.
- Nascem no topo do piso do ambiente (contrapiso), mesmo que a parede desça até a laje.
- **Uma camada por face:** trechos em linha, na mesma face e com as mesmas alturas, viram uma parede só, mesmo passando
  por várias paredes. Portas e janelas são recortadas nela até a borda do alizar ou guarnição; só um vão da altura toda
  da camada a separa em duas. Faces com degrau de até 1 cm contam como a mesma face (a camada fica na que avança mais
  para dentro do ambiente).
- **Cantos:** as camadas do mesmo tipo se encontram a 90° (uma para na face da outra, sem vazio) e o rodapé dobra o
  canto junto. Onde a parede vizinha não tem aquela camada (drywall sem reboco), a camada vai até a face dela. Onde o
  Revit uniria a camada a uma parede do projeto (uma sanca no canto, por exemplo), as duas camadas ficam soltas e
  encostadas: o rodapé fecha o canto a topo, sem meia-esquadria, e a parede do projeto não é mexida. A mensagem do
  Revit "Can't keep elements joined" não aparece mais: os elementos são desunidos sem perguntar (fica no log).
- **Rodapé:** contínuo ao longo da face e interrompido nas portas, na borda do alizar. O Bohrer liga "Cortado por
  inserções" no tipo de rodapé quando precisa (e avisa).
- **Viga:** parede que para embaixo de uma viga (paralela, até 5 cm do topo) não limita a camada: reboco e pintura
  seguem na frente da viga até o forro, ou até a laje se não houver forro.
- **Sanca ou fechamento na frente da face:** uma parede que não chega ao piso (sanca de drywall acima dos armários,
  por exemplo) não entra no contorno do ambiente. A camada não passa por dentro dela: para embaixo e segue na face
  dela.
- O que cada tipo de parede recebe vem de Configurações › Camadas (padrão: drywall só pintura e rodapé). Uma ponta
  sem reboco de até 15 cm em linha entre paredes rebocadas recebe reboco também, para a camada seguir contínua.
- São paredes (categoria Wall, exportam como IfcWall) e não delimitam ambientes.
- Recebem PL-SETOR, PL-APARTAMENTO e PL-AMBIENTE do ambiente (sem PL-AMBIENTE, vale o nome do ambiente).
- Rodar de novo substitui só as camadas que o Bohrer criou; **Remover camadas** apaga essas camadas.
- Ambientes que já têm acabamento feito à mão (parede fina que não é do Bohrer no contorno) ficam de fora, com aviso
  na coluna Situação.
- **Design Options:** podem ser marcados os ambientes da opção ativa e os do Main Model. As camadas nascem na opção
  ativa, como tudo que o Revit cria: um ambiente do Main com uma opção ativa recebe as camadas nessa opção (coluna
  Situação: "Do Main: cria na opção ativa"). Paredes do Main no contorno de um ambiente da opção também recebem a
  camada, na opção do ambiente. Ambientes de outras opções ficam de fora, com a opção deles na coluna Situação: ative a
  opção e rode de novo.
- **Onde as camadas de uma opção aparecem:** as camadas criadas na OPC02 ou na OPC03 (opções secundárias) não
  aparecem numa vista com Design Options em "Automatic", que mostra o Main Model e a opção primária. Para vê-las, na
  vista: V/G › Design Options › escolha a opção no conjunto (ou deixe a opção ativa enquanto trabalha).
- **Linhas de separação de ambientes:** se o contorno é uma linha de separação desenhada sobre uma parede (no eixo ou
  dentro da espessura, até 2 cm fora da face; numa segunda procura, até 5 cm, como a linha de um corredor que passa a
  4 cm do drywall), a camada vai na face da parede. Conta a geometria da parede com as
  uniões, que podem passar do eixo (ex.: drywall de 12 cm em linha com um de 21 cm). A ponta de uma parede que chega
  de frente na linha também conta: no canto em L de dois drywalls, a ponta de um fica em linha com a face do outro e
  a camada segue contínua pelas duas; a camada da ponta fica só na espessura da parede (não passa da quina). Uma linha
  que passa por várias paredes é dividida, uma camada por parede;
  frestas de até 5 cm entre elas não viram buraco, e um pedacinho de até 5 cm vai para o trecho vizinho (no canto de
  uma porta, os 13 cm entre a ponta de um drywall e a face do outro recebem camada). Onde não há parede embaixo, não há camada, salvo a ponta de uma
  parede que chega na face (até 30 cm, com as faces dos dois lados alinhadas e uma parede ou pilar logo atrás): a
  camada passa reto por cima dela. Sem nada atrás é um vão e fica sem camada. Um trecho do contorno que o Revit
  devolve sem elemento (o pedacinho de face no canto de uma caixa, onde a linha encosta na parede) também procura a
  parede embaixo.
- **Parede que nasce dentro do ambiente:** uma parede que sai a 90° de outra e termina solta dentro do ambiente (a
  divisória entre o vaso e o box, num banheiro desenhado com linhas de separação) fica fora do contorno do Revit. O
  Bohrer a põe no contorno: a camada da parede do fundo para onde ela começa e contorna as duas faces e a ponta.
- **Revestimento colado na face:** uma parede paralela colada na face do contorno (até 2 cm), do piso a pelo menos
  2,10 m (um drywall na frente da alvenaria), passa a ser a face do ambiente. A camada vai na face dela, e as camadas
  das paredes dos lados param nela em vez de seguir por trás. Se ela não cobre a face inteira, as pontas dela também
  recebem camada. Mais baixa, é sanca ou bancada: a camada é recortada nela.
- **Quina entre ambientes:** numa quina (canto para fora) com uma face em cada ambiente, como a caixa de um shaft com a
  porta para a varanda e o lado para o corredor, cada ambiente leva a camada até a quina. Depois de criar todos, as duas
  camadas do mesmo tipo avançam até se encontrar (até 10 cm) e se unem; o rodapé dobra junto.
- **Ponta de parede fora dos ambientes:** a face da ponta de uma parede que não fica em nenhum ambiente (entre duas
  linhas de separação) recebe a camada que os dois lados têm (reboco por baixo, pintura por cima, e o rodapé se os
  lados têm), unida às camadas dos lados.
- **Camada contínua entre ambientes:** quando a parede segue de um ambiente para o outro e só uma linha de separação
  divide os dois, a camada (reboco com reboco, pintura com pintura) vira uma parede só, sem corte na linha. Ela fica com
  o tipo, a altura, o rodapé e os parâmetros do ambiente que tem a maior parte. Ao rodar de novo um desses ambientes, os
  vizinhos que dividem a camada com ele são refeitos junto, com as escolhas da tabela.
- Pedaços com menos de 1 cm (entre a porta e o canto, acima de uma porta quase no forro) não viram camada. Se o Revit
  não conseguir gerar um pedaço, ele fica de fora e o resultado avisa; o resto do ambiente é criado.

Cada ambiente é uma etapa: se um falhar, os outros seguem. Um Ctrl+Z desfaz tudo de uma vez. O log
(`%APPDATA%\Bohrer\logs`) diz, por ambiente, quantos trechos do contorno receberam camada e por que os outros não.

## Tabicas e Cantoneiras (Detalhamento)

Tabela com os forros do modelo (pavimento, ambiente embaixo, tipo, altura e situação). Em cada forro escolhe-se
**Tabica**, **Cantoneira** ou **Nenhum**; escolher já marca a linha, e os botões do alto aplicam a escolha a todos os
marcados. **Criar peças** faz os forros marcados (Nenhum só apaga as peças do Bohrer do forro). Filtros: **Pavimento**,
**Opção** (com Design Options: os forros da opção escolhida e os do Main Model, como no botão Camadas), a busca e o
funil de cada coluna.

- A peça vai na **aresta de cima do forro**, com o perfil posicionado como no Sweep feito à mão (deslocamento
  horizontal, vertical, ângulo e espelhar, das Configurações). Uma peça por trecho reto, de canto a canto; nos cantos as
  duas peças se encontram em **meia-esquadria** (45° num canto reto, a bissetriz nos outros, até 60° de corte), tanto no
  canto do forro quanto na quina de parede ou pilar. Ponta sem peça do outro lado fica reta.
- Recebem peça os trechos da borda encostados (até 3 cm) em **parede** (pilar modelado como parede vale), **pilar** ou
  **sanca** (Modelo Genérico com a palavra das Configurações no nome, padrão "SANCA"). A borda sem nada encostado
  (desnível sem a sanca no modelo) também recebe, a não ser que a opção esteja desligada. Onde o forro encosta em outro
  forro na mesma altura, não. Nos desníveis, o forro de baixo e o de cima recebem peça.
- Cada peça é um **Modelo Genérico baseado em linha**: o Bohrer monta a família a partir do modelo "Generic Model line
  based", extrudando o perfil escolhido, com o parâmetro de tipo "Material da peça", a subcategoria e IfcCovering /
  MOLDING. O tipo tem o nome do subperfil. Mudar perfil, subperfil, deslocamentos ou subcategoria refaz a família e todas
  as peças dela acompanham. Sem DirectShape. Os cortes das pontas são os parâmetros de instância **Ângulo início** e
  **Ângulo fim** (0 = ponta reta): o sólido passa um pouco das pontas e um vazio em cada ponta (mescla entre dois
  retângulos presos a planos que andam com o ângulo) corta o que fica além do plano do corte.
- As peças ficam **soltas, fora dos grupos**, na mesma Design Option do forro (só os forros da opção ativa podem ser
  feitos; os outros aparecem para consulta). Recebem PL-SETOR, PL-APARTAMENTO e PL-AMBIENTE do forro ou, se vazios
  nele, do ambiente embaixo dele.
- As peças são marcadas no .rvt com o forro de origem e uma marca da forma do forro: a coluna **Situação** avisa quando o
  forro mudou depois das peças e quando o forro tem tabica ou cantoneira feita à mão (o Bohrer não apaga essas).
- O acabamento escolhido fica lembrado por tipo de forro e é a sugestão para os forros ainda sem peça.

### Configurações › Tabicas e Cantoneiras

Para a tabica e para a cantoneira: **nome** da família, **perfil** (família de perfil do modelo), **subperfil** (tipo
do perfil), **material**, **subcategoria** e os deslocamentos e ângulo. Também as palavras das **sancas**, se a borda
sem parede recebe peça e os **parâmetros** copiados. Padrões: tabica PL-TABICA FORRO DE GESSO (H 2,2 cm, V −5 cm) e
cantoneira PL-CANTONEIRA FORRO DE GESSO (H 0, V −5 cm), material CHAPA DE AÇO GALVANIZADO COM PINTURA BRANCA,
subcategoria "CANTONEIRA/ TABICA". Fica gravado no modelo.

O cálculo dos trechos (contato com o fechamento, frestas, ângulo dos cortes nos cantos) fica em
[`TrimLayout.cs`](src/Bohrer.Core/CeilingTrims/TrimLayout.cs), com testes; a família, em
[`TrimFamilyBuilder.cs`](src/Bohrer.Revit/Features/Detailing/CeilingTrims/TrimFamilyBuilder.cs).

## Cota de Nível (Documentação)

Numa planta de piso, o botão abre a **cota de nível do próprio Revit**, com a prévia que segue o mouse: clique **no
piso** (o ponto cotado), **no cotovelo** da chamada e **no fim do ombro**, quantas vezes quiser. Ao terminar (Esc, ou
outra ferramenta), o Bohrer troca cada cota colocada por duas cotas de nível do Revit, uma sobre a outra, no mesmo
lugar (piso, cotovelo, lado do ombro e tipo): procura no ponto o revestimento e o contrapiso empilhados.

O Revit só deixa um add-in mexer no modelo fora das ferramentas, por isso a troca acontece ao terminar, não a cada
clique. A cota nativa usada pelo usuário por conta própria (sem o botão do Bohrer) continua simples.

- **NA** no topo do piso de cima (revestimento) e **NO** na base do piso de baixo (contrapiso). São cotas nativas: os
  valores se atualizam quando o modelo muda.
- Os pisos são reconhecidos pelo nome do tipo, com as palavras de **Configurações › Cota de nível** (gravadas no
  modelo): por padrão, contrapiso tem "CONTRAPISO"; revestimento tem "REVESTIMENTO", "ACABAMENTO" ou "PISO" (e não é
  contrapiso). A aba lista os tipos de piso do modelo e mostra, enquanto se digita, como cada um é reconhecido. Os dois
  pisos precisam estar encostados (folga de até 5 cm, ajustável na aba); o piso do pavimento de baixo não entra.
- Cota num piso só (ou sem revestimento ou contrapiso), num elemento que não é piso (móvel, parede) ou num vínculo:
  a cota é retirada e o Bohrer avisa, com o motivo de cada uma em Detalhes. Com móveis em cima do piso, passe o mouse
  onde o Revit destaca o piso (a dica diz "Floors").
- Usa o tipo escolhido na ferramenta nativa (Properties). Se o tipo não tiver indicador de topo e de base, o Bohrer
  escreve os prefixos "NA " e "NO ". O texto do NO fica logo abaixo do ombro da chamada. O ombro vai até o terceiro
  clique, mas nunca fica menor que o texto (medido na fonte do tipo), para a chamada não cortar as letras dos dois
  lados.

Palavras e folga ficam no modelo (Configurações › Cota de nível); sem elas, valem as de `SpotElevation` no
`settings.json`, onde ficam também os prefixos. A troca da cota nativa fica em
[`NativeSpotSession.cs`](src/Bohrer.Revit/Features/Documentation/SpotElevation/NativeSpotSession.cs). A regra do empilhamento fica em
[`FloorStack.cs`](src/Bohrer.Core/Documentation/FloorStack.cs), com testes.

## Ajuda (Bohrer)

Abre em qualquer momento, até sem projeto aberto, e não trava o Revit: dá para seguir o "Antes de usar" com a janela
aberta. Clicar de novo traz a mesma janela para a frente. Cada aba tem o ícone e o painel do botão, onde ele funciona,
**Antes de usar** (lista para marcar), **Passo a passo**, **Regras** e **Atenção**; a aba **Início** junta o que o
modelo precisa ter, o que vale para todos os botões e a tabela de onde cada um funciona (clicar no nome abre a aba).

Os textos ficam em [`HelpCatalog.cs`](src/Bohrer.Core/Help/HelpCatalog.cs), com `**negrito**`, `*itálico*` e
`` `código` ``; a janela ([`HelpWindow`](src/Bohrer.Revit/Features/General/Help/HelpWindow.xaml.cs)) monta as abas a
partir dele. **Ao mudar a regra de um botão, atualize também o texto da Ajuda** (os testes conferem que toda aba tem
passo a passo e regras e que a marcação fecha).

## Instalar e desinstalar

- **`Bohrer-Setup-<versão>.exe`**: instala para o usuário atual, **sem precisar de administrador**, em
  `%AppData%\Autodesk\Revit\Addins\2025` e `\2026`. Mostra só as versões do Revit encontradas no computador.
- **`Bohrer-Desinstalar.exe`**: remove o Bohrer. O Bohrer também aparece em *Configurações → Aplicativos instalados*.

Os dois pedem para fechar o Revit antes de continuar. Também aceitam `/VERYSILENT` para instalação automática.
Os dois só mexem nos arquivos do Bohrer (a pasta `Bohrer` e o `Bohrer.addin` de cada versão): os outros add-ins
instalados na mesma pasta ficam como estão.

Na primeira vez que o Revit abrir com o Bohrer, ele mostra o aviso de **suplemento não assinado**.
Escolha *Sempre carregar* (ou *Carregar uma vez*). O aviso some quando o plugin passar a ser assinado
com um certificado de assinatura de código.

## Desenvolvimento

### Requisitos

- .NET 8 SDK
- Inno Setup 6 (`winget install JRSoftware.InnoSetup`), só para gerar os instaladores

A API do Revit vem por NuGet (pacotes `Nice3point.Revit.Api.*`), então não é preciso ter o Revit instalado para compilar.

### Compilar

```powershell
.\build.ps1              # testes + Revit 2025 e 2026 + ícones + instaladores em dist\
.\build.ps1 -SkipTests
.\build.ps1 -SkipInstaller
```

Para testar no Revit sem gerar o instalador (copia direto para a pasta de add-ins):

```powershell
dotnet build src\Bohrer.Revit -c Debug -p:RevitVersion=2025 -p:DeployToRevit=true
```

A versão do plugin fica em `<Version>` no [`Directory.Build.props`](Directory.Build.props).

### Estrutura

```
src/
  Bohrer.Core/                 Regras puras, sem Revit (testáveis), e os textos da Ajuda
  Bohrer.Revit/                O plugin
    App/                       Inicialização, aba e painéis (RibbonLayout.cs)
    Commands/                  Base dos comandos, atributo do botão, regras de habilitação
    Infrastructure/            Log, configurações, dados gravados no .rvt, mensagens
    Shared/Icons/              Ícones vetoriais (nítidos em qualquer escala e tema)
    Shared/UI/                 Estilos, base das janelas (WPF/MVVM) e janela de mensagens
    Features/
      Visualization/CreateViews/     Criar Vistas
      Visualization/IsolateStorey/   Isolar Pavimento, Isolar em Lote, Restaurar Vista, Relatório da Vista
      Visualization/Links/           Ocultar e Mostrar Vínculos
      Verification/ParameterCheck/   Parâmetro
      Detailing/FinishLayers/        Camadas de Acabamento
      Detailing/CeilingTrims/        Tabicas e Cantoneiras
      Documentation/SpotElevation/   Cota de Nível
      General/                       Sobre, Configurações e Ajuda
tests/Bohrer.Core.Tests/       Testes da regra de pavimentos, dos nomes de vista, do recorte das camadas, da divisão das linhas
                               de separação, da matriz de categorias, do empilhamento de pisos da cota, dos trechos das tabicas
                               e dos textos da Ajuda
tools/Bohrer.IconExport/       Gera assets/bohrer.ico e as prévias dos ícones
installer/                     Scripts do Inno Setup (instalador e desinstalador)
```

### Como adicionar uma função nova

1. Crie uma pasta em `src/Bohrer.Revit/Features/<Área>/`.
2. Crie a classe do comando herdando de `BohrerCommand` e marque com `[RibbonCommand]`:

```csharp
[Transaction(TransactionMode.Manual)]
[RibbonCommand(PanelIds.Verification, "Meu\nComando", IconKeys.Logo,
    Order = 30,
    ToolTip = "O que o comando faz.",
    Availability = typeof(Active3DViewAvailability))]
public sealed class MyCommand : BohrerCommand
{
    protected override Result Run(CommandContext context)
    {
        // context.Document, context.ActiveView, context.UiDocument...
        // Lance UserMessageException("...") para parar com uma mensagem amigável.
        return Result.Succeeded;
    }
}
```

O botão aparece sozinho no painel ao abrir o Revit. Erros são gravados no log e mostrados ao usuário pela classe base.
Escreva também a aba dele na Ajuda, em `HelpCatalog.cs`.

- **Painel novo:** adicione o Id em `PanelIds` e uma linha em `RibbonLayout.Panels` (a ordem da lista é a ordem na aba).
- **Ícone novo:** adicione a chave em `IconKeys` e o desenho em `IconLibrary` (grade de 32×32). Rode
  `.\build.ps1 -SkipTests` e veja `assets\preview\icones.png` nos temas claro e escuro.

### Configurações e logs

- Configurações: `%AppData%\Bohrer\settings.json` (tolerâncias, categorias, parâmetros padrão, espessura máxima
  das camadas, palavras de drywall, as escolhas lembradas por ambiente e, em `SpotElevation`, as palavras dos tipos de
  piso, a folga e os prefixos da Cota de Nível).
- Mensagens: janela própria do Bohrer (`Shared/UI/MessageWindow`), com título, uma ou duas linhas e **Detalhes**
  recolhidos. Use `Dialogs.Success/Info/Warning/Error`, `Dialogs.Summary` (listas com ✓/⚠/✗) e `Dialogs.Confirm`.
- Configurações do modelo (matriz do Parâmetro, padrão de camadas, o que cada parede recebe, palavras da Cota de
  Nível): dentro do .rvt, num elemento de dados do Bohrer (Extensible Storage).
- Logs: `%AppData%\Bohrer\logs\bohrer-AAAA-MM-DD.log` (guardados por 30 dias).
