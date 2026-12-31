# Homologação Windows e impressora

Build automatizado não comprova comportamento do driver ou saída física. Executar no equipamento de destino:

1. Extrair o pacote completo em um Windows x64 sem SDK .NET. Abrir o executável.
2. Importar DATABASE.xlsx: esperar 54.380 produtos, com 11.437 preços zero.
3. Importar o XLS de ofertas: esperar 14 condições. Importar o XLSX de promoções: esperar 56 produtos em quatro grupos.
4. Reimportar cada arquivo: nenhum registro duplicado.
5. Pesquisar 010486 e 10486. Conferir as condições encontradas; preço normal da oferta é 7,55 e oferta é 5,89.
6. Selecionar catálogo e oferta do mesmo produto: adição deve solicitar escolha de apenas uma condição.
7. Marcar vários produtos, adicionar ao lote, pesquisar outro produto e adicioná-lo. Itens anteriores devem permanecer.
8. Selecionar produto com preço zero: geração deve bloquear.
9. Selecionar sorvete com quantidade 2: geração deve bloquear até confirmar a regra com a informação do VR Master. Não assumir que 10 é o total.
10. Confirmar regra e usar modelo com {condicao}. Conferir que quantidade e interpretação estão impressas.
11. Criar, salvar e duplicar um modelo. Fechar e abrir o programa: modelos devem permanecer.
12. Exportar JSON, importar em uma segunda instalação e conferir medidas/cores/campos.
13. Inserir texto longo: deve ajustar a fonte até o mínimo e bloquear quando ainda não couber.
14. Definir elemento fora da página, cor inválida ou campo inexistente: salvar deve bloquear.
15. Selecionar três produtos, definir cópias 1/2/3: a prévia deve conter seis placas.
16. Com o layout 95 × 135 mm, papel A4, margem 7 e intervalo 3: quatro placas por folha.
17. Gerar prévia, alterar quantidade ou layout e clicar em imprimir: o documento deve ser recriado com os valores atuais.
18. Escolher outra impressora/papel no diálogo: conferir a segunda prévia antes de enviar.
19. Imprimir uma folha em escala 100%. Medir a placa com régua; confirmar 95 × 135 mm, texto legível e ausência de corte.
20. Gerar PDF usando Microsoft Print to PDF e comparar com a prévia.
21. Cancelar no diálogo e na revisão: não deve enviar nada à fila.
22. Consultar histórico, mudar o modelo original e carregar o lote antigo: layout antigo deve ser preservado.
23. Reimprimir com data de venda posterior à validade. Conferir que o envio continua disponível e usa o relógio local para a data e a hora de impressão.
24. Gerar backup manual e testar restauração em uma cópia da instalação conforme README.
25. No editor de layouts, usar Ctrl+clique ou Shift+clique na placa e na lista de camadas para selecionar vários elementos; arrastar e usar Delete/duplicar deve operar sobre todos os selecionados.
26. Selecionar um elemento, alterar Rotação (graus), salvar o layout e conferir que o ângulo permanece após fechar e reabrir, inclusive na prévia de impressão.
27. Conferir as réguas em milímetros no topo e à esquerda da placa; seus valores devem acompanhar zoom, ajuste à tela e rolagem.
28. Conferir que os ícones de zoom e de ordenação de camadas aparecem e respondem ao clique.
29. Redimensionar textos e imagens arrastando as alças para aumentar e diminuir; a fonte deve acompanhar a caixa de texto, e as dimensões dos elementos não devem ser editáveis por campos numéricos.
30. Inserir cada forma, redimensionar, mover, mudar preenchimento/contorno, ordenar camadas, salvar e reabrir; verificar formas na prévia e no PDF.
31. Selecionar parte de um texto e aplicar família, tamanho, cor, negrito, itálico e sublinhado; repetir sem seleção para aplicar ao elemento inteiro, incluindo formatação de campos como {preco}.
32. Abrir o aplicativo com o tema MahApps.Metro e percorrer todas as abas, verificando a janela, controles, tabelas, diálogos, redimensionamento da janela e legibilidade em diferentes escalas de tela.
33. Na aba Produtos, pesquisar, filtrar, selecionar e adicionar itens ao lote; confirmar que a manutenção de dados pode ser expandida. Na aba Lote e impressão, revisar papel, data, margens, prévia e impressão em diferentes larguras da janela.
34. Conferir que somente a aba ativa fica destacada, que a coluna Normal (R$) e Cópias não são truncadas, e que o histórico usa dd/MM/aaaa HH:mm.
35. Alternar o tema claro/escuro e percorrer Produtos, Layouts, Lote, Histórico, Importações e Imagens; conferir contraste, foco, seleção e hover das linhas.
36. Com lote, prévia, importações e biblioteca vazios, conferir mensagens e ações de saída; adicionar dados e confirmar que os estados vazios desaparecem.
37. Clicar no contador do lote no rodapé e confirmar que abre Lote e impressão; conferir alinhamento à direita de números e cópias.
38. No editor de layouts, alternar entre Propriedades e Camadas; confirmar que Ajustar funciona ao abrir layouts e que Excluir fica separado das ações de salvar/exportar.
39. Abrir o aplicativo em Produtos e confirmar que a aba está ativa e que Cadastrar produto abre o cadastro. Redimensionar a janela entre 640 e 1280 px e conferir navegação, filtros, ações, editor, lote, prévia, histórico, importações e imagens; controles devem se reorganizar ou oferecer rolagem sem ficarem inacessíveis.

