# Placas Promocionais

Aplicativo desktop Windows, offline, para importar relatórios do VR Master, salvar layouts reutilizáveis e imprimir placas de vários produtos em lote.

## Usar no Windows

1. Extraia **todos** os arquivos do pacote Windows para uma pasta.
2. Execute `PlacasPromocionais.exe`. O pacote autocontido inclui o runtime .NET.
3. Em **Produtos e importação**, importe a base e os relatórios `.xls` / `.xlsx`.
4. Confira os totais e confirme a importação dos registros válidos. Linhas rejeitadas aparecem no relatório.
5. Pesquise os produtos, marque a primeira coluna e clique em **Adicionar marcados ao lote**. Você pode repetir a pesquisa e adicionar mais itens sem perder o lote.
6. Em **Produtos**, use **Setores** para cadastrar, renomear, excluir e ordenar setores. Use **Definir setor** para atribuir um setor aos produtos marcados ou selecione o setor na edição de um produto. O setor pertence ao código normalizado e vale para catálogo, ofertas e promoções.
7. Em **Layouts salvos**, ajuste textos, campos, posição, dimensões, cores e fontes. Clique em **Salvar layout**.
8. Em **Lote e impressão**, escolha o layout, a data de venda e o papel. Ajuste cópias por item. Para imprimir só parte do lote, deixe marcadas apenas as placas desejadas (a caixa no cabeçalho marca ou desmarca todas).
9. Gere a prévia. Clique em **Imprimir / PDF**, selecione a impressora, confira a prévia final e confirme o envio.

### Título, subdescrição e horário do lote

Em **Layouts salvos**, use o menu de campos para criar uma caixa ou **Inserir campo…** para incluir um campo no texto selecionado. Salve o layout e selecione-o em **Lote e impressão**.

- **Tipo de oferta/promoção (opcional)** aceita até 40 caracteres e vale para todas as placas marcadas. O layout precisa usar `{titulo_oferta}` para habilitar a caixa. Se ficar vazia, o campo sai em branco. **Limpar lote** apaga o título.
- Selecione uma placa e clique em **Editar descrição** ou dê duplo clique na linha. A **Subdescrição (opcional)** de um produto é salva no cadastro e no lote. Reimportar relatórios do mesmo código preserva a edição, inclusive se você apagou o texto. Em placas de família ou grupo, a subdescrição vale apenas para a placa daquele lote. Os produtos membros mantêm seus próprios textos.
- Alterar o título ou salvar as descrições limpa a prévia. Gere outra para conferir o resultado. A data e a hora vêm do relógio local no momento da geração. Ao confirmar o envio à impressora ou ao **Microsoft Print to PDF**, o aplicativo lê novamente o relógio uma única vez para todas as páginas e cópias. A **Data de venda** é independente.
- No histórico, **Carregar cópia do lote** recupera o layout, o título e os textos das placas. Entradas anteriores à inclusão do título abrem com a caixa vazia. Reimprimir registra um novo envio com data e hora atualizadas e preserva a entrada original.

### Criação em massa por planilha

Em **Lote e impressão**, clique em **Criação em massa…**. Escolha um `.xlsx`, `.xls` ou CSV simples, selecione a aba quando houver mais de uma e indique se a primeira linha é cabeçalho. A prévia da placa acompanha a linha atual em zoom reduzido, exibindo toda a largura e metade do comprimento. Ajuste o zoom pelo controle de 50% a 200%; use as barras de rolagem para mover a prévia ampliada e as setas para navegar entre linhas. À direita, confira e corrija as sugestões em **O que vai em cada campo**; em cada campo, escolha manualmente a coluna da planilha ou “não usar”. Só são exibidos os campos usados pelo layout. A tabela abaixo mantém as linhas inválidas visíveis, com o motivo, mas elas não entram no lote.

Na criação em massa, o campo opcional **Setor** pode ser mapeado para uma coluna. Sem essa coluna, a ordem das linhas é mantida. Setores ainda não cadastrados aparecem no final e não são criados automaticamente.

As descrições e subdescrições vêm das células. Para alterá-las, corrija a planilha e recarregue o arquivo. O título pode ser ajustado na própria janela de criação em massa. Título, data e hora de impressão dispensam colunas. Se um layout antigo já definiu um desses nomes como campo personalizado, o aplicativo avisa e mantém o valor da planilha para aquele campo.

