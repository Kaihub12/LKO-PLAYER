# Changelog

## 0.42.0 — Navegação e recuperação da galeria

- Mantém Início, TV ao vivo, Filmes e Séries na navegação principal. Listas e ferramentas secundárias ficam separadas; busca e seções continuam acessíveis na janela estreita.
- A aba Séries exibe episódios avulsos quando a lista ou categoria só tem episódios sem numeração reconhecível. Não inventa temporadas nem substitui os resultados de uma busca ou os favoritos por itens de outra seleção.
- Preserva os títulos já exibidos na mesma seleção se a consulta à biblioteca falhar. Separa carregamento, seleção vazia e erro, com **Tentar de novo** sem reimportar.
- Simplifica as ações da galeria e a seleção de temporada/episódio nos detalhes. Adiciona testes de navegação e recuperação pela janela WPF.

## 0.41.0 — Séries, navegação e guia

- Nos detalhes de séries Xtream, exibe episódios válidos mesmo se outros vierem incompletos. Mantém biblioteca e progresso; não supõe a extensão da mídia nem mistura identidades. A importação integral continua transacional.
- Guarda o pôster, o fundo da série e a miniatura do episódio separadamente. O fundo e a miniatura passam a aparecer nos detalhes quando fornecidos e válidos, com reaproveitamento do cache. Em séries Xtream nativas identificadas, **Atualizar metadados** consulta um título sem reimportar nem substituir episódios.
- Ao voltar dos detalhes para a galeria, restaura página, busca, categoria, rolagem e foco na mesma lista; ao trocar de lista, descarta esse estado.
- Inclui **Continuar T… E…** para retomar o episódio com posição salva, mesmo fora da primeira temporada. Se o alvo mudar, não inicia a reprodução de outro episódio.
- Distingue falha de conexão, formato incompatível, datas fora do período e associação ausente ou ambígua no guia. Uma atualização recusada preserva o guia anterior.
- Acrescenta benchmark sintético da jornada de catálogo e testes automatizados de retorno e retomada pela galeria WPF.

## 0.40.0 — Capas preservadas e versão visível

- Preserva capas alternativas conhecidas ao reparar a mesma série da mesma fonte; descarta vínculos ambíguos ou desatualizados, sem reimportar episódios.
- Interrompe consultas de busca substituídas na conexão SQLite, mesmo se o cancelamento ocorrer antes da primeira linha.
- Exibe o primeiro item processado na importação M3U sem esperar 2.000; limita os avisos e mantém a lista anterior em caso de cancelamento.
- Abre temporadas Xtream já salvas antes de consultar novas; preserva episódios, progresso e seleção se a consulta falhar ou completar em segundo plano.
- Mantém o rótulo de buffer correto no player e miniplayer durante a reabertura, sem piscar em interrupções breves.
- Mostra a versão em uso junto ao logo e distingue, em Desempenho, o pacote disponível no GitHub de uma publicação incompleta. A validação de procedência e integridade continua obrigatória.

## 0.39.0 — Resposta do catálogo e confiabilidade

- **Capas:** preserva a capa atualizada manualmente contra respostas automáticas atrasadas; consulta alternativas em disco antes da rede; desocupa a fila cancelando downloads sem leitores.
- **Busca:** usa índice temporal do histórico; pagina episódios antes de projetar favoritos e progresso; limita a busca de séries pendentes antes de carregar a atividade.
- **M3U:** aceita quebras de linha CR e CRLF mesmo entre blocos; analisa atributos sem criar objetos intermediários de expressão regular; limita a leitura ao orçamento de bytes e respeita o cancelamento.
- **Xtream:** aceita mapas de episódios por temporada; elimina duplicatas sem juntar episódios incompatíveis; aguarda o encerramento da consulta anterior da mesma série antes de reabri-la.
- **Reprodução:** ignora a posição antiga depois de um salto curto; acumula comandos rápidos de dez segundos; reconecta vídeos sob demanda com o relógio parado, sem mudar a política de TV ao vivo.
- **Atualização:** mostra progresso em MiB e percentual quando o tamanho é conhecido; permite cancelar a inspeção dos arquivos; prioriza a verificação manual sem repetir a consulta automática.

## 0.38.0 — Catálogo e retomada mais confiáveis

