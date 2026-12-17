# PRD — Tabicas e Cantoneiras de Forro (Bohrer)

**Versão 2 — 16/12/2026.** Revisão do PRD "Automatic Ceiling Trims" com base nos dois vídeos de referência
e nas decisões tomadas na análise.

---

## 1. Objetivo

Criar automaticamente as tabicas e cantoneiras dos forros de gesso, que hoje são modeladas à mão.

O usuário só informa **quais forros recebem tabica e quais recebem cantoneira**. O Bohrer encontra os trechos,
cria as peças, preenche os parâmetros e mostra os quantitativos.

## 2. Como é feito hoje (vídeos de referência)

- **Criação:** Model In-Place na categoria Forros, com o nome "TABICA P/ FORRO DE GESSO - 1.1" ou
  "CANTONEIRA P/ FORRO DE GESSO - 1.1".
- **Caminho:** Sweep › Pick 3D Edges, clicando uma a uma as arestas do forro "Forro de Gesso Estruturado"
  onde ele encosta na parede ou na sanca (família de Modelo Genérico "PL-SANCA SIMPLES").
- **Perfis e deslocamentos:**

  | | Perfil | Desl. horizontal | Desl. vertical |
  |---|---|---|---|
  | Tabica | PL-TABICA FORRO DE GESSO : 011.0401 - Tabica Metálica Sem Retorno SR 40 x 48 x 3000 - cor branca | 2,20 | −5,00 |
  | Cantoneira | PL-CANTONEIRA FORRO DE GESSO : 011.0270 - Cantoneira 25 x 30 x 3000mm | 0,00 | −5,00 |

- **Material e subcategoria:** material "CHAPA DE AÇO GALVANIZADO COM PINTURA BRANCA" e subcategoria
  "CANTONEIRA/ TABICA".
- **Parâmetros:** PL-APARTAMENTO e PL-SETOR preenchidos à mão. A peça não tem comprimento.
- **Grupos:** os forros costumam estar em grupos de modelo dos apartamentos. O In-Place fica fora do grupo.

**Problemas:**
- dezenas de cliques por ambiente;
- nenhum quantitativo;
- no IFC a peça sai como forro, porque está na categoria Forros.

## 3. Escopo

**Dentro:**
- forros do próprio modelo, inclusive os que estão dentro de grupos;
- junção do forro com parede, pilar e sanca;
- tabica ou cantoneira, escolhida por forro;
- configurações gravadas no modelo;
- relatório com quantitativos;
- Revit 2025 e 2026.

**Fora desta versão:**
- forros, paredes e pilares de arquivos vinculados;
- prévia colorida com exclusão de trechos antes de criar;
- peças curvas de verdade (bordas curvas viram trechos retos, RN-07);
- forros inclinados (o relatório avisa);
- peças dentro de grupos (RN-08);
- divisão das peças em barras de 3 m no modelo (as barras aparecem só no relatório).

## 4. Fluxo do usuário

### 4.1 Configurações (uma vez por modelo)

Uma seção nova, **Tabicas e cantoneiras**, na janela Configurações. Os campos estão no item 7.

### 4.2 Botão Tabicas (painel Detalhamento)

1. O usuário clica no botão.
   - Se houver forros selecionados, a tabela mostra só eles.
   - Senão, mostra todos os forros do modelo, com filtro por coluna (como nas Camadas).
2. A tabela tem uma linha por forro:

   | Coluna | Conteúdo |
   |---|---|
   | Pavimento | Pavimento do forro (mesma regra do Isolar) |
   | Ambiente | Ambiente embaixo do forro |
   | Tipo | Tipo do forro |
   | Altura | Altura do forro em relação ao nível |
   | Situação | Sem peças / Com peças do Bohrer / Desatualizado (o forro mudou depois das peças) |
   | **Acabamento** | **Tabica, Cantoneira ou Nenhum** |

   - **Valor inicial do Acabamento:** o das peças que já existem. Se não houver peças, a última escolha para
     aquele tipo de forro. Se não houver nenhuma das duas, Nenhum.
   - Dá para selecionar várias linhas e aplicar o mesmo acabamento a todas.
3. **Criar:** o Bohrer cria as peças e mostra um resumo, com o botão Detalhes para o relatório.
4. **Ctrl+Z** desfaz a execução inteira de uma vez.