O formato é detectado quando possível; use **formato…** para alterá-lo ou resolver uma ambiguidade. Campos de data curta (`início`/`validade` curta) podem usar a mesma coluna de data completa e são exibidos como `dd/MM`. Configure cópias (1 para todas, N para todas ou uma coluna) e a regra de campos vazios. Cada campo pode ser marcado como obrigatório; preço vem obrigatório quando usado pelo layout. Cópias aceitam 1–500 por placa e o lote tem limite de 2.000 placas. Linhas com campo obrigatório vazio, número/data inválido, cópias fora do limite ou texto que não cabe na fonte mínima ficam fora da impressão. Corrija a planilha e clique em **Recarregar**; o aplicativo não edita o arquivo.

Para PDF, selecione **Microsoft Print to PDF** no diálogo do Windows. A aplicação não necessita de Excel, VR Master instalado ou conexão com o banco do ERP.

## Layouts reutilizáveis

Um layout é independente dos produtos. Selecione 30 produtos, escolha um layout e gere 30 placas sem editar cada uma. Cópias são configuradas por produto.

O editor usa canvas com arrastar e soltar, alças, camadas e prévia. Cada elemento suporta texto fixo, campos e imagens da biblioteca ou por espaços dinâmicos. As formas vetoriais incluem retângulo, retângulo com pontas arredondadas, elipse, linha, triângulo, seta e estrela:

| Campo | Conteúdo |
|---|---|
| `{descricao}` | Descrição do produto |
| `{subdescricao}` | Complemento opcional da placa |
| `{titulo_oferta}` | Tipo de oferta/promoção do lote |
| `{data_impressao}` | Data local da prévia ou do envio em `dd/MM/yyyy` |
| `{hora_impressao}` | Hora local da prévia ou do envio em `HH:mm` (24 horas) |
| `{codigo}` | Código como veio da origem |
| `{preco}` | Preço selecionado em reais |
| `{preco_normal}` | Preço normal do relatório de ofertas |
| `{validade}` | Data de término da condição |
| `{condicao}` | Texto explícito da promoção por quantidade |

Os layouts podem ser criados, duplicados, renomeados, editados, excluídos e exportados/importados em JSON. Os dados são salvos no SQLite local. A exportação JSON inclui toda a definição do layout, sem dados dos produtos.

O modelo inicial mede **95 × 135 mm**, permitindo quatro placas em A4 com margens. Quatro placas A6 completas (105 × 148 mm) não cabem em A4 com margens; o software não reduz a escala silenciosamente.

## Regras importantes

- Catálogo: `Produto`, `Descrição`, `Preço Venda`.
- Ofertas: `Código`, `Descrição`, `Preço Oferta`, `Preço Normal`, `Data Início`, `Data Término`.
- Promoções: linhas de grupo com código, período e quantidade, seguidas de produtos com `código - descrição` e `Valor Final`.
- A detecção usa cabeçalhos normalizados, não o nome do arquivo. Cabeçalhos podem mudar de ordem.
- Códigos `010486` e `10486` têm a mesma chave; a grafia original é preservada.
- O setor é atribuído ao código normalizado. Reimportações não apagam a atribuição; excluir um setor deixa os produtos “Sem setor”.
- O lote é ordenado por setor, depois por descrição. “Sem setor” fica no final. O mesmo ordenamento é usado na grade, prévia, PDF, impressão e histórico.
- Preços zero são importados para consulta, mas bloqueados na impressão.
- Para quantidade maior que 1, confirme no VR Master se o valor é unitário ou total do conjunto. Destaque a linha e clique em **Confirmar regra da promoção destacada**. A confirmação vale para aquele produto/condição; uma nova exportação substituindo a condição exige nova revisão.
- Não existe escolha automática do menor preço. O lote aceita uma condição por produto.
- O preço “de” vem de `Preço Normal`, nunca é inferido do catálogo.
- Reimportação do mesmo conteúdo é ignorada pelo hash SHA-256. Uma nova exportação atualiza condições de mesma identidade. Registros ausentes na nova exportação não são apagados automaticamente; não se deve interpretar ausência como cancelamento.
- A data de venda é registrada no lote. A validade vencida não bloqueia a impressão.
- O histórico registra os envios à impressora e preserva os dados e o layout usados. Gerar prévias não cria entradas; as atualizações de estado de um mesmo envio ficam na mesma entrada. Alterar um modelo não altera o histórico.
- A criação em massa lê a planilha somente em memória. Valores de células, caminho/nome do arquivo, aba e contagem de linhas não são guardados nas tabelas do aplicativo. Linhas descartadas também não são gravadas no histórico.
- Entradas de planilha no histórico guardam o layout, os valores resolvidos dos campos mapeados, o título opcional e o instante do envio. Elas podem ser reimpressas sem recriar produtos ou reler o arquivo.
- **Lembrar para este layout** é opcional e vem desmarcado. Quando ativado, persiste somente nomes de colunas normalizados ligados aos campos do layout e as opções de cópias/campo vazio; não guarda células nem identificação da planilha. O botão **Esquecer mapeamento deste layout** remove essa preferência. Excluir o layout também apaga o mapeamento lembrado.
- “Enviado à fila” não comprova impressão física. Confirme o papel na impressora.
- Texto que não cabe na fonte mínima bloqueia a geração para evitar corte silencioso.