- Evita repetir trabalho do SQLite em buscas amplas pelos favoritos ou histórico.
- Lê linhas M3U completas diretamente do bloco, com menos alocações em catálogos grandes.
- Carrega, sob demanda, fontes Xtream que devolvem episódios em lista plana com temporada explícita; rejeita episódios associados a outra série.
- Volta a salvar a posição real depois de um salto ignorado ou impreciso, sem trocar o marcador durante pausa ou buffer.
- Tenta baixar novamente uma vez após falhas temporárias do GitHub, respeitando a espera informada e a validação do pacote.
- Exercita no teste Windows o cartão WPF com capa alternativa em cache e um cartão sem imagem, com a rede de imagens desativada.

## 0.37.0 — Capas em cache e estabilidade

- Reaproveita capas alternativas de séries em modo somente cache, sem consultar o provedor.
- Seleciona a página da busca alfabética antes de carregar favoritos e progresso, preservando filtros, ordem e desempate.
- Preserva categorias Xtream válidas mesmo quando a fonte envia registros duplicados sem nome.
- Reinicia o prazo de reconexão ao retomar com buffer ativo, sem contar o tempo em pausa.
- Permite cancelar a verificação SHA-256 da atualização sem desativar nenhuma checagem de integridade.

## 0.36.0 — Capas e categorias Xtream

Ao cancelar uma consulta de capa de série, o player libera a próxima tentativa sem esperar 90 segundos. O Xtream aceita listas de imagens nos campos de capa de canais, filmes e séries. A importação ignora IDs de categoria inválidos e usa a categoria informada no item quando disponível.

A leitura examina até 16 elementos por campo e mantém até oito alternativas distintas nos detalhes de série.

## 0.35.0 — Xtream Connection (CI pendente)

- Corrige concatenação SQL `ANDEXISTS` que bloqueou os dois testes de alternativas de capas na CI 49861314749 (344 aprovados, 2 reprovados).
- Testar conexão Xtream antes da importação: autenticação, status, validade, conexões e conta de teste quando informadas pelo provedor; timeout de 20 s e mensagens sem credenciais.
- API nativa recomendada por padrão em lista vazia, opção explícita de lembrar fonte com DPAPI no próprio diálogo; preservar escolha M3U explícita e impedir troca de modo legado/nativo sobre lista existente pelo formulário.
- Aceita autenticação JSON booleana além de 1; testes sintéticos da consulta de conta. CI Windows e aceite real pendentes.

## 0.34.0 — Series Artwork Fallback (CI pendente)

- Mantém o vínculo de identidade por series_id também quando o catálogo não contém cover; consulta campos alternativos de get_series_info sob demanda se o primeiro endereço não funcionar.
- Tenta até oito URLs de nível de série, rejeita identidade divergente, mantém consentimento HTTP, cache protegido e intervalo de repetição. Não importa episódios nessa consulta. Limite de duas consultas de detalhes simultâneas.
- Regressões sintéticas para ausência de capa, identidade divergente, cache e esquecimento da fonte. Aceite Windows e provedor real pendentes.

## 0.33.0 — Series Artwork Repair (CI pendente)

- Consulta dedicada a get_series, sem autenticação prévia redundante ou importação de episódios; categorias opcionais e entradas de ID/título inválidos ignoradas.
- Reparo explícito pode recuperar a mesma origem Xtream de URLs de episódios quando a fonte não foi lembrada, com autorização do usuário, confirmação por série e sem salvar nova fonte. Respeita consentimento HTTP.
- Conciliação conservadora de marcadores +/-, espaços e Unicode; mantém anos e recusa ambiguidades.
- Diagnóstico separado de séries recebidas, locais, associadas e endereços de capa; não equivale a imagens renderizadas. Teste de lista legada sem fonte incluído. Windows e provedor real pendentes.

## 0.32.0 — Priority Artwork & Metadata (CI pendente)