### 4.3 Rodar de novo

- Forro marcado Tabica ou Cantoneira: as peças do Bohrer daquele forro são apagadas e refeitas.
- Forro marcado Nenhum que já tinha peças do Bohrer: as peças são apagadas.
- Peças feitas à mão, como o In-Place de hoje, nunca são tocadas.

## 5. Regras de negócio

- **RN-01 — Um acabamento por forro:** Tabica, Cantoneira ou Nenhum. Nunca os dois no mesmo forro.
- **RN-02 — Onde entra peça:** em cada trecho da borda do forro que encosta em:
  - **parede**, de qualquer tipo, incluindo as camadas de acabamento criadas pelo Bohrer;
  - **pilar**: Pilares, Pilares estruturais ou parede usada como pilar;
  - **sanca**: família de Modelo Genérico cujo nome contém um dos textos da lista "Sancas" das Configurações.
    O padrão é "SANCA".

  "Encosta" quer dizer que a face vertical do elemento passa pela borda do forro, com folga de até 2 cm, na
  altura do forro. A regra vale para o contorno externo e para os furos do forro, como um pilar no meio do
  ambiente.
- **RN-03 — Sem peça:** a borda que não encosta em nada não recebe peça. Exemplos: borda livre, encontro de dois
  forros no mesmo nível e vão de passagem até o forro.
- **RN-04 — Desnível com sanca:** os desníveis entre forros são sempre feitos com a família de sanca. Os dois
  forros recebem peça onde encontram a sanca, o de baixo e o de cima, com o perfil e os deslocamentos do
  acabamento de cada um.
- **RN-05 — Trechos:**
  - a peça começa e termina onde o elemento encostado começa e termina;
  - trechos vizinhos e alinhados, mesmo de paredes diferentes, viram uma peça só;
  - pedaços de até 2 cm, como uma fresta entre duas paredes, juntam-se ao vizinho. É a mesma lógica das Camadas.
- **RN-06 — Cantos:**
  - onde dois trechos se encontram, as duas peças são cortadas na bissetriz: 45° num canto reto, tanto nos cantos
    internos quanto nos externos;
  - ponta sem vizinho: corte reto.
- **RN-07 — Bordas curvas:** viram trechos retos, com desvio máximo de 3 mm em relação à curva.
- **RN-08 — Grupos:** forros dentro de grupos recebem peças soltas, fora do grupo. O grupo não é alterado.
  - A API do Revit não permite editar um grupo nem adicionar elementos a ele.
  - Se o apartamento for movido, alterado ou copiado, rodar de novo refaz as peças daquele forro.
- **RN-09 — Design Options:** aparecem os forros do modelo principal e da opção ativa. As peças nascem na opção
  ativa, como nas Camadas.
- **RN-10 — Parâmetros:**
  - os parâmetros da lista das Configurações são copiados do forro para a peça;
  - se o forro não tiver valor, a cópia vem do ambiente embaixo dele;
  - se o parâmetro tiver "AMBIENTE" no nome e continuar sem valor, vale o nome do ambiente;
  - os parâmetros precisam estar ligados à categoria Modelo Genérico; se não estiverem, o relatório avisa.
- **RN-11 — Peças à mão:** peças feitas à mão nunca são alteradas nem apagadas.
- **RN-12 — Forro intocado:** o forro não é alterado.
- **RN-13 — Desfazer:** uma execução se desfaz com um Ctrl+Z.

## 6. Como as peças são feitas

- **Tipo de família:** família baseada em linha, da categoria Modelo Genérico. Família carregável não pode ser
  da categoria Forros; só o In-Place pode, e ele não é criado pela API. O DirectShape foi descartado por causa da
  exportação IFC.
- **Família-base:** o Bohrer leva uma família-base com uma varredura que segue a linha e tem os cortes das pontas
  controlados por ângulo.
- **Montagem:** na primeira execução, ou quando a configuração muda, o Bohrer monta a família:
  1. carrega nela o perfil escolhido, tirado do próprio modelo;
  2. aplica os deslocamentos, o ângulo, o "invertido", o material e a subcategoria;
  3. carrega a família no projeto com o Nome configurado.

  São **duas famílias no projeto**, Tabica e Cantoneira, e não uma por peça.
