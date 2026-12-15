# LKO PLAYER para Windows
Reprodutor para Windows de fontes **autorizadas**. Não fornece canais nem listas.

![Prévia ilustrativa do início do LKO Player com barra lateral escura e opções para abrir um arquivo ou usar um link](docs/inicio.png)

*Prévia ilustrativa da lista vazia. A tipografia e o espaçamento podem variar no Windows.*

## Abrir no Windows x64

Na pasta do repositório, execute no PowerShell:

```powershell
git pull --ff-only; if ($LASTEXITCODE -eq 0) { .\Abrir.cmd }
```

Também é possível clicar duas vezes em **Abrir.cmd**. Se o SDK ativo for antigo (erro NETSDK1045), o iniciador oferece a instalação do SDK .NET 10 x64 pelo WinGet. Confirme com **S** para instalar. O .NET 8 pode continuar instalado.

Para usar sem compilar, procure uma execução bem-sucedida de **build** na [página de Actions](https://github.com/Kaihub12/LKO-PLAYER/actions/workflows/build.yml). Com uma conta GitHub conectada, baixe o artefato `iptv-…`, extraia o ZIP inteiro e abra **Desktop.App.exe**. Esse pacote inclui o runtime do .NET. A disponibilidade depende da conclusão e retenção dos artefatos.

## Início

1. Na tela inicial, escolha **Abrir arquivo** para usar uma lista M3U ou M3U8 ou **Usar link** para colar o endereço do provedor. Confira a lista de destino antes de clicar em **Importar**.
2. Abra **Canais** ou use **Ctrl+K** para pesquisar. Um clique no nome inicia a reprodução. A estrela adiciona ou remove o favorito.
3. Durante a reprodução, os canais ficam ao lado do vídeo. Use a seta de retorno ou **Parar** para voltar à tela inicial. **Assistir** abre o último canal acessado.

Os totais da biblioteca consideram a lista inteira, inclusive canais além da primeira página. **Favoritos** e **Recentes** usam os dados da lista ativa.

## Continuar assistindo

Quando o último vídeo tem uma posição salva, clique em **Continuar** no início. Em **Recentes**, abra qualquer vídeo com a barra de progresso para retomar de onde parou. Durante a reprodução, **Do início** volta ao começo.

- Cada lista guarda as posições localmente. O player começa a acompanhar após 5 segundos e salva a cada 10 segundos, na pausa, ao trocar de mídia, ao parar ou fechar. Ao terminar, remove a posição.
- Filmes e episódios com duração conhecida e suporte a saltos podem ser retomados mesmo sem extensão no endereço. O tipo do catálogo tem prioridade. Canais de TV mantêm a reconexão ao chegar ao fim do fluxo. Para itens de tipo desconhecido, o player reconhece os caminhos `/movie/`, `/series/` e `/vod/` e os formatos MP4, MKV, AVI, MOV, WebM, M4V, MPG e MPEG. Caminhos `/live/` ficam de fora dessa detecção.
- A posição acompanha o identificador, nome e categoria na reimportação da lista. Itens removidos ou duplicados perdem a posição. Se a duração mudar em mais de dois segundos, o vídeo começa do início.
- **Limpar histórico** também apaga as posições da lista. Se houver um vídeo em reprodução, o salvamento volta a funcionar quando você abrir outra mídia ou reabrir o vídeo.

## Escopo e progresso

**Player pessoal/local**, sem ativação, conta obrigatória, painel de revenda ou servidor de licenciamento. O próprio usuário adiciona fontes autorizadas. A autenticação de um provedor, quando necessária, não é ativação do aplicativo. Preferências, favoritos e histórico ficam no computador.

O núcleo inclui importação M3U, múltiplas listas, pesquisa, EPG, biblioteca de filmes e séries, retomada, áudio e legendas, modo econômico, cache de capas em memória e disco e opções de buffer e decodificação. Ainda faltam validação em hardware Windows, backup e restauração, instalador e atualização segura.

Para reproduzir as medições locais, consulte o [teste de reprodução com LibVLC](tests/PlaybackSmoke/README.md) e o [benchmark de catálogo](tools/CatalogBenchmark/README.md).

Consulte o [roadmap revisado](ROADMAP.md) e o [estado do projeto](PROJECT_STATE.md). O roadmap local substitui os requisitos gerenciados da especificação original v1.0.

## Compilação

Requisitos para compilar: Windows x64 e SDK do .NET 10.

    dotnet test tests/Unit
    dotnet run --project src/Desktop.App

## Várias listas

A Lista 1 mantém o catálogo anterior. Para adicionar outra fonte, clique em **Nova lista** antes de informar o arquivo ou endereço. A importação substitui apenas os canais da lista selecionada. Cada lista mantém seus próprios favoritos e histórico. Ao trocar de lista, a reprodução para e os filtros são limpos.

Ao reabrir o aplicativo, a primeira lista disponível fica ativa. Para atualizar seus canais, clique em **Importar lista** e informe a origem novamente.

Para excluir, selecione a lista, clique no **lápis** e em **Excluir lista…**. Confira o nome e confirme em **Excluir lista** ou pressione **Esc** para cancelar. A exclusão é permanente e remove o catálogo local, seus favoritos e histórico. O arquivo M3U de origem e as demais listas permanecem intactos. Se você excluir a última lista, o player abre uma nova **Lista 1** vazia.

## Ferramentas da lista ativa

- **Arquivo…** abre o seletor de arquivos M3U e M3U8. Confira a lista ativa antes de substituir o conteúdo.
- Em **Recentes**, **Limpar histórico** pede confirmação, apaga as posições dos vídeos e mantém os favoritos.
- **Diagnóstico** verifica o banco local com SQLite quick_check e mostra os totais de canais e categorias, além das versões do sistema e do .NET. A verificação não testa a disponibilidade das transmissões.

## Organização e reprodução

Use o lápis ao lado da lista ativa para atribuir um nome local à lista. O nome fica em texto simples no computador, portanto evite dados privados. **A–Z** aplica a ordem alfabética em português inclusive ao histórico. Desmarque para recuperar a ordem anterior.

A barra abaixo do vídeo permite pausar, retomar, parar, silenciar, ajustar o volume e entrar em tela cheia. Use Esc para sair. Os botões **−10 s** e **+10 s** funcionam quando a mídia informa a duração e permite saltos.

O temporizador interrompe a reprodução após 15, 30 ou 60 minutos, mesmo se você trocar de canal. Escolha **Sem temporizador** para cancelar.

## Guia de programação (EPG)

Na lista ativa, clique em **Importar EPG** e escolha um XMLTV local, inclusive gzip. Confirme a substituição do guia; os canais e favoritos não são alterados. O botão passa a cancelar a importação enquanto ela está em andamento. A importação guarda programas entre as últimas 24 horas e os próximos sete dias (limites de interseção); um guia inválido ou vazio nesse período não substitui o anterior. Cada lista tem seu próprio guia, removido junto com ela.

Use **EPG** ao lado de um item do catálogo para consultar os programas atuais e seguintes, em horário local. Reimporte listas antigas para recuperar o identificador explícito tvg-id; quando ele estiver ausente, o nome normalizado é usado somente se não houver ambiguidade. A janela de grade por canal permite navegar em períodos de seis horas, consultar agora/a seguir, selecionar um programa para ler a descrição disponível e avançar páginas de até 100 registros. Os horários incluem o deslocamento do fuso local. Não há ainda grade simultânea de vários canais ou atualização automática por URL.

### Fonte remota EPG

No botão **Importar EPG**, selecione arquivo local ou cole um endereço HTTP/HTTPS autorizado no campo oculto. A importação manual limita o download a 50 MB, detecta gzip pelo conteúdo, aplica timeout de download de 30 segundos e permite cancelamento. HTTPS não é redirecionado para HTTP. O endereço não é salvo; a atualização automática e os validadores HTTP persistentes ainda não estão implementados. Erros são apresentados sem endereço ou credenciais.

### Atualização automática do EPG

Marque a opção de salvar fonte protegida ao importar um endereço remoto para habilitar atualização a cada oito horas enquanto o aplicativo estiver aberto e a lista estiver ativa. A verificação ocorre aproximadamente a cada 30 minutos, com atualização manual pelo mesmo menu. URL e validadores HTTP são cifrados pelo protetor da instalação (DPAPI no Windows). Respostas 304 mantêm a programação; erros não substituem o guia. O expurgo remove programas fora da janela de retenção. Desativar a atualização mantém o guia; nova importação local ou sem salvar substitui o guia e remove a fonte automática anterior. Não há serviço de atualização com o aplicativo fechado.

### Guia de TV multicanal

Abra **Guia de TV** na navegação lateral para comparar canais da lista ativa em uma linha do tempo de três horas. Filtre por nome, categoria e favoritos, navegue entre períodos e páginas de 20 canais. Selecione um bloco para consultar seus horários e descrição. Sobreposições ficam em faixas separadas; canais sem associação ou ambíguos não exibem programas inventados. Cada canal tem até 50 programas por página da grade; o EPG individual continua disponível para casos acima do limite.

### TV, filmes e séries

A navegação lateral separa TV ao vivo, filmes, séries e itens sem classificação. A busca, categoria, favoritos e recentes podem ser combinados com o tipo. A classificação usa metadados explícitos M3U, convenções de caminho e palavras reconhecidas nas categorias; não usa parâmetros da URL. Itens ambíguos permanecem acessíveis em Todos os conteúdos e Sem classificação. Bancos antigos são migrados pelas categorias sem ler URLs; reimporte para aproveitar metadados e caminhos. Episódios ainda são itens individuais: agrupamento por temporada e metadados enriquecidos ficam pendentes.

### Áudio e legendas

Durante a reprodução ou pausa, abra **Áudio / CC** para consultar as faixas disponibilizadas pelo motor VLC e selecionar outra faixa de áudio ou legenda. As legendas podem ser desativadas. Não são inventados idiomas: se a mídia não oferecer faixas, o menu informa a ausência. As escolhas valem para a mídia atual; a interface não reaplica automaticamente IDs após uma reconexão ou troca de mídia. API utilizada: https://docs.videolan.me/libvlcsharp/api/LibVLCSharp.Shared.MediaPlayer.html.

### Temporadas e episódios

Na seção Séries, abra **Temporadas e episódios** para navegar por títulos, temporadas e episódios reconhecidos pelos padrões S01E02 ou 1x02 dos nomes originais. A busca usa o título e preserva a categoria selecionada. Itens com numeração não reconhecida continuam na lista convencional, sem temporadas inventadas. Títulos idênticos em categorias distintas não são mesclados. A janela abre o episódio no player interno, mantendo favoritos e progresso individuais. A classificação por metadados específicos de provedores e capas permanece pendente.

### Listas grandes

A importação M3U aceita até 1 GiB e 2 milhões de itens válidos, com limite de 1 MiB por linha. Cada leitura tem prazo de dois minutos (não é limite total da importação). Os bytes são processados em blocos e cada item é gravado diretamente no SQLite, sem manter o catálogo inteiro em RAM. O contador avança a cada 2 mil itens. Listas grandes exigem espaço livre para banco e diário de transação. O botão Cancelar importação interrompe leitura e gravação transacional, preservando o catálogo anterior. O limite de EPG XMLTV não foi alterado.

A janela de importação mostra uma barra animada enquanto aguarda a fonte ou quando o tamanho é desconhecido. Para arquivos e respostas HTTP com tamanho conhecido, mostra a porcentagem real de leitura, bytes e itens processados. A fase de confirmação do banco é indicada separadamente; a importação só é declarada concluída após o commit SQLite.

Na seção Séries, a visualização padrão agora é uma grade de títulos agrupados, com contagem de temporadas e episódios. Clique no título para abrir diretamente suas temporadas. O botão Ver episódios avulsos permite retornar à lista plana; filtros Favoritos e Recentes também exibem episódios individuais. O botão EPG não aparece em filmes e séries.

### Galeria de filmes e capas

Filmes agora têm cartões paginados, filtros e reprodução direta. Em filmes e séries, **Carregar capas** solicita confirmação e usa apenas imagens JPEG/PNG HTTPS informadas em tvg-logo na lista (reimportação necessária para preencher o novo campo). Sem busca externa, redirecionamentos ou cookies; até três downloads simultâneos e 2 MiB por imagem. Fontes sem imagem compatível mantêm cartão neutro.

### Desempenho e cache de capas

Abra **Desempenho** na barra lateral para escolher Normal ou Econômico. O modo Econômico elimina as animações da importação, reduz miniaturas de 340 para 160 px, usa uma solicitação de imagem por vez em vez de três e reduz a cota estimada do cache em memória de 24 para 6 MiB. A preferência é persistida em arquivo local sem credenciais; não muda resolução ou codec do vídeo. O cache usa descarte LRU, chaves hash e limpeza manual, com persistência de miniaturas PNG em disco (300 MB normal, 60 MB econômico). A cota cobre o cache, não todo o processo nem imagens atualmente exibidas. Não há prévias em vídeo.

### Cache persistente de capas

Capas já obtidas aparecem automaticamente ao voltar à galeria, sem solicitação de rede. Para baixar as demais, use Carregar capas e confirme. O cache em disco guarda miniaturas reencodificadas e chaves hash, não os endereços nem os arquivos originais. O descarte por acesso menos recente respeita a cota configurada; a limpeza manual em Desempenho apaga RAM e disco. Capas em cache podem ficar desatualizadas até limpeza; não há sincronização de imagens automática. O cache é compartilhado entre listas locais e pressupõe uma instância ativa do player. Falhas de disco não impedem a reprodução.

### Favoritos nas galerias

A estrela no cartão de filme salva ou remove o filme dos favoritos. Na galeria de séries, a estrela salva o título completo na categoria correspondente, sem alterar favoritos de episódios. Marque Favoritos na seção Séries para ver títulos salvos; use Ver episódios avulsos para favoritos individuais. A navegação geral Favoritos continua exibindo itens individuais. Os favoritos de séries são locais a cada lista e sobrevivem à reimportação; títulos ausentes não são exibidos.

### Próximo episódio

Durante a reprodução de uma série, **Próximo ▶** aparece se houver um próximo episódio inequívoco no catálogo da mesma série e categoria. A ordem é numérica, incluindo a próxima temporada disponível, mesmo se a lista tiver lacunas. Ao fim natural de um VOD reconhecido pelo motor, o player oferece uma confirmação para abrir o próximo episódio. Não há autoplay sem consentimento nem escolha arbitrária entre versões duplicadas. O histórico e a retomada continuam individuais.

### Buffer e decodificação

Em **Desempenho > Reprodução**, selecione buffer de rede de 500, 1.500 ou 3.000 ms e decodificação automática (permite aceleração) ou software. A escolha fica salva e vale na próxima mídia. O modo automático pode testar software uma vez após a primeira falha de abertura, dentro das três tentativas existentes; não identifica a causa do erro como GPU. A dica do título do player mostra a configuração solicitada, não o decoder efetivamente utilizado. A latência e compatibilidade dependem da mídia, rede e hardware. API oficial: https://docs.videolan.me/libvlcsharp/api/LibVLCSharp.Shared.MediaPlayer.html.

### Detalhes da biblioteca

O botão **Detalhes** no cartão de filme abre capa já carregada, título, categoria, ano informado, sinopse e posição salva. O cartão principal continua reproduzindo em um clique. Na janela de séries, selecionar episódio mostra os detalhes daquele episódio, sem atribuir sua sinopse à série toda. Metadados opcionais `tvg-description`/`description` e `tvg-year`/`year` são reconhecidos na reimportação M3U; não há inferência de ano pelo título nem pesquisa externa. Sinopses ficam protegidas localmente, limitadas a 2.000 caracteres. Listas sem esses campos exibem ausência de dados.

### Atualizar listas M3U

Na janela Importar lista, marque **Lembrar a fonte neste usuário do Windows** antes de importar. A origem HTTP(S) ou caminho local será protegida por DPAPI CurrentUser e salva junto com o catálogo após sucesso. Use **Atualizar fonte lembrada** para reimportar sem digitar o endereço; **Esquecer fonte** remove apenas a referência lembrada. Uma nova importação sem a opção marcada remove a referência anterior. Falhas e cancelamento preservam o último catálogo e fonte válidos. A atualização é manual nesta etapa, não agendada; não há validação condicional HTTP para M3U ainda. HTTP sem TLS continua sujeito à exposição de credenciais em trânsito.

### Purple Cinema

A interface passa a usar uma identidade roxa escura. Configurações reúne ferramentas técnicas; a galeria usa pôsteres verticais paginados que se ajustam à largura disponível. A tela inicial exibe até 12 conteúdos com progresso salvo em Continuar assistindo. As capas continuam sujeitas ao consentimento e à disponibilidade da fonte. Consulte CHANGELOG.md e ROADMAP.md para as etapas restantes.

A home oferece prateleiras de filmes, séries, favoritos, TV e recentes quando houver itens reais. Em Configurações > Desempenho, habilite opcionalmente o carregamento automático de capas HTTPS da lista; a opção inicia desativada e pode ser revogada. A carga inicial é limitada para preservar o desempenho.

Na 0.3.0, o menu superior e os pôsteres com gradiente foram adaptados da proposta Purple Cinema; Configurações e ferramentas permanecem acessíveis em Mais e configurações. A galeria virtualiza linhas com reciclagem, mantendo paginação de 50 e o cache existente.

## Backup e instalação local (0.10.0)

Em **Mais e configurações > Backup da lista**, salve um arquivo novo `.lkobak` fora da pasta de dados. **Restaurar lista** cria uma nova lista sem sobrescrever as anteriores. O arquivo inclui o catálogo, favoritos, histórico, progresso, guia e fontes lembradas protegidas. Use apenas backups próprios confiáveis e o mesmo usuário Windows (DPAPI); não compartilhe o arquivo. Nome da lista e preferências globais não são incluídos.

Após baixar o artefato oficial de uma CI aprovada e extrair todo o ZIP, execute `pwsh -File .\\Instalar.ps1` para instalar por usuário. O script confere o manifesto SHA-256, conserva a instalação anterior e cria um atalho. Para retornar, use `pwsh -File .\\Instalar.ps1 -Rollback` com o instalador do pacote. Feche o player antes de instalar ou voltar. O catálogo continua em `%LOCALAPPDATA%\\IptvDesktop`. Os hashes não substituem assinatura digital; obtenha o pacote diretamente do GitHub confiável. Não há atualização remota automática.