- Fila limitada de miniaturas compartilhadas por chave (URL, identidade e tamanho), com promoção de prioridade e cancelamento individual; trabalhos de rede iniciados têm prazo próprio. Limpeza invalida operações anteriores.
- Destaque e detalhe selecionado > busca > viewport > antecipação; preservados os limites 1/3 de concorrência.
- Capas não disparam consulta de episódios; sincronização de fundo pausa em detalhes, reprodução e janela minimizada, e restringe-se a correspondências durante a busca. Seleção de série pendente conserva vaga reservada.
- Miniatura persistente de 340 px pode ser reduzida e reaproveitada em linhas/modo econômico sem rede.
- Atualizar metadados nos detalhes: filmes consultam a fonte sem cache de metadados, séries atualizam índice nativo ou legado sem substituir episódios; sinopse/ano protegidos no SQLite. Mantém favoritos, chaves e histórico.
- CI e aceite com provedor real pendentes; não há resultado de testes local.

## 0.31.0 — Smart Catalog & Artwork Engine (CI pendente)

- Reconhece exportações Xtream `get.php` em novas listas com fonte lembrada e importa catálogo básico pela API nativa; listas M3U existentes mantêm suas chaves, favoritos e histórico.
- Índice persistente independente de capas de séries, associado ao `series_id` do provedor e ao título/categoria local; título único permite conciliar categorias diferentes, homônimos ambíguos permanecem sem atribuição.
- Recuperação automática de capas faltantes de listas M3U Xtream lembradas, com consulta somente de categorias e `get_series`, sem baixar episódios. Ação Reparar capas de séries no menu, sem reimportar mídia.
- Serviço comum CatalogArtworkService para home, galeria, pesquisa, detalhes e logos; preserva PosterLoader, limites, DPAPI e consentimento HTTP. Índice derivado invalidado ao trocar/esquecer a fonte.
- Testes sintéticos incluídos; compilação, CI e aceite com o provedor real pendentes.

## 0.30.0 — Artwork Recovery (validação pendente)

- CI 49795719374: transporte simulado JPEG/PNG e cache passaram; a galeria não encontrou as miniaturas de fixture. Corrigida a ordem de preparação do cache sintético e adicionada verificação prévia pelo carregador real, mantendo a validação visual obrigatória. Nova CI pendente.

- Ajuste após CI 49794217985: 338 testes, compilação e abertura passaram; a nova verificação da home falhou antes de confirmar que a prateleira estava visível. O teste agora rola até o cartão e verifica o Source, sem retirar a exigência. Adicionado teste de transporte HTTP 200 simulado para JPEG/PNG, decodificação e cache RAM/disco.
- Antecipação limitada de 160 px para pôsteres próximos ao viewport, prioridade aos visíveis, reagendamento pelo contêiner e binding explícito OneWay.
- Decodificação PNG materializada em uma única etapa com OnLoad e Freeze; contadores separados de cache e decodificação WPF. Nova CI pendente.

- O viewport passa a usar a área do contêiner de pôsteres e logos, inclusive quando a imagem ainda não tem Source ou dimensão própria. Reagenda ao mudar o tamanho.
- Uma nova consulta limitada após 60 s para imagens visíveis sem resultado, respeitando consentimento, cache negativo, concorrência e cancelamento.
- Diagnóstico sanitizado de falhas na fila de imagens; sem registrar URLs, títulos ou credenciais.
- Smoke WPF usa miniaturas sintéticas em cache e verifica carregamento automático na home e galeria sem rede. CI e confirmação do provedor no Windows pendentes.

## 0.29.0 — Player Experience (não testada)

- Build Windows x64 e publicação solicitados posteriormente, sem testes ou benchmarks; resultado ainda não confirmado.

- Indicador de buffer durante reprodução com atraso de 350 ms, evitando alternância visual em eventos breves; preserva indicação de abertura, pausa e reconexão.
- Estado inicial, título e mídia selecionada sincronizados antes da abertura no motor.
- Ícone e dica de som atualizados ao reproduzir, silenciar e ajustar volume.
- Atalhos F e M não alternam repetidamente ao manter a tecla pressionada.
- README inicial reorganizado com downloads separados e versões explícitas: código-fonte 0.29.0 e aplicativo publicado 0.26.0.
- Sem compilação, testes, benchmarks ou CI manual por solicitação do usuário. Não há pacote Windows 0.29.0 validado.

## 0.28.0 — Smart Viewport (não testada)