- **Tipo:** recebe o nome do subperfil (ex.: "011.0401 - Tabica Metálica Sem Retorno..."). Assim o código do
  produto aparece nas tabelas.
- **Peça:** cada peça é uma instância.
  - A linha fica sobre a aresta do forro, a mesma que se clica hoje. Por isso os deslocamentos usados hoje
    continuam valendo.
  - A peça é orientada para o perfil ficar sempre do lado de dentro do forro.
  - Parâmetros: Comprimento (nativo da família), Ângulo inicial e Ângulo final.
- **Mudança na configuração:** a família é atualizada, e todas as peças acompanham sem precisar refazer.
- **Edição à mão:** a peça pode ser editada à mão (esticar, apagar). Ao rodar de novo, o Bohrer a refaz.
- **IFC:** "Export to IFC As" = IfcCovering, a mesma classe dos forros. O tipo predefinido é configurável, com
  MOLDING (moldura) como padrão.
- **Rastreabilidade:** cada peça guarda, em Extensible Storage (como nas Camadas):
  - o UniqueId do forro de origem;
  - o acabamento;
  - uma marca do contorno e da altura do forro, para indicar "Desatualizado" quando o forro muda.

## 7. Configurações

Ficam gravadas no modelo e valem para todos que abrem o arquivo. Os deslocamentos estão nas unidades do projeto.

**Por acabamento:**

| Campo | Tabica (padrão) | Cantoneira (padrão) |
|---|---|---|
| Nome (da família) | TABICA P/ FORRO DE GESSO | CANTONEIRA P/ FORRO DE GESSO |
| Perfil (família de perfil do modelo) | PL-TABICA FORRO DE GESSO | PL-CANTONEIRA FORRO DE GESSO |
| Subperfil (tipo do perfil) | 011.0401 - Tabica Metálica Sem Retorno SR 40 x 48 x 3000 - cor branca | 011.0270 - Cantoneira 25 x 30 x 3000mm |
| Material | CHAPA DE AÇO GALVANIZADO COM PINTURA BRANCA | CHAPA DE AÇO GALVANIZADO COM PINTURA BRANCA |
| Subcategoria | CANTONEIRA/ TABICA | CANTONEIRA/ TABICA |
| Deslocamento horizontal | 2,20 | 0,00 |
| Deslocamento vertical | −5,00 | −5,00 |
| Ângulo | 0° | 0° |
| Perfil invertido | Não | Não |
| Tipo IFC predefinido | MOLDING | MOLDING |
| Comprimento da barra (relatório) | 300 cm | 300 cm |

**Gerais:**

| Campo | Padrão |
|---|---|
| Sancas (texto no nome da família de Modelo Genérico) | SANCA |
| Parâmetros copiados | PL-SETOR, PL-APARTAMENTO, PL-AMBIENTE |

Se o perfil ou o material configurado não existir no modelo, o campo mostra "não encontrado", e o botão Criar
pede para escolher outro.

## 8. Relatório

Salvo em `%AppData%\Bohrer\relatorios`, como os outros relatórios do Bohrer.

- **Resumo:** forros processados, peças criadas por acabamento, metros totais e número de barras.
- **Por pavimento e ambiente:** metros de tabica e de cantoneira.
- **Avisos:**
  - forro marcado sem nenhum trecho encostado;
  - forro inclinado (ignorado);
  - parâmetro não ligado a Modelo Genérico;
  - perfil que não pôde ser lido.

## 9. Desempenho e segurança

- 100 forros em até 60 s.
- Uma transação agrupada por execução: um Ctrl+Z desfaz tudo.
- Erro num forro não interrompe os outros; o problema vai para o relatório.

## 10. Ajuda e documentação

- Uma aba nova na janela Ajuda, no padrão das outras: para que serve, antes de usar, passo a passo, regras e
  atenção.
- Uma linha no README.

## 11. Decisões tomadas

| # | Pergunta | Decisão |
|---|---|---|
| D-1 | Um forro pode ter tabica e cantoneira? | Não: sempre um ou outro |
| D-2 | Onde entra peça? | Sempre em contato com parede, pilar ou sanca |
| D-3 | Desníveis | Sempre com sanca; os forros de baixo e de cima recebem peça |
| D-4 | Pilar | Conta como parede |
| D-5 | Grupos | Peças soltas, fora do grupo |
| D-6 | Categoria | Modelo Genérico (família carregável não pode ser Forros) |
| D-7 | DirectShape | Descartado por causa do IFC |
| D-8 | Nome e painel do botão | "Tabicas", painel Detalhamento |

