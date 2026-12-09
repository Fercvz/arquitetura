# Bohrer — plugin para Revit 2025 e 2026

Plugin com a aba **Bohrer** na faixa de opções do Revit.

| Painel | Botão | O que faz |
|---|---|---|
| Visualização | **Criar Vistas** | Cria uma ou várias vistas 3D isométricas (nome começando em "3D-IFC-"), cada uma só com os pavimentos marcados e a Design Option escolhida, com modelo de vista opcional. |
| Visualização | **Isolar Pavimento** | Na vista 3D ativa, deixa visível só o pavimento escolhido e o que está entre ele e o pavimento de cima. |
| Visualização | **Isolar em Lote** | Tabela com as vistas 3D, o pavimento de cada uma e o pavimento isolado hoje. Isola ou restaura várias vistas de uma vez (um Ctrl+Z desfaz tudo). |
| Visualização | **Restaurar Vista** | Mostra de novo só o que o Isolar Pavimento ocultou (o que foi ocultado à mão continua oculto). |
| Visualização | **Relatório da Vista** | Gera uma planilha (CSV) com cada elemento visível na vista 3D ativa, o nível, as cotas, o pavimento calculado e a regra usada. Serve para entender por que algo continua visível. |
| Visualização | **Ocultar Vínculos** | Oculta na vista ativa todos os vínculos Revit e IFC. |
| Visualização | **Mostrar Vínculos** | Mostra na vista ativa todos os vínculos Revit e IFC ocultos. |
| Verificação | **Parâmetro** | Para cada parâmetro escolhido (padrão: PL-MATERIAL, PL-MATERIAL_02, PL-SETOR, PL-APARTAMENTO), cria a vista "3D-IFC-SEM &lt;parâmetro&gt;" só com os elementos em que ele está vazio, nas categorias marcadas em Configurações. |
| Detalhamento | **Camadas de Acabamento** | Tabela de ambientes: escolha os tipos de reboco, pintura e rodapé de cada um, e o Bohrer cria as camadas coladas nas paredes e pilares. |
| Documentação | **Cota de Nível** | Em planta, onde o revestimento está sobre o contrapiso: duas cotas de nível do Revit, uma sobre a outra, com NA (topo do revestimento) e NO (base do contrapiso). Os valores se atualizam com o modelo. |
| Bohrer | **Configurações** | Ajustes dos botões, gravados no modelo. Aba Parâmetro: matriz parâmetro × categoria com as categorias conferidas de cada parâmetro. |
| Bohrer | **Sobre** | Versão e atalhos para as pastas de logs e configurações. |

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
  vão para o pavimento logo abaixo desse nível.
- **Tolerância no topo** (padrão 10 cm, ajustável na janela): para contar como "entre os pavimentos", o elemento
  precisa terminar pelo menos essa distância abaixo do pavimento de cima.
- **Pisos, Vigas, Fundações e Telhados** seguem só o vínculo (a regra de posição não vale para eles).
- **Famílias aninhadas compartilhadas** (requadro de porta de elevador, cuba de bancada...) vão para o pavimento da
  família principal. No Revit elas são elementos à parte: ocultar a família principal não as oculta.
- Peças de outro elemento (painéis e montantes de cortina, lances e patamares de escada, corrimãos) somem e aparecem
  junto com o elemento principal.
- A ocultação é permanente ("Ocultar na vista"), então sai no IFC exportado com "somente elementos visíveis na vista".
  O que o Bohrer ocultou fica registrado dentro do .rvt, na própria vista.
- Elementos modelados depois de aplicar ficam visíveis: rode o Isolar Pavimento de novo antes de exportar.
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

A tabela lista os ambientes (Rooms) do modelo, com filtro por nível e busca. Em cada linha, escolha:

- **Reboco** e **Pintura**: tipos de parede básica com até 5 cm (os tipos do modelo);
- **Alt. reboco / Alt. pintura**: altura em cm a partir do topo do piso; vazio = acompanha a parede;
- **Até o forro**: a pintura para na face de baixo do forro, quando o ambiente tem forro;
- **Rodapé**: tipo de moldura de parede (Wall Sweep).

Clicar no título de uma coluna ordena a tabela por ela; o funil ao lado do título abre a lista de valores da coluna
para filtrar, como no Excel (o funil fica azul enquanto filtra; **Limpar filtro** volta a mostrar tudo). **Marcar**
marca só as linhas que aparecem.

Escolher um tipo marca a linha. **Copiar para as marcadas** repete as escolhas da linha selecionada (a última em que
você clicou fora da caixa de marcar) nas outras linhas marcadas; a dica do botão diz de qual linha e para quantas. As
escolhas ficam lembradas pelo nome do ambiente (SALA, DORM. 1...) para os outros pavimentos.

Como as camadas são criadas:

- Reboco colado na face da parede ou pilar, pintura colada no reboco e rodapé na base da pintura.
- Nascem no topo do piso do ambiente (contrapiso), mesmo que a parede desça até a laje.
- **Uma camada por face:** trechos em linha, na mesma face e com as mesmas alturas, viram uma parede só, mesmo passando
  por várias paredes. Portas e janelas são recortadas nela até a borda do alizar ou guarnição; só um vão da altura toda
  da camada a separa em duas. Faces com degrau de até 1 cm contam como a mesma face (a camada fica na que avança mais
  para dentro do ambiente).
- **Cantos:** as camadas do mesmo tipo se encontram a 90° (uma para na face da outra, sem vazio) e o rodapé dobra o
  canto junto. Onde a parede vizinha não tem aquela camada (drywall sem reboco), a camada vai até a face dela.