- Capas e logos de linhas, incluindo Continuar assistindo, compartilham o orçamento de concorrência com pôsteres e só são solicitados no viewport.
- Cancelamento de capas automáticas ao minimizar; retomada do destaque e do viewport ao restaurar a janela.
- Carregamento manual preserva imagens já obtidas e evita consultas redundantes.
- Consulta somente ao cache retorna sem disputar a fila de downloads após falha de cache.
- Cancelamento de consulta de galeria deixa de ser apresentado como erro de carregamento.
- Sem testes, compilação, benchmarks ou execução no Windows nesta entrega, por solicitação do usuário. Não há binário 0.28.0 validado.

## 0.27.0 — Polimento Purple Cinema (não testada)

**Sem compilação, testes ou validação no Windows.**

- Menus, dicas, barra de posição, seletores de lista e "Mais e configurações" no tema roxo; tipografia Segoe UI Variable quando disponível.
- Transições curtas e destaque dos pôsteres, desligados no modo econômico.
- Roda do mouse sobre prateleiras rola a página; Shift + roda rola a fileira.
- Capas em "Continuar assistindo", respiro para logos de canais, redução com mipmaps, suporte a GIF e leitura do cache em disco sem esperar downloads.
- Page Up/Down troca de canal, setas saltam 10 s em vídeos, volume visível e retomada HTTP do VLC.
- Favoritar e "Mostrar mais" preservam a posição da lista.
- Menos trabalho quando minimizado, pacote sem binários x86 e limpeza de versões antigas (mantém atual e anterior).
- Falhas não tratadas na interface deixam de encerrar o aplicativo.

## 0.26.0 — Atualização por seção e busca unificada

- A API Xtream lembrada pode atualizar TV, filmes ou séries separadamente. O catálogo e o índice FTS são restaurados em caso de interrupção, falha ou resposta vazia da seção.
- A biblioteca inclui séries ainda sem episódios sincronizados. Títulos ambíguos no mesmo grupo são omitidos das sugestões.
- A troca de conta ou servidor da API nativa lembrada orienta a criar outra lista para evitar associar históricos de provedores diferentes.
- Reprodução com validação da seleção após mudanças de catálogo e player externo opcional com confirmação por abertura. O programa externo pode ter acesso às credenciais do endereço.

## 0.25.0 — Mini-player, capas e retorno de versão

- Mini-player sempre visível com Ctrl+P, pausa, som e saída por Esc. Mantém a superfície de vídeo e a sessão LibVLC.
- Identidade do conteúdo na chave das miniaturas e na consulta de filmes. Evita reaproveitar a imagem de outra obra quando o provedor recicla endereços. O cache antigo será repovoado sob demanda.
- Consultas de favoritos começam pelos itens salvos, inclusive no Windows e em séries com episódios pendentes.
- Atualização com progresso, cancelamento e retorno local a uma versão verificada. Restaurar backup preserva o consentimento local para verificação de atualizações.
- CI com teste de rollback entre binários reais e atualização dos links do README depois da publicação.

## 0.24.0 — Biblioteca, reprodução e distribuição

- Abertura do SQLite fora da interface, pesquisa FTS cancelável com correção de grafia e sincronização de séries priorizada por seleção.
- Capas M3U/Xtream com validação de identidade, alternativas, miniaturas em cache e TMDB opcional por ID de filme.
- LibVLC sob demanda, parada assíncrona, canal anterior por Backspace e limite de reconexões.
- Verificação opcional ao abrir, validação contra o artefato da CI e ativação após resposta da nova janela. Instalador preserva o hash do manifesto no rollback. Publicação com consulta de tags corrigida e atestação GitHub.

## 0.23.0 — Capas integradas e atualizador GitHub

- Reagenda a fila de capas após importação e montagem das prateleiras; consulta de séries visíveis pode completar metadados faltantes; fallback de filmes Xtream explícitos mesmo sem fonte lembrada, na mesma origem, mediante consentimento. Persiste capa recuperada no SQLite protegido.
- Botão Atualizar pelo GitHub em Desempenho: consulta releases completas, compara versão, verifica SHA-256 e manifesto, instala lado a lado e reinicia sem remover dados. Sem assinatura digital; CI e aceite real pendentes.

## 0.22.0 — Correção de capas e compilação (15/12/2026)

- Oferta explícita de ativar capas na importação, incluindo HTTP somente após consentimento; M3U remoto resolve caminhos relativos sem herdar credenciais. Fallback VOD consulta campos de info, movie_data e raiz. Aceita compressão HTTP e identifica cliente de imagens.
- Corrige CS8999 da CI 0.21.1. Testes novos de compatibilidade e CI pendentes; não validado no provedor real.