## 12. Etapas

1. **Prova de conceito**, numa cópia de um modelo real:
   - família-base;
   - leitura do perfil do modelo;
   - cantos a 45°;
   - calibração dos deslocamentos, comparando com uma peça feita à mão.

   Critério: a peça gerada coincide com a manual em posição (±1 mm) e em forma.
2. **Motor de trechos**, no Bohrer.Core, com testes automáticos: borda do forro × paredes, pilares e sancas,
   resultando em trechos e cantos. Reaproveita a divisão de linhas das Camadas (LineCover).
3. **Configurações, tela, criação e rastreabilidade.**
4. **Fechamento:** relatório, aba da Ajuda, README, testes em modelos reais (Revit 2025 e 2026) e instaladores.

## 13. Critérios de aceite

- Forro retangular entre quatro paredes: quatro peças, cantos a 45° e comprimento total igual ao perímetro do
  forro.
- A peça gerada coincide com a feita à mão (±1 mm).
- Rodar de novo sem mudanças não duplica nada.
- Um Ctrl+Z desfaz a execução inteira.
- Mudar um deslocamento nas Configurações move todas as peças.
- No IFC exportado, as peças saem como IfcCovering MOLDING, com comprimento e parâmetros PL-.
- 100 forros em até 60 s.

## 14. Casos de teste

1. Forro retangular com quatro paredes.
2. Forro em L (canto interno).
3. Parede que termina no meio da borda do forro.
4. Vão de passagem até o forro, entre dois forros.
5. Dois forros no mesmo nível encostados (sem peça na junção).
6. Pilar no canto e pilar no meio da parede.
7. Pilar dentro do forro (furo).
8. Desnível com sanca.
9. Borda curva.
10. Forro dentro de grupo, com duas cópias do grupo, uma delas espelhada.
11. Forro em Design Option.
12. Rodar de novo sem mudanças (nada duplica). Depois, mover o grupo e rodar de novo (refaz as peças).
13. Trocar Tabica por Cantoneira. Depois, marcar Nenhum (apaga as peças).
14. Forro que já tem uma peça In-Place feita à mão (não é tocada).
15. Parâmetros PL- não ligados a Modelo Genérico (aviso).
16. Perfil configurado que foi apagado do modelo.
17. Mudar um deslocamento nas Configurações (todas as peças acompanham).
18. Exportar IFC.
19. Paredes com camadas de acabamento do Bohrer até o forro.
20. Forro inclinado (ignorado, com aviso).

## 15. O que mudou em relação ao PRD original

| PRD original | Esta versão |
|---|---|
| Uma operação por acabamento | Uma tabela por forro; tabica e cantoneira na mesma execução |
| Perfil e deslocamentos escolhidos a cada operação | Ficam nas Configurações do modelo |
| Três estratégias de geração para avaliar | Família baseada em linha |
| Análise genérica de faces e arestas | Borda do forro × parede, pilar e sanca |
| Prévia colorida antes de criar | Resumo + Ctrl+Z (a prévia fica para depois) |
| Categoria Forros | Modelo Genérico, exportado como IfcCovering |
| Opção "Considerar contornos internos" | Automático, pela regra RN-02 |
| Grupos não tratados | Peças soltas, fora do grupo |
| DirectShape como opção | Descartado por causa do IFC |

## 16. Implementação e testes (16/12/2026)

O botão **Tabicas** (painel Detalhamento) e a aba **Configurações › Tabicas** foram implementados como descrito acima,
com estas decisões tomadas durante os testes:

- **Borda livre** (sem parede, pilar ou sanca): recebe peça por padrão (opção nas Configurações). Cobre os desníveis
  em que a sanca não está modelada. Onde o forro encosta em outro forro na mesma altura, nunca há peça.
- **Folga de contato**: 3 cm entre a borda do forro e a face do fechamento.
- **Design Options**: o Revit cria os elementos na opção ativa, então só os forros da opção ativa (ou do modelo
  principal, com ele ativo) são feitos; os outros aparecem na tabela para consulta.