40. Em **Criação em massa por planilha**, redimensionar a janela e confirmar que o lado esquerdo não fica cortado. Conferir que a prévia permanece visível, a lista de campos rola e a tabela ocupa a área inferior.
41. Abrir um `.xlsx` com mais de uma aba e conferir o seletor de aba; repetir com uma só aba e confirmar que o seletor fica oculto. Testar também `.xls` e CSV simples.
42. Confirmar que não há reconhecimento/seleção automática de linhas pelo conteúdo: testar o controle **A primeira linha não é cabeçalho** e verificar que a primeira linha passa a ser dado, com nomes genéricos de coluna.
43. Selecionar um layout. Confirmar que a lista mostra somente seus campos usados, rótulos amigáveis e sugestões corrigíveis. Para cada campo, selecionar manualmente outra coluna e depois “não usar”; confirmar atualização da prévia, exemplos, estados e tabela.
44. Conferir que a prévia em zoom reduzido mostra toda a largura e metade do comprimento da placa. Ajustar o zoom entre 50% e 200%, usar Ajustar para voltar ao padrão e mover a prévia com as barras horizontal e vertical; navegar com ◀/▶ e clicar em um texto visível da placa.
45. Conferir detecção e formatação de valores: `1.234,50`, `R$ 9,90`, número Excel, serial OADate e data `dd/MM/yyyy`. Confirmar que `inicio_curto` e `validade_curta` podem usar a mesma coluna de data completa e aparecem como `dd/MM`. Testar formato ambíguo (por exemplo `1.234`) e alterá-lo em **formato…**. Verificar que código numérico alerta sobre zeros à esquerda perdidos sem inventá-los.
46. Testar os estados de campo sem coluna, válido e inválido; confirmar que a explicação aparece como texto/tooltip, não apenas por cor. Testar campo obrigatório vazio com as duas políticas: **ignorar linha** e **imprimir campos em branco**.
47. Testar cópias 1 para todas, N para todas e por coluna, incluindo valores 0, 501 e texto inválido. Confirmar o limite de 1–500 por placa e o máximo de 2.000 placas por lote.
48. Conferir tabela de linhas com caixas de seleção, campos resolvidos e status legível. Linhas inválidas devem começar desmarcadas e permanecer visíveis; clicar em uma linha deve levar a prévia correspondente.
49. Usar uma descrição que exceda a fonte mínima, incluindo um elemento com TextStyles. Confirmar o motivo na tabela, a contagem de textos cortados e que essa linha não pode ser selecionada/impressa. As demais linhas válidas e selecionadas podem seguir.
50. Corrigir valores no arquivo original e clicar em **Recarregar**. Confirmar que os vínculos manuais e seleções por posição são mantidos quando possível e que a tela não altera o arquivo.
51. Marcar **Lembrar para este layout**, fechar e abrir outra planilha com cabeçalhos equivalentes (acentos/caixa/pontuação diferentes). Confirmar que vínculos e opções de cópias/campo vazio são reaplicados; deixar a caixa desmarcada em outro layout.
52. Clicar em **Esquecer mapeamento deste layout**, reabrir a planilha e confirmar que a preferência não é aplicada. Excluir o layout e confirmar que sua preferência também foi removida.
53. Gerar um lote com linhas válidas, abrir prévia e imprimir/PDF. Confirmar que os valores resolvidos são usados e que produtos não são criados no catálogo.
54. Consultar o histórico, fechar o app, reabrir e carregar a entrada da planilha sem o arquivo original. Confirmar reimpressão e que o histórico não contém nome/caminho/aba da planilha nem células não mapeadas.
55. Inspecionar o SQLite após os testes: `layout_column_maps` pode conter apenas layout, pares nome de coluna normalizado → campo e opções permitidas. Confirmar que não há dados de células, caminho/nome de arquivo, aba ou contagem de linhas nessa tabela. Verificar que `user_version` permaneceu compatível e que bancos antigos abrem.