## 0.21.1 — Testes e medições híbridas (15/12/2026)

- Testes de prioridade de busca, persistência, deduplicação, favoritos, histórico e progresso; benchmark sintético de 60 séries com latência artificial, ao lado do benchmark de 50 mil itens.
- Filtros de séries aplicados antes da agregação; resumo reconhece títulos sem episódios. CI e resultados numéricos ainda pendentes.

## 0.21.0 — Catálogo híbrido Xtream (15/12/2026)

- API nativa com fonte lembrada importa títulos de séries sem consultar episódios. SQLite mantém fila pendente, títulos, capas protegidas e estado de sincronização. Seleção tem faixa reservada e busca altera a ordem do próximo trabalho de fundo; pausa de fundo na reprodução.
- Importação sem fonte lembrada e M3U mantêm o fluxo anterior. Migração v10 e restauração v9/v10; posição ausente temporariamente preservada. CI, benchmark e aceite real pendentes.

## 0.20.1 — Importação Xtream com concorrência limitada (15/12/2026)

- Consulta de episódios em lotes de até três séries, preservando ordem, limite de catálogo e cancelamento.
- Falha cancela o lote e preserva rollback; contador de séries consultadas e orientação de M3U para importação rápida.
- Dois testes sintéticos de concorrência, ordem e falha; CI pendente. Sem medição no provedor real.

## 0.20.0 — Release Readiness (15/12/2026)

- Teste nativo de troca durante reconexão e abertura do executável instalado na CI; registro da espera cancelável antes de notificar consumidores.
- Reconciliação dos ZIPs aprovados ausentes e README com download 0.19.0 confirmado.
- Matriz de aceite P0 e protocolo de validação real. CI pendente; não é 1.0 estável.

## 0.19.0 — Distribution (15/12/2026)

- Instalador recusa destino dentro da origem, links/junções, caminhos inválidos e versão instalada inconsistente.
- Smoke de upgrade, instalação repetida, rollback nos dois sentidos, rejeição de adulteração e preservação do estado.
- Releases novas começam como rascunho e são publicadas após verificar os dois assets. README atualizado com ZIP aprovado e instrução de SHA-256. CI pendente; não há certificado de assinatura.

## 0.18.0 — Backup Library (15/12/2026)

- Pacote .lkolib de todas as listas, nomes e preferências, com snapshots SQLite, manifesto e SHA-256 por lista.
- Restauração validada em estágio isolado, como novas listas; opção separada de aplicar preferências sem alterar consentimento de rede.
- Limites de 64 listas/8 GiB totais/2 GiB por lista. Dois testes de restauração e adulteração. CI pendente.

## 0.17.0 — Live TV & Search (15/12/2026)

- Guia multicanal exclui filmes e séries; categorias correspondentes ao conteúdo elegível para EPG.
- Seleção do canal no guia inicia a reprodução, verificando identidade no catálogo ativo.
- Atalhos para atualizar lista e guia lembrados, reutilizando importação transacional e confirmação já existentes. Um teste de filtro do guia; CI pendente.

## 0.16.0 — Player Reliability (15/12/2026)

- Watchdog monotônico de abertura (30 s) e buffering contínuo (45 s), sem disparo na pausa, integrado às três reconexões existentes.
- Cancelamento de espera ao parar/trocar mídia; botão de nova tentativa após erro terminal. Mantém checkpoints e fallback de decoder.
- Três testes unitários novos; CI Windows pendente, sem ensaio real prolongado.

## 0.15.0 — Purple Cinema UI (15/12/2026)

- Pôsteres responsivos 2:3, preservando proporções da imagem e limite de colunas/virtualização. Títulos longos no destaque, margens compactas e formulário de importação rolável.
- Janela mínima menor e navegação Ctrl+1…5. Cinco casos novos de geometria e smoke WPF ampliado com três larguras lógicas. CI pendente, inspeção visual e DPI real pendentes.

## 0.14.0 — Fast Catalog (15/12/2026)