- **Rodapé:** contínuo ao longo da face e interrompido nas portas, na borda do alizar. O Bohrer liga "Cortado por
  inserções" no tipo de rodapé quando precisa (e avisa).
- **Viga:** parede que para embaixo de uma viga (paralela, até 5 cm do topo) não limita a camada: reboco e pintura
  seguem na frente da viga até o forro, ou até a laje se não houver forro.
- **Sanca ou fechamento na frente da face:** uma parede que não chega ao piso (sanca de drywall acima dos armários,
  por exemplo) não entra no contorno do ambiente. A camada não passa por dentro dela: para embaixo e segue na face
  dela.
- Paredes com "DRYWALL" no tipo (palavra ajustável em Configurações) recebem só pintura. Uma ponta de drywall de até
  15 cm em linha entre paredes rebocadas recebe reboco também, para a camada seguir contínua.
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
- **Linhas de separação de ambientes:** se o contorno é uma linha de separação desenhada sobre uma parede (no eixo ou
  dentro da espessura, até 2 cm fora da face), a camada vai na face da parede. Uma linha que passa por várias paredes
  é dividida, uma camada por parede; frestas de até 5 cm entre elas não viram buraco. Onde não há parede embaixo, não
  há camada, salvo a ponta de uma parede que chega na face (até 30 cm, com as faces dos dois lados alinhadas e uma
  parede ou pilar logo atrás): a camada passa reto por cima dela. Sem nada atrás é um vão e fica sem camada.
- **Camada contínua entre ambientes:** quando a parede segue de um ambiente para o outro e só uma linha de separação
  divide os dois, a camada (reboco com reboco, pintura com pintura) vira uma parede só, sem corte na linha. Ela fica com
  o tipo, a altura, o rodapé e os parâmetros do ambiente que tem a maior parte. Ao rodar de novo um desses ambientes, os
  vizinhos que dividem a camada com ele são refeitos junto, com as escolhas da tabela.
- Pedaços com menos de 1 cm (entre a porta e o canto, acima de uma porta quase no forro) não viram camada. Se o Revit
  não conseguir gerar um pedaço, ele fica de fora e o resultado avisa; o resto do ambiente é criado.

Cada ambiente é uma etapa: se um falhar, os outros seguem. Um Ctrl+Z desfaz tudo de uma vez. O log
(`%APPDATA%\Bohrer\logs`) diz, por ambiente, quantos trechos do contorno receberam camada e por que os outros não.

## Cota de Nível (Documentação)

Numa planta de piso: clique no piso e depois onde vai o texto. O Bohrer procura, no ponto clicado, o revestimento e o
contrapiso empilhados e coloca duas cotas de nível do Revit (com chamada), uma sobre a outra:

- **NA** no topo do piso de cima (revestimento) e **NO** na base do piso de baixo (contrapiso). São cotas nativas: os
  valores se atualizam quando o modelo muda.
- Os pisos são reconhecidos pelo nome do tipo: contrapiso tem "CONTRAPISO"; revestimento tem "REVESTIMENTO",
  "ACABAMENTO" ou "PISO" (e não é contrapiso). Os dois precisam estar encostados (folga de até 5 cm); o piso do
  pavimento de baixo não entra.
- Onde há um piso só (ou falta o revestimento ou o contrapiso), avisa e não cria nada.
- Usa o tipo de cota de nível padrão do modelo. Se o tipo não tiver indicador de topo e de base, o Bohrer escreve os
  prefixos "NA " e "NO ". O texto do NO fica logo abaixo do ombro da chamada, e o ombro cresce até caber o texto
  (medido na fonte do tipo), para a chamada não cortar as letras dos dois lados.
- Continue clicando em outros pisos; Esc termina.

Palavras, folga e prefixos ficam em `SpotElevation` no `settings.json`. A regra do empilhamento fica em
[`FloorStack.cs`](src/Bohrer.Core/Documentation/FloorStack.cs), com testes.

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
  Bohrer.Core/                 Regras puras, sem Revit (testáveis)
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
      Documentation/SpotElevation/   Cota de Nível
      General/                       Sobre e Configurações
tests/Bohrer.Core.Tests/       Testes da regra de pavimentos, dos nomes de vista, do recorte das camadas, da divisão das linhas
                               de separação, da matriz de categorias e do empilhamento de pisos da cota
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

- **Painel novo:** adicione o Id em `PanelIds` e uma linha em `RibbonLayout.Panels` (a ordem da lista é a ordem na aba).
- **Ícone novo:** adicione a chave em `IconKeys` e o desenho em `IconLibrary` (grade de 32×32). Rode
  `.\build.ps1 -SkipTests` e veja `assets\preview\icones.png` nos temas claro e escuro.

### Configurações e logs

- Configurações: `%AppData%\Bohrer\settings.json` (tolerâncias, categorias, parâmetros padrão, espessura máxima
  das camadas, palavras de drywall, as escolhas lembradas por ambiente e, em `SpotElevation`, as palavras dos tipos de
  piso, a folga e os prefixos da Cota de Nível).
- Mensagens: janela própria do Bohrer (`Shared/UI/MessageWindow`), com título, uma ou duas linhas e **Detalhes**
  recolhidos. Use `Dialogs.Success/Info/Warning/Error`, `Dialogs.Summary` (listas com ✓/⚠/✗) e `Dialogs.Confirm`.
- Configurações do modelo (matriz do Parâmetro): dentro do .rvt, num elemento de dados do Bohrer (Extensible Storage).
- Logs: `%AppData%\Bohrer\logs\bohrer-AAAA-MM-DD.log` (guardados por 30 dias).