- **Família**: Modelo Genérico baseado em linha, montada a partir do perfil; mudar perfil ou deslocamentos refaz a
  família e todas as peças acompanham.

Teste num modelo real com 231 forros, todos com cantoneira feita à mão (In-Place), comparando a cada 5 cm da borda
onde há peça à mão e onde há peça do Bohrer:

| | Comprimento |
|---|---|
| Iguais (peça à mão e do Bohrer no mesmo lugar) | 3.146 m |
| Só à mão | 38 m |
| Só do Bohrer | 13 m |

- A diferença "só à mão" é quase toda o encontro de dois forros na mesma altura sem parede (ex.: cozinha × área de
  serviço, ~0,8 m por apartamento): a pessoa pôs cantoneira, o Bohrer não (RN de "forro com forro na mesma altura").
- A diferença "só do Bohrer" são trechos encostados em parede sem peça à mão e bordas livres de forros de opção
  secundária sem forro vizinho naquela opção.
- Pela tela real, num pavimento (29 forros): 178 peças, 278 m, idênticas às peças à mão. Seção da cantoneira igual à
  manual (2,5 × 3 cm, mesma posição). Material, subcategoria, IfcCovering/MOLDING e PL-SETOR/PL-APARTAMENTO/PL-AMBIENTE
  conferidos. Repetir substitui, Nenhum apaga, Ctrl+Z desfaz tudo, mudar o deslocamento move todas as peças.
- Tempo: ~5 s para 60 a 90 forros (a família já carregada).
- A tabica não pôde ser comparada com peças à mão (o modelo testado não tem); a posição segue os números do vídeo.

## 17. Segunda rodada (17/12/2026)

Pedidos da revisão e o que foi feito:

- **Encontros em meia-esquadria (45°).** Antes as peças só se encostavam no canto (topo com topo), deixando sobra ou
  falta. Agora cada ponta é cortada na bissetriz do canto: 45° num canto reto, de dentro ou de fora (quina de parede ou
  pilar). A família tem dois parâmetros de instância, *Ângulo início* e *Ângulo fim*, e cada ponta tem um vazio que
  segue o ângulo, então a peça continua uma família comum (sem DirectShape). O corte vai até 60°; uma ponta sem peça
  do outro lado (abertura, sanca, trecho sem parede) fica reta.
- **Filtro de Design Option** na janela, igual ao de Camadas de Acabamento: *Todas as opções*, *Main Model* ou uma
  opção (que mostra também o Main Model). Embaixo, a janela diz em qual opção as peças serão criadas (a ativa no Revit).
- **Nome:** botão, aba das Configurações, Ajuda e mensagens passam a se chamar *Tabicas e Cantoneiras*.
- **Ícone:** a peça virou um L (perna de pé na parede, perna de baixo sob o forro), nas cores azul e branco de antes.
- **Ambiente da peça:** o ambiente embaixo do forro agora é procurado na opção do forro (ou no Main Model). Antes o
  Revit só olhava a opção ativa, e forros de outra opção ficavam sem ambiente na tabela e sem PL-AMBIENTE nas peças.

Validação no modelo de teste:

| Teste | Resultado |
|---|---|
| Testes automáticos (Core) | 104 de 104 |
| Compilação Revit 2025 e 2026 | sem erros e sem avisos |
| Corte da família (6 combinações de ângulo e comprimento, tabica e cantoneira) | posição exata do corte |
| Cantos, Main Model inteiro (87 forros, 534 peças) | 510 de 510 formam um sólido só, sem sobreposição |
| Pela tela, um pavimento com tabica e cantoneira (29 forros, 178 peças) | 170 de 170 cantos fechados |
| Pela tela, em outra opção ativa (6 forros, 40 peças) | criadas na opção certa, 206 de 206 cantos fechados no total |
| Comparação com as peças à mão (35 forros) | 333,4 m iguais, 3,1 m só à mão, 0 m só do Bohrer |
| Ambiente encontrado (231 forros, 3 opções) | 231 de 231 (antes, com outra opção ativa, 111) |

Os 3,1 m "só à mão" continuam sendo o encontro de dois forros na mesma altura sem parede (cozinha × área de serviço),
ainda sem regra definida.