- Indexação FTS em lotes dentro da transação, com cancelamento entre lotes.
- Paginação padrão limita IDs antes de junções; índices de categoria e tipo. Consultas de séries simplificadas.
- Benchmark inclui galeria/busca de séries e dois testes de regressão. CI e medições pendentes; nenhum ganho presumido.

## 0.13.0 — Artwork Reliability (15/12/2026)

- Cache negativo limitado e temporário para evitar consultas de capas e detalhes que já falharam; não persiste em disco.
- Uma tentativa adicional em respostas HTTP transitórias selecionadas, respeitando prazo total e Retry-After curto. Diagnóstico de tentativas e supressão, sem URLs ou credenciais.
- Botão manual de capas limpa falhas temporárias. Oito casos de teste da política; CI pendente.

## 0.12.0 — Xtream VOD Info sob demanda (15/12/2026)

- Se a capa original falhar ou faltar, consulta get_vod_info apenas para filmes solicitados, com fonte Xtream lembrada compatível e identidade exata da URL.
- Complementa sinopse/ano na página de detalhes; cache temporário limitado, cancelamento, 15 s por consulta e até duas consultas simultâneas.
- Sete casos sintéticos de vinculação, HTTP e resposta. CI pendente; sem provedor real.

## 0.11.0 — Smart Artwork: compatibilidade de fontes (15/12/2026)

- Mais campos de capas M3U e Xtream JSON, caminhos relativos à raiz e URLs sem esquema na API, sem copiar query de autenticação.
- Atalho de configurações de capas na home e indicação explícita de bloqueio HTTP/consentimento. Mantém rede optativa, cache e limites existentes.
- Seis casos de resolução de URL e teste Xtream ampliado. CI pendente; sem teste com provedor real.

## 0.10.1 — Correção de galeria (15/12/2026)

- Binding unidirecional explícito na barra de progresso dos pôsteres, evitando escrita em propriedade calculada somente de leitura.
- Reagrupamento de pôsteres agendado após layout, sem ScrollIntoView durante SizeChanged.
- Smoke WPF com catálogo sintético preenchido, navegação Filmes/Séries, paginação e redimensionamento. CI pendente.

## 0.10.0 — Backup e distribuição local (15/12/2026)

- Backup consistente de lista ativa via SQLite, com credenciais ainda protegidas e marcador vinculado ao usuário. Restauração como lista nova, sem sobrescrever listas existentes.
- Instalação manual por usuário, pacote com manifesto SHA-256, diretórios versionados e retorno à instalação anterior. Sem atualização remota ou assinatura de distribuição.
- Três testes de backup e etapa de instalação no CI; validação pendente.

## 0.9.0 — Player & TV (15/12/2026)

- Barra de posição interativa em VOD, estado de buffering no cabeçalho, próximo episódio automático optativo e persistente.
- Agora/a seguir na TV ao vivo, atualizado a cada 30 segundos, com acesso ao guia do canal.
- Sete casos de teste de seek e preferência. CI pendente; sem teste visual do player.

## 0.8.0 — Purple Cinema detalhes (15/12/2026)

- Página integrada de filmes e séries com capa, dados reais, sinopse, progresso, favorito, seletor de temporada e episódios paginados.
- Atalhos de categorias na home, prateleira Minha lista combinada e filtros rápidos de favoritos por tipo.
- Três testes de composição de prateleira. CI e inspeção visual pendentes; janelas anteriores preservadas no código.

## 0.7.0 — Viewport e desempenho (15/12/2026)

- Capas da home e galeria consultadas apenas quando intersectam as áreas visíveis, com cancelamento e fila limitada; destaque prioritário.
- Faixas de exclusão de download por chave, reutilizando o cache existente; progresso por fase Xtream e timeout de inatividade de leitura separado do processamento.
- Sete casos de geometria de viewport. CI pendente; sem benchmark visual ou teste real de provedor.

## 0.6.0 — Xtream Native experimental (15/12/2026)

- Modo JSON opcional com autenticação, categorias, TV, filmes e episódios; mantém exportação M3U Plus.
- Respostas limitadas, streaming de arrays, proteção da fonte existente, sem redirects da API, cancelamento e rollback existentes.
- Identidade nativa por tipo e ID; recomenda-se lista separada ao mudar de M3U para JSON. Consulta de episódios sequencial por série; não promete ganho de velocidade. Três testes sintéticos novos; CI pendente.