## Dados e backups

Dados locais em `%LOCALAPPDATA%\PlacasPromocionais\`:

- `placas.db`: produtos, condições, layouts e histórico.
- `backups\`: até quatro backups automáticos, realizados na inicialização quando passaram sete dias desde o último.
- `logs\`: até sete arquivos diários, limitados a aproximadamente 2 MB por arquivo.

Há também botão de backup manual. Para restaurar: feche **todas** as instâncias, faça uma cópia da pasta de dados atual, mova o banco e seus arquivos auxiliares `placas.db-wal` / `placas.db-shm` para essa cópia, coloque o backup no lugar de `placas.db` e reabra. Não copie um SQLite ativo com Explorer; use o botão de backup.

Não compartilhe `placas.db` por pasta de rede. Esta versão é de uso local. Sincronização multiestação exige uma API e banco central.

## Estrutura modular

```text
src/
  Placas.Domain/          Entidades, validações e campos dos layouts
  Placas.Application/     Casos de uso, contratos e cálculo de paginação
  Placas.Infrastructure/  Importadores Excel e persistência SQLite
  Placas.Rendering/       Composição WPF e documentos paginados
  Placas.Desktop/         Interface Windows e integração com impressoras
tests/Placas.Tests/       Regras, persistência e importação
```

As dependências apontam para Domain/Application. As telas usam serviços por interfaces; o domínio não conhece WPF, SQLite ou Excel. A interface utiliza bindings e modelos de linha observáveis, com coordenação de eventos no code-behind. Uma camada MVVM completa não é necessária para o núcleo desta versão e pode ser adicionada sem alterar as regras.

SQLite é acessado por `Microsoft.Data.Sqlite` com SQL parametrizado e transações. Preços são persistidos no JSON tipado das entidades e desserializados como `decimal`, sem colunas REAL. O banco usa `user_version=3`; a migração v2→v3 cria os setores e vínculos produto-setor sem apagar produtos, layouts ou histórico.

## Desenvolver

Requisitos: Windows 10/11 x64, .NET SDK 10, Visual Studio com desenvolvimento desktop .NET ou terminal.

```powershell
dotnet restore Placas.slnx
dotnet build Placas.slnx -c Release
dotnet test tests/Placas.Tests/Placas.Tests.csproj -c Release
dotnet run --project src/Placas.Desktop
```

Para gerar o pacote autocontido:

```powershell
.\scripts\build-windows.ps1
```

Para testar também as três planilhas originais, guardadas fora do repositório:

```powershell
$env:VR_FIXTURES_DIR = 'C:\Dados\ExportacoesVR'
dotnet test tests/Placas.Tests/Placas.Tests.csproj -c Release
```

O teste opcional espera os nomes originais dos arquivos de 15/10/2026. Em CI, apenas fixtures sintéticas são usadas. As planilhas comerciais, custos, banco local e relatórios do usuário **não estão incluídos** no código-fonte.

## GitHub

O workflow `.github/workflows/build.yml` compila no Windows, executa testes e disponibiliza o executável como artefato `PlacasPromocionais-windows-x64`. A publicação é self-contained em um único executável: não exige instalação do .NET e inclui apenas os recursos de idioma pt-BR.

Para criar um repositório privado na sua conta com GitHub CLI:

```powershell
winget install GitHub.cli
gh auth login
.\scripts\publicar-github.ps1
```

O script não substitui um repositório existente. Se preferir, crie um repositório vazio chamado `placas-promocionais` no GitHub e publique o projeto pelo Git.

## Limites desta versão

- Interface funcional baseada nos conceitos apresentados; não é uma reprodução pixel a pixel dos mockups.
- Sem código de barras ou integração de imagens por linha a partir da planilha nesta versão.
- PDF pelo driver do Windows; não há exportador PDF independente.
- Sem autenticação, nuvem, integração direta com ERP ou operação concorrente em vários computadores.
- Código e pacote podem ser compilados em Linux com Windows targeting; abrir a interface e testar impressoras exige Windows.

Consulte [docs/TESTES-MANUAIS.md](docs/TESTES-MANUAIS.md) para a homologação na loja.
