namespace Bohrer.Core.Help;

/// <summary>
/// Textos da janela de Ajuda: uma aba por botão do Bohrer, escrita para quem não conhece o plugin.
/// Quando a regra de um botão mudar, atualize aqui (e no README).
/// </summary>
public static class HelpCatalog
{
    public static IReadOnlyList<HelpTopic> Topics { get; } = new[]
    {
        new HelpTopic
        {
            Id = "inicio",
            Tab = "Início",
            Title = "Bem-vindo ao Bohrer",
            Icon = "logo-tile",
            Purpose = "O Bohrer é a aba de ferramentas do escritório no Revit. Esta janela explica cada botão: para que serve, "
                + "o que conferir antes de usar e as regras que ele segue.",
            IsOverview = true,
            Before = new[]
            {
                "Os níveis de cada pavimento marcados como **Pavimento da edificação** (propriedade *Building Story* do nível). "
                    + "Níveis de forro e auxiliares ficam desmarcados.",
                "Vistas 3D de trabalho com nome começando em **3D-IFC-** (o Criar Vistas já cria assim).",
                "Ambientes (*Rooms*) colocados e fechados, para as Camadas de Acabamento.",
                "Arquivo aberto para edição (não somente leitura), para gravar as Configurações.",
            },
            Rules = new[]
            {
                "Um **Ctrl+Z** desfaz tudo o que o botão fez, de uma vez.",
                "Botão cinza: a vista aberta não serve para ele (ex.: Isolar Pavimento só funciona em vista 3D).",
                "O que se ajusta em Configurações fica gravado no arquivo e vale para todos que o abrem.",
                "Ao terminar, o Bohrer mostra um resumo. Clique em **Detalhes** para ver o que ficou de fora e por quê; "
                    + "o registro completo fica na pasta de logs (botão Sobre).",
            },
        },

        new HelpTopic
        {
            Id = "criar-vistas",
            Tab = "Criar Vistas",
            Title = "Criar Vistas",
            Icon = "create-views",
            Panel = "Visualização",
            Where = "qualquer vista do projeto",
            Purpose = "Cria de uma vez várias vistas 3D, cada uma mostrando só os pavimentos e a opção de projeto que você escolher. "
                + "Ficam prontas para conferir ou exportar o IFC.",
            Before = new[]
            {
                "Níveis dos pavimentos marcados como **Pavimento da edificação** (*Building Story*): só eles aparecem na lista.",
                "Se o modelo tem *Design Options*, saiba qual opção cada vista deve mostrar.",
                "Se o escritório usa um modelo de vista 3D (*View Template*), deixe-o pronto no arquivo.",
            },
            Steps = new[]
            {
                "Clique em **Criar Vistas**.",
                "Clique em **+ Nova vista** e complete o nome, que já começa com \"3D-IFC-\" (ex.: 3D-IFC-PAV02).",
                "Marque os pavimentos que a vista deve mostrar.",
                "Em **Design Options**, escolha uma opção por conjunto.",
                "Se quiser, escolha o modelo de vista.",
                "Repita para as outras vistas. Embaixo, escolha a **Pasta no navegador** (vale para todas).",
                "Clique em **Criar**. A primeira vista abre sozinha.",
            },
            Rules = new[]
            {
                "O nome é usado exatamente como foi digitado. Ele fica vermelho e impede a criação se estiver vazio, repetido na lista, "
                    + "igual ao de uma vista 3D que já existe ou com caracteres que o Revit não aceita.",
                "Cada vista mostra só os elementos dos pavimentos marcados, pela mesma regra do **Isolar Pavimento**. "
                    + "Não usa caixa de corte e não mexe nos elementos.",
                "**Só Main Model** esconde as opções daquele conjunto. Escolher uma opção mostra o Main Model e essa opção.",
                "Se o modelo de vista controla as Design Options, vale o que está nele. O Bohrer confere e avisa quando a opção "
                    + "escolhida não aparece na vista.",
                "A pasta no navegador é o parâmetro *Etapas do Projeto* da vista; começa com o da vista aberta.",
                "Todas as vistas são criadas numa operação só: um Ctrl+Z desfaz todas.",
            },
            Warnings = new[]
            {
                "Para uma vista voltar a mostrar tudo, use **Restaurar Vista**.",
            },
        },

        new HelpTopic
        {
            Id = "isolar",
            Tab = "Isolar Pavimento",
            Title = "Isolar Pavimento",
            Icon = "isolate-storey",
            Panel = "Visualização (botão Isolar)",
            Where = "vista 3D",
            Purpose = "Na vista 3D aberta, deixa visível só o pavimento escolhido; o resto fica oculto. "
                + "É o passo antes de exportar o IFC de cada pavimento.",
            Before = new[]
            {
                "Abra a vista 3D do pavimento. O nome deve começar com \"3D-IFC-\"; com outro nome, o Bohrer pergunta antes de isolar.",
                "Níveis dos pavimentos marcados como **Pavimento da edificação**.",
                "Se a vista usa modelo de vista, ele não pode controlar os filtros; senão o filtro do Bohrer não entra (o resumo avisa).",
                "Os vínculos não mudam: se não quiser vê-los, use **Ocultar Vínculos**.",
            },
            Steps = new[]
            {
                "Clique em **Isolar** › **Isolar Pavimento**.",
                "Escolha o pavimento na lista.",
                "Confira a **Tolerância no topo** (padrão 10 cm).",
                "Confirme. Para desfazer depois, use **Restaurar Vista**.",
            },
            RulesIntro = "Cada elemento pertence a um único pavimento. O Bohrer decide nesta ordem:",
            RulesInOrder = new[]
            {
                "**Posição:** se o elemento cabe inteiro entre o pavimento e o de cima (terminando pelo menos 10 cm abaixo do de cima), "
                    + "ele é desse pavimento. Ex.: a cantoneira de forro presa ao nível de cima aparece no pavimento de baixo.",
                "**Vínculo:** se não cabe, vale o nível ao qual está vinculado. Ex.: a laje e as vigas do pavimento de cima; "
                    + "o pilar que atravessa vários pavimentos aparece só no da base.",
                "**Base:** sem nível vinculado, vale o pavimento onde está a base.",
            },
            Rules = new[]
            {
                "Pisos, vigas, fundações e telhados seguem só o nível vinculado.",
                "Níveis auxiliares contam como o pavimento de baixo: forro, e nível marcado até 10 cm acima de um pavimento "
                    + "(ex.: \"AUX-ESCADA\").",
                "Peças de um elemento (painéis de cortina, lances de escada, corrimãos) e famílias aninhadas seguem o elemento principal.",
                "Somando as vistas de todos os pavimentos dá o modelo inteiro, sem nada repetido nos IFCs.",
                "A vista ganha filtros \"Bohrer Isolar - …\": o que for modelado depois no nível de outro pavimento já nasce oculto.",
            },
            Warnings = new[]
            {
                "O filtro não alcança tubos, dutos, eletrodutos, eletrocalhas, pilares arquitetônicos, rodapés, painéis de cortina "
                    + "e famílias sem nível. Se algo assim foi modelado depois de isolar, rode o Isolar de novo antes de exportar.",
                "O que fica oculto usa \"Ocultar na vista\": exporte o IFC com \"somente elementos visíveis na vista\".",
            },
        },

        new HelpTopic
        {
            Id = "isolar-lote",
            Tab = "Isolar em Lote",
            Title = "Isolar em Lote",
            Icon = "isolate-batch",
            Panel = "Visualização (botão Isolar)",
            Where = "qualquer vista do projeto",
            Purpose = "Isola ou restaura várias vistas 3D de uma vez, cada uma com o seu pavimento.",
            Before = new[]
            {
                "As vistas 3D já existem (crie com **Criar Vistas**).",
                "Níveis dos pavimentos marcados como **Pavimento da edificação**.",
                "Os cuidados do Isolar Pavimento valem para cada vista.",
            },
            Steps = new[]
            {
                "Clique em **Isolar** › **Isolar em Lote**.",
                "Na coluna **Pavimento**, escolha o pavimento de cada vista, ou clique em **Sugerir por nome**.",
                "Marque as vistas que quer alterar.",
                "Clique em **Isolar marcadas** (ou **Restaurar marcadas**).",
            },
            Rules = new[]
            {
                "A lista mostra as vistas 3D que começam com \"3D-IFC-\". Desmarque **Mostrar só vistas 3D-IFC-** para ver todas.",
                "**Sugerir por nome** entende nomes como 3D-IFC-TÉRREO e 3D-IFC-PAV02 (→ 2º PAV. TIPO).",
                "A coluna **Isolada hoje** mostra o pavimento já aplicado em cada vista e quando.",
                "A regra do pavimento é a mesma do Isolar Pavimento, com a mesma **Tolerância no topo**.",
                "Todas as vistas mudam numa operação só: um Ctrl+Z desfaz todas.",
            },
            Warnings = new[]
            {
                "Vista com modelo de vista que controla os filtros: o filtro do Bohrer não entra nela (o resumo avisa).",
            },
        },

        new HelpTopic
        {
            Id = "restaurar",
            Tab = "Restaurar",
            Title = "Restaurar Vista",
            Icon = "restore-view",
            Panel = "Visualização",
            Where = "vista 3D",
            Purpose = "Desfaz o Isolar Pavimento na vista 3D aberta: mostra de novo o que o Bohrer ocultou.",
            Before = new[]
            {
                "Abra a vista 3D que foi isolada.",
            },
            Steps = new[]
            {
                "Clique em **Restaurar Vista**.",
            },
            Rules = new[]
            {
                "Volta a mostrar só o que o Bohrer ocultou e tira o filtro \"Bohrer Isolar\" da vista.",
                "O que você ocultou à mão continua oculto.",
                "As camadas de acabamento que o Bohrer ocultou nessa vista também voltam.",
            },
            Warnings = new[]
            {
                "Os vínculos não mudam: use **Mostrar Vínculos**.",
            },
        },

        new HelpTopic
        {
            Id = "relatorio",
            Tab = "Relatório",
            Title = "Relatório da Vista",
            Icon = "report",
            Panel = "Visualização",
            Where = "vista 3D",
            Purpose = "Gera uma planilha com cada elemento visível na vista 3D e o pavimento que o Bohrer calculou para ele. "
                + "Serve para entender por que algo continua aparecendo.",
            Before = new[]
            {
                "Abra a vista 3D que quer conferir (de preferência uma vista isolada).",
            },
            Steps = new[]
            {
                "Clique em **Relatório da Vista**.",
                "Abra a planilha no Excel (o Bohrer mostra onde ela foi gravada).",
            },
            Rules = new[]
            {
                "Uma linha por elemento visível: nível vinculado, cotas, pavimento calculado e a regra usada (posição, vínculo ou base).",
                "Coluna **Situação**: do pavimento isolado; de outro pavimento (o modelo mudou depois de isolar: rode o Isolar de novo); "
                    + "ou fora da análise (câmeras, elementos sem geometria).",
                "A planilha é um CSV separado por ponto e vírgula, gravado em `%AppData%\\Bohrer\\relatorios`.",
            },
            Warnings = new[]
            {
                "Não altera nada no modelo.",
            },
        },

        new HelpTopic
        {
            Id = "vinculos",
            Tab = "Vínculos",
            Title = "Ocultar e Mostrar Vínculos",
            Icon = "hide-links",
            Panel = "Visualização (botão Vínculos)",
            Where = "planta, corte, elevação ou 3D",
            Purpose = "Esconde ou mostra, na vista aberta, todos os modelos vinculados (Revit e IFC) de uma vez.",
            Before = new[]
            {
                "Abra a vista em que quer esconder ou mostrar os vínculos (não funciona em folha nem em tabela).",
            },
            Steps = new[]
            {
                "Clique em **Vínculos** › **Ocultar Vínculos** ou **Mostrar Vínculos**.",
            },
            Rules = new[]
            {
                "**Ocultar:** esconde todos os vínculos Revit e IFC que aparecem na vista.",
                "**Mostrar:** mostra todos, inclusive os escondidos à mão, e liga a categoria de vínculos (*RVT Links*) "
                    + "se estiver desligada.",
                "Vale só para a vista aberta; as outras vistas não mudam.",
            },
            Warnings = new[]
            {
                "O Isolar Pavimento não mexe nos vínculos: use estes botões antes de exportar.",
            },
        },

        new HelpTopic
        {
            Id = "parametro",
            Tab = "Parâmetro",
            Title = "Parâmetro",
            Icon = "parameter-check",
            Panel = "Verificação",
            Where = "vista 3D",
            Purpose = "Mostra o que falta preencher: cria uma vista 3D por parâmetro, só com os elementos em que ele está vazio.",
            Before = new[]
            {
                "Abra uma vista 3D: ela é copiada para criar as vistas novas.",
                "Em **Configurações › Parâmetro**, confira em quais categorias cada parâmetro deve ser conferido.",
                "O parâmetro precisa ser de projeto ou compartilhado e estar vinculado às categorias.",
            },
            Steps = new[]
            {
                "Clique em **Parâmetro**.",
                "Marque os parâmetros (padrão: PL-MATERIAL, PL-MATERIAL_02, PL-SETOR, PL-APARTAMENTO).",
                "Confirme. O resumo mostra quantos elementos estão sem valor em cada vista.",
            },
            Rules = new[]
            {
                "Cria a vista **3D-IFC-SEM <parâmetro>** na pasta \"13 - COMPATIBILIZAÇÃO\". Se ela já existe, é atualizada.",
                "Mostra só as categorias marcadas para o parâmetro em Configurações e esconde os vínculos.",
                "A vista tem o filtro \"Bohrer - <parâmetro> preenchido\": ao preencher o parâmetro, o elemento some dela sozinho.",
                "Vazio e nunca preenchido contam como \"sem valor\".",
                "Ambientes (*Rooms*) não aparecem em 3D: o resumo conta os ambientes sem valor no modelo todo. "
                    + "Um parâmetro marcado só em Rooms não ganha vista.",
                "A última seleção fica lembrada.",
            },
            Warnings = new[]
            {
                "Categoria marcada em que o parâmetro não existe (célula cinza em Configurações): todos os elementos dela contam "
                    + "como vazios. Serve para achar onde o parâmetro ainda precisa ser vinculado.",
            },
        },

        new HelpTopic
        {
            Id = "camadas",
            Tab = "Camadas",
            Title = "Camadas de Acabamento",
            Icon = "finish-layers",
            Panel = "Detalhamento",
            Where = "qualquer vista (melhor a 3D isolada ou a planta do pavimento)",
            Purpose = "Cria o reboco, a pintura e o rodapé de cada ambiente, colados nas paredes e pilares, a partir de uma tabela "
                + "de ambientes.",
            Before = new[]
            {
                "Ambientes (*Rooms*) colocados e fechados em cada pavimento.",
                "Tipos de parede para reboco e pintura (paredes básicas de até 5 cm, ex.: \"REBOCO - 1.5cm\", "
                    + "\"PINTURA COR BRANCO - 0.5cm\") e um tipo de moldura de parede (*Wall Sweep*) para o rodapé.",
                "Abra a vista 3D isolada ou a planta do pavimento: paredes e pilares escondidos nessa vista não recebem camada. "
                    + "Numa folha ou tabela, valem todas as paredes.",
                "Com *Design Options*: ative no Revit a opção em que as camadas devem nascer.",
                "Em **Configurações › Camadas**, confira o padrão e o que cada tipo de parede recebe (ex.: drywall sem reboco).",
            },
            Steps = new[]
            {
                "Clique em **Camadas de Acabamento**.",
                "Filtre por **Pavimento** (e **Opção**, se houver).",
                "Em cada ambiente, escolha Reboco, Pintura e Rodapé; escolher um tipo já marca a linha. Para vários de uma vez, "
                    + "marque-os e use **Aplicar padrão** ou **Copiar para as marcadas**.",
                "Alturas: vazio acompanha a parede. **Até o forro** faz a pintura parar no forro.",
                "Clique em **Criar camadas** e leia o resumo.",
            },
            RuleGroups = new[]
            {
                new HelpGroup("Onde as camadas nascem", new[]
                {
                    "Reboco colado na face da parede ou pilar, pintura sobre o reboco e rodapé na base da pintura.",
                    "Começam no topo do piso do ambiente (contrapiso), mesmo que a parede desça até a laje.",
                    "Uma camada por face: trechos em linha viram uma parede só. Portas e janelas são recortadas até o alizar; "
                        + "o rodapé para nas portas.",
                    "Nos cantos, as camadas se encontram a 90° e o rodapé dobra junto.",
                    "Parede que termina embaixo de uma viga: reboco e pintura sobem na frente da viga até o forro (ou a laje).",
                    "Sanca ou fechamento que não chega ao piso: a camada para embaixo dele.",
                }),
                new HelpGroup("O que conta como parede", new[]
                {
                    "O que cada tipo recebe vem de Configurações (padrão: drywall só pintura e rodapé).",
                    "Tipo fino que tem versão mais grossa com o mesmo nome (ENCHIMENTO 2 e 10 cm, DRYWALL 2.5 e 9.5 cm) é parede "
                        + "e recebe pintura.",
                    "Linha de separação de ambientes sobre uma parede: a camada vai na face da parede. Onde não há parede embaixo, "
                        + "é vão e fica sem camada.",
                    "Entre dois ambientes separados só por uma linha, a camada segue contínua, numa parede só.",
                }),
                new HelpGroup("Tabela e repetição", new[]
                {
                    "Ambientes de nível auxiliar (ex.: escada no \"AUX-ESCADA\") aparecem no pavimento de baixo.",
                    "Rodar de novo substitui só as camadas do Bohrer. **Remover camadas** apaga as dos ambientes marcados.",
                    "As camadas são paredes (exportam como IfcWall), não delimitam ambientes e recebem PL-SETOR, PL-APARTAMENTO "
                        + "e PL-AMBIENTE do ambiente.",
                    "As escolhas ficam lembradas pelo nome do ambiente (SALA, DORM. 1…) para os outros pavimentos.",
                }),
            },
            Warnings = new[]
            {
                "Ambiente que já tem acabamento feito à mão fica de fora: veja a coluna **Situação**.",
                "Ambiente de outra Design Option fica de fora: ative a opção e rode de novo. Camadas de uma opção secundária só "
                    + "aparecem na vista com essa opção escolhida no V/G.",
                "Pedaços com menos de 1 cm não viram camada. O log diz, por ambiente, o que ficou sem camada e por quê.",
            },
        },

        new HelpTopic
        {
            Id = "tabicas",
            Tab = "Tabicas e Cantoneiras",
            Title = "Tabicas e Cantoneiras",
            Icon = "ceiling-trims",
            Panel = "Detalhamento",
            Where = "qualquer vista do projeto",
            Purpose = "Cria a tabica ou a cantoneira nas bordas dos forros, a partir de uma tabela de forros: em cada forro você "
                + "escolhe tabica, cantoneira ou nada.",
            Before = new[]
            {
                "Forros (*Ceilings*) modelados, com a face de cima plana.",
                "As famílias de perfil (*Profile*) da tabica e da cantoneira carregadas no modelo.",
                "Em **Configurações › Tabicas e Cantoneiras**: nome, perfil, subperfil, material e deslocamentos de cada peça.",
                "Desníveis com sanca: a sanca como Modelo Genérico com \"SANCA\" no nome (ou a palavra das Configurações).",
                "Com *Design Options*: ative no Revit a opção em que as peças devem nascer.",
                "Apague as tabicas e cantoneiras feitas à mão dos forros que o Bohrer vai fazer (a coluna **Situação** mostra quais têm).",
            },
            Steps = new[]
            {
                "Clique em **Tabicas e Cantoneiras**.",
                "Filtre por **Pavimento** e **Opção** (com *Design Options*) ou busque o ambiente.",
                "Em cada forro, escolha **Tabica**, **Cantoneira** ou **Nenhum** na coluna Acabamento; escolher já marca a linha. "
                    + "Para vários de uma vez, marque-os e use os botões **Tabica**, **Cantoneira** ou **Nenhum**.",
                "Clique em **Criar peças** e leia o resumo.",
            },
            RuleGroups = new[]
            {
                new HelpGroup("Onde as peças nascem", new[]
                {
                    "Na aresta de cima do forro, com o perfil posicionado como no Sweep feito à mão (deslocamentos das Configurações).",
                    "Nos trechos da borda encostados em parede, pilar ou sanca (até 3 cm de folga). Pilar modelado como parede também vale.",
                    "Borda sem nada encostado (desnível sem a sanca no modelo): também recebe peça, a não ser que essa opção esteja "
                        + "desligada nas Configurações.",
                    "Onde o forro encosta em outro forro na mesma altura, não há peça.",
                    "Nos desníveis, o forro de baixo e o de cima recebem peça, cada um na sua aresta.",
                    "Uma peça por trecho reto, de canto a canto. Nos cantos as duas peças se encontram em meia-esquadria (45° num "
                        + "canto reto, a bissetriz nos outros), tanto no canto do forro quanto na quina de parede ou pilar.",
                }),
                new HelpGroup("As peças", new[]
                {
                    "Cada peça é um Modelo Genérico baseado em linha (família que o Bohrer monta com o perfil) e exporta como "
                        + "IfcCovering (MOLDING). O tipo leva o nome do subperfil e o material das Configurações.",
                    "As peças ficam soltas, fora dos grupos, e recebem PL-SETOR, PL-APARTAMENTO e PL-AMBIENTE do forro "
                        + "(ou do ambiente embaixo dele).",
                    "Rodar de novo substitui só as peças do Bohrer do forro. **Nenhum** apaga as peças do Bohrer do forro.",
                    "A coluna **Situação** avisa quando o forro mudou depois das peças: marque-o e crie de novo.",
                    "O acabamento escolhido fica lembrado pelo tipo de forro, para os forros que ainda não têm peça.",
                }),
            },
            Warnings = new[]
            {
                "O Bohrer não apaga tabicas e cantoneiras feitas à mão: se o forro tiver uma, ficam as duas.",
                "Forro de outra Design Option fica só para consulta: ative a opção na barra de status e abra a janela de novo. "
                    + "O filtro **Opção** mostra os forros de uma opção (com os do Main Model).",
                "Forro inclinado (sem face de cima plana) fica de fora.",
                "Peças de grupos repetidos: cada cópia do grupo tem o seu forro, e cada forro recebe as suas peças.",
            },
        },

        new HelpTopic
        {
            Id = "cota",
            Tab = "Cota de Nível",
            Title = "Cota de Nível",
            Icon = "spot-elevation",
            Panel = "Documentação",
            Where = "planta de piso",
            Purpose = "Coloca a cota dupla NA/NO (topo do revestimento e base do contrapiso) usando a cota de nível do próprio Revit.",
            Before = new[]
            {
                "Abra uma planta de piso.",
                "Revestimento e contrapiso modelados como dois pisos, um em cima do outro, encostados (folga de até 5 cm).",
                "Nomes dos tipos de piso reconhecíveis: o contrapiso tem \"CONTRAPISO\"; o revestimento tem \"REVESTIMENTO\", "
                    + "\"ACABAMENTO\" ou \"PISO\" (ajuste em **Configurações › Cota de nível**).",
                "Escolha o tipo de cota em *Properties* antes de clicar.",
            },
            Steps = new[]
            {
                "Clique em **Cota de Nível**.",
                "Para cada cota: clique no piso, depois no cotovelo da chamada e no fim do ombro.",
                "Coloque quantas quiser.",
                "Aperte **Esc** para terminar: o Bohrer troca cada cota pela dupla NA/NO.",
            },
            Rules = new[]
            {
                "**NA** = topo do piso de cima (revestimento). **NO** = base do piso de baixo (contrapiso).",
                "São cotas do Revit: os valores se atualizam quando o modelo muda.",
                "Se o tipo de cota não tem indicador de topo e de base, o Bohrer escreve \"NA \" e \"NO \" na frente.",
                "O ombro vai até o terceiro clique, mas nunca fica menor que o texto.",
                "A troca acontece ao terminar (Esc), não a cada clique.",
            },
            Warnings = new[]
            {
                "Cota num piso só, num móvel, numa parede ou num vínculo é retirada; o motivo de cada uma aparece em **Detalhes**.",
                "Com móveis em cima do piso, passe o mouse onde a dica do Revit diz \"Floors\" antes de clicar.",
                "A cota de nível usada sem o botão do Bohrer continua simples.",
            },
        },

        new HelpTopic
        {
            Id = "configuracoes",
            Tab = "Configurações",
            Title = "Configurações",
            Icon = "settings",
            Panel = "Bohrer",
            Where = "qualquer vista do projeto",
            Purpose = "Ajusta como os botões trabalham neste arquivo.",
            Before = new[]
            {
                "Arquivo aberto para edição (em somente leitura nada é gravado; a janela avisa).",
                "Combine com a equipe: o que for salvo vale para todos que abrem o arquivo.",
            },
            Steps = new[]
            {
                "Clique em **Configurações**.",
                "Escolha a aba e ajuste.",
                "Clique em **Salvar**.",
            },
            Rules = new[]
            {
                "**Aba Parâmetro:** matriz de parâmetros × categorias. Marque onde cada parâmetro é conferido. "
                    + "Célula cinza: a categoria não tem o parâmetro.",
                "**Aba Camadas:** o padrão de reboco, pintura e rodapé do botão Aplicar padrão (com **Parede inteira** e "
                    + "**Até o forro**) e o que cada tipo de parede recebe. Por padrão vem tudo marcado, menos o reboco nos drywalls.",
                "**Aba Cota de nível:** as palavras que reconhecem o contrapiso e o revestimento e a folga entre eles. A lista mostra, "
                    + "enquanto você digita, como cada tipo é reconhecido.",
                "**Aba Tabicas e Cantoneiras:** nome, perfil, subperfil, material, subcategoria e deslocamentos da tabica e da cantoneira; as "
                    + "palavras que reconhecem as sancas, se a borda sem parede recebe peça e os parâmetros copiados para as peças.",
                "Fica gravado dentro do .rvt. Salvar é uma operação: um Ctrl+Z desfaz.",
            },
        },

        new HelpTopic
        {
            Id = "sobre",
            Tab = "Sobre",
            Title = "Sobre",
            Icon = "logo",
            Panel = "Bohrer",
            Where = "sempre",
            Purpose = "Mostra a versão do Bohrer e abre as pastas de logs e de configurações.",
            Steps = new[]
            {
                "Clique em **Sobre**.",
                "Use os atalhos para abrir a pasta de logs ou de configurações.",
            },
            Rules = new[]
            {
                "Não altera o modelo.",
                "Os logs ficam em `%AppData%\\Bohrer\\logs`, um arquivo por dia, guardados por 30 dias.",
            },
            Warnings = new[]
            {
                "Ao pedir ajuda, envie o log do dia: ele conta, passo a passo, o que cada botão fez.",
            },
        },
    };
}