## 0.5.0 — Xtream e capas sob demanda (15/12/2026)

- Conexão Xtream via exportação M3U Plus, senha mascarada, HTTP explícito e fonte lembrada opcionalmente via DPAPI existente.
- Galeria consulta automaticamente capas de contêineres realizados; cancela ao reciclar, mantendo botão manual e cache existente.
- Reutiliza PNG reduzido produzido pelo decoder para o cache em disco, evitando segunda codificação.
- Preserva a correção SQLite 0.4.3; CI 0.5.0 pendente. API JSON Xtream e aceite visual ainda pendentes.

## 0.4.3 — Liberação de recursos SQLite (15/12/2026)

- Descarte determinístico de comandos de inicialização, migração e consultas; conexões com falha de abertura são descartadas.
- Teste de regressão abre, consulta e exclui bancos sucessivamente sem retenção de handles.
- CI 0.4.2 falhou em limpeza de arquivo no Windows; 0.4.3 aguarda CI. Não afirmar causa definitiva de bloqueio.

## 0.4.2 — Importação e biblioteca mais eficientes (15/12/2026)

- Cache temporário de metadados protegidos por importação, limitado a 4 MiB, sem reutilizar proteção de URLs de reprodução.
- Consultas de favoritos, histórico, retomada e séries favoritas partem das tabelas menores.
- Aceita compressão HTTP gzip/deflate/Brotli; limite de leitura descomprimida preservado.
- Benchmark ampliado para metadados repetidos e consultas vazias. Dois testes adicionados; CI pendente.

## 0.4.1 — Correção de distribuição de capas (15/12/2026)

- Substituição de ImageSharp por SkiaSharp 3.119.4 (MIT), sem contornar a exigência de licença da biblioteca anterior.
- Preservados JPEG, PNG, WebP, limites de bytes/pixels e miniatura sem metadados. Testes de formatos adaptados; rejeição de decodificação parcial.
- CI 0.4.0: 195 testes aprovados, build Release bloqueado pela licença. CI 0.4.1 pendente.

## 0.4.0 — Compatibilidade de capas e logos (15/12/2026)

- Campos alternativos M3U e HTTP preservados em banco protegido; opção HTTP separada desativada por padrão.
- JPEG, PNG e WebP por assinatura, inclusive MIME genérico; miniaturas limitadas, primeiro quadro e sem metadados originais.
- Até quatro redirecionamentos validados, sem downgrade HTTPS; 4 MiB e 12 s por imagem.
- Logos na lista com cancelamento ao reciclar linhas. Todas as prateleiras consultadas, concorrência econômica preservada.
- Diagnóstico agregado sem URLs; sete novos casos de teste. CI pendente.

## 0.3.0 — Purple Cinema, integração visual do ZIP (15/12/2026)

- Menu superior responsivo, ações técnicas recolhíveis, estilos de seleção e foco.
- Pôsteres 2:3 com imagem, título sobre gradiente, progresso real e ações de detalhe/favorito acessíveis.
- Virtualização de linhas WPF com reciclagem, colunas adaptáveis e paginação existente de 50.
- Oito casos de teste de cálculo e agrupamento. CI pendente.

## 0.2.0 — Purple Cinema, descoberta (15/12/2026)

- Prateleiras horizontais com conteúdo real: filmes, séries agrupadas, favoritos, TV e recentes, navegação e setas.
- Destaque com capa da fonte e sinopse disponível; ação de detalhes de filmes.
- Consentimento persistente para capas automáticas, padrão desativado, com limites e cancelamento.
- CI da 0.1.0 aprovada; nova CI pendente.

## 0.1.0 — Purple Cinema, etapa 1 (15/12/2026)

Primeira versão semântica explícita centralizada. Versão de desenvolvimento, não release estável.

- Paleta cinematográfica roxa, recursos compartilhados, fundo abstrato, estados de interação, progresso e diálogos coerentes.
- Navegação compacta, Minha lista, busca e ferramentas técnicas recolhidas em Configurações.
- Pôsteres verticais com colunas determinadas pela largura, paginação de 50 e progresso real dos filmes.
- Prateleira Continuar assistindo com até 12 posições reais, sem rede ou URLs na consulta.
- Dois testes de consulta. CI pendente; não declarar release estável.