56. Em Produtos, clicar em Setores. Criar Mercearia, Bebidas e Limpeza; tentar criar “mercearia” novamente e confirmar bloqueio. Renomear Mercearia e mover os setores para cima/baixo; conferir a ordem.
57. Editar um produto e escolher um setor. Confirmar que catálogo, oferta e promoção do mesmo código mostram o mesmo setor. Marcar vários produtos e usar Definir setor; confirmar atribuição em massa.
58. Excluir um setor e confirmar que seus produtos ficam “Sem setor”. Reimportar relatórios do mesmo código e confirmar que o setor não é perdido.
59. Na aba Produtos, confirmar a coluna Setor e filtrar por setor, inclusive “Sem setor”. Pesquisar e conferir que os filtros continuam funcionando com paginação.
60. Montar um lote com setores misturados. Conferir grade, prévia, PDF e impressão: ordem por setor definido, descrição dentro do setor e “Sem setor” no final.
61. Criar placas por família ou grupo com membros de setores diferentes. Confirmar aviso ao usuário e uso do setor que vem primeiro na ordem definida.
62. Carregar uma entrada antiga do histórico sem setor e conferir que ela abre na ordem original. Carregar um histórico novo e confirmar o mesmo ordenamento do lote.
63. Em Criação em massa, mapear uma coluna opcional Setor. Conferir setores conhecidos na ordem, desconhecidos no final e sem cadastro automático. Remover o mapeamento e confirmar que as linhas permanecem na ordem original.
64. Na criação em massa, usar célula vazia na coluna Setor e confirmar que a linha fica “Sem setor”, sem ser ignorada pela política de campos vazios.
65. Inspecionar o SQLite após migração: `user_version=3`, tabelas `sectors` e `product_sectors`, produtos/layouts/histórico preservados e vínculos por código normalizado.

### Campos do lote e edição de textos

66. Criar um layout com `{titulo_oferta}`, `{subdescricao}`, `{data_impressao}` e `{hora_impressao}`. Inserir os três novos campos pelo menu de campos e também por **Inserir campo…** em um texto formatado. Salvar e reabrir. Conferir ícones, posição, tamanho e formatação.
67. Em **Lote e impressão**, escolher um layout sem os campos novos. Conferir o resultado habitual e a caixa de título desabilitada com a explicação ao passar o mouse. Escolher o layout do passo 66 e conferir que a caixa fica habilitada. Gerar prévia com título vazio, com 40 caracteres e tentar colar um 41º. Conferir que o limite é respeitado, que o título vazio não imprime texto e que o preenchido aparece em todas as placas.
68. Gerar prévia e mudar o título. Conferir que a prévia desaparece. Acionar **Limpar lote**, inclusive após remover a última placa, e verificar que o título é apagado. Usar caixas pequenas para título, subdescrição, data e hora. Conferir redução da fonte e bloqueio com “não cabe” se o tamanho mínimo for insuficiente.
69. Adicionar produtos de vários setores, desmarcar um deles e gerar prévia. Pelo botão **Editar descrição**, preencher a subdescrição de outro produto e salvar. Conferir que a prévia é invalidada, a seleção para impressão e os setores permanecem e o novo texto aparece no cadastro e na próxima prévia. Reimportar um relatório atualizado do mesmo código e verificar que o texto continua. Repetir por duplo clique apagando a subdescrição.
70. Criar placas de família e de grupo com produtos que tenham subdescrições diferentes. Editar e depois apagar a subdescrição de cada placa. Conferir os membros no lote e no cadastro, sem alterações. Imprimir e carregar a cópia para conferir os textos específicos das placas.
71. Escolher uma data de venda diferente de hoje. Gerar prévia com várias páginas e cópias e conferir a hora local da geração. Em **Imprimir / PDF**, aguardar a virada do minuto na conferência final e confirmar. Verificar no PDF e na impressora o mesmo `dd/MM/yyyy` e `HH:mm` de envio em todas as placas, a ordem por setor e a ausência das desmarcadas. Conferir o mesmo minuto no histórico.
72. Usar **Carregar cópia do lote** após a virada de outro minuto. Conferir título, textos e ordem. Reimprimir e verificar novo horário e nova entrada, preservando a anterior. Abrir também uma entrada antiga sem título com a caixa inicialmente preenchida e conferir que ela fica vazia.
73. Repetir com **Criação em massa**. Verificar que título, data e hora não pedem coluna, que a prévia reflete o título e que a subdescrição vem da célula. Cancelar o diálogo de impressão e tentar editar a linha pelo botão e por duplo clique. Conferir o aviso. Desmarcar uma placa, alterar as cópias de outra e o título, gerar prévia e imprimir. A placa desmarcada deve continuar ausente. Recarregar o histórico sem a planilha original.
74. Importar um layout JSON com `"CustomFields": ["titulo_oferta", "data_impressao", "hora_impressao"]` e os respectivos campos no texto. Conferir o aviso, o título automático desabilitado e as três colunas mapeáveis. Usar valores distintos dos do relógio e verificar que prévia, PDF, reimpressão e exportação do layout preservam os campos personalizados.

Registrar versão do Windows, modelo/driver da impressora, papel, resultado e eventuais ajustes necessários.
