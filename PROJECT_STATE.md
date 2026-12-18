# Estado do projeto (17/12/2026)

## Direção atual — séries, imagens e navegação

**0.42.0** — Navegação principal simplificada e recuperação da aba Séries. Episódios sem temporada/número reconhecível continuam disponíveis quando são o único conteúdo da seção ou categoria. A mesma página pode continuar visível durante uma nova consulta ou falha local, sem reutilizar conteúdo de outra lista ou seleção. A CI Windows verifica as jornadas WPF com dados sintéticos; teste com a lista autorizada do usuário permanece separado.

**0.41.0** — Primeira entrega da pesquisa: detalhes Xtream parciais não descartam episódios válidos, e homônimos ambíguos no catálogo legado não exibem temporadas misturadas. Pôster, fundo e miniatura são separados e há reparo pontual para séries nativas identificadas. Voltar dos detalhes restaura o ponto da galeria; o atalho de retomada usa o episódio salvo da mesma lista. O guia explica falhas sem apagar a programação anterior. A resposta parcial não reentra na fila automática; a ação de metadados não recupera episódios faltantes, que dependem de nova atualização da seção.

A suíte integrada teve 484 testes aprovados em Linux (.NET 10.0.405), e WPF/GallerySmoke compilaram para Windows sem avisos nem erros. Ensaio sintético da jornada em 277.420 entradas: 10,28 ms p50 e 14,68 ms p95 para obter os dados do primeiro episódio a partir da busca, 64,7 MiB de pico do processo inteiro. Não mede interface, reprodução, rede, Windows nem desempenho antes/depois. O ZIP depende da CI Windows; seguem pendentes os ensaios com provedor autorizado, hardware real, áreas não cobertas pelo retorno da galeria e diagnósticos completos de reprodução e imagens.

A [pesquisa comparativa](docs/COMPARATIVO-PLAYERS.md) gerou uma nova [ordem de entregas](ROADMAP.md) e [casos de aceite](docs/ACCEPTANCE.md). Na 0.40.0, uma amostra controlada reproduziu três lacunas: um episódio sem extensão derrubou a resposta inteira; apenas `info.backdrop_path` não forneceu imagem utilizável; e `episode.info.movie_image` não chegou como miniatura. Esses casos não foram confirmados na lista real. Os casos motivaram a implementação da 0.41.0; veja as lacunas e os testes acima.

## Versões entregues

**0.40.0** — Seis correções: reparo de capas sem perder alternativas válidas, cancelamento da busca SQLite, progresso M3U desde o primeiro item, temporadas salvas com fonte Xtream indisponível, indicador de buffering e versão visível. 458 testes unitários passaram no .NET 10.0.405/Linux; WPF e galeria compilaram para Windows sem avisos ou erros. Os cenários locais usam dados sintéticos. A [CI Windows](https://github.com/Kaihub12/LKO-PLAYER/actions/runs/50147648017) passou e o [ZIP oficial](https://github.com/Kaihub12/LKO-PLAYER/releases/tag/v0.40.0) foi publicado. O aceite com provedor real é separado e permanece pendente.

**0.39.0** — Dezoito melhorias em seis frentes: capas, busca, M3U, Xtream, reprodução e atualização. 429 testes unitários passaram no .NET 10.0.405/Linux; a aplicação WPF e a galeria compilaram para Windows sem avisos ou erros. No ensaio sintético de leitura e parser de 277.420 itens M3U em Linux, as alocações cumulativas caíram de cerca de 954 MB para 470 MB, sem mudanças na contagem ou checksum agregado do catálogo. Isso não mede pico de RAM, SQLite, rede nem o aplicativo no Windows. A [CI Windows](https://github.com/Kaihub12/LKO-PLAYER/actions/runs/50144621365) e o [ZIP oficial da 0.39.0](https://github.com/Kaihub12/LKO-PLAYER/releases/tag/v0.39.0) foram confirmados.

**0.38.0** — Cinco melhorias integradas e teste WPF de capa alternativa em cache. 386 testes unitários passaram no .NET 10.0.405/Linux, e a compilação cruzada da aplicação e da galeria WPF não teve avisos ou erros. Em um catálogo sintético de 277.420 itens, três buscas aquecidas por prefixo comum em uma página de 24 itens com 32 chaves deram mediana de 1.309 → 28 ms nos favoritos e 1.244 → 28 ms no histórico. Na leitura e análise de arquivo M3U com 277.420 entradas, as alocações cumulativas caíram 17,6%; a medição não inclui SQLite, rede ou pico de memória. [CI Windows](https://github.com/Kaihub12/LKO-PLAYER/actions/runs/50143037691) e [ZIP oficial 0.38.0](https://github.com/Kaihub12/LKO-PLAYER/releases/tag/v0.38.0) confirmados. Aceite com provedor real permanece pendente.

**0.37.0** — Cinco ajustes de capas, busca, Xtream, reprodução e cancelamento do atualizador. Base 348cb09f. 358 testes unitários passaram no .NET 10 em Linux; compilação cruzada WPF e pacote de teste Windows x64 passaram. [CI Windows](https://github.com/Kaihub12/LKO-PLAYER/actions/runs/50120723618) e [publicação](https://github.com/Kaihub12/LKO-PLAYER/actions/runs/50122101557) aprovadas; [ZIP oficial 0.37.0](https://github.com/Kaihub12/LKO-PLAYER/releases/tag/v0.37.0) confirmado. O aceite com catálogo autorizado real segue pendente.

**0.36.0** — Ao cancelar uma consulta de capa de série, o player libera a próxima tentativa sem esperar 90 segundos. O Xtream aceita listas de imagens nos campos de capa de canais, filmes e séries. A importação ignora IDs de categoria inválidos e usa a categoria informada no item quando disponível. Testes sintéticos adicionados para cancelamento e nova tentativa, deduplicação e importação com categoria inválida. SDK .NET indisponível localmente. Acompanhar CI Windows, publicação do ZIP e aceite com fonte autorizada. O README já oferece a 0.35.0.

**0.35.0 — Xtream Connection:** CI 49861314749 da 0.34.0 reprovada por `ANDEXISTS` em consulta SQLite de alternativas de capa (344/346 testes aprovados); espaço corrigido. Nova consulta de conta, diagnóstico sem segredos, opção de lembrar fonte no formulário Xtream, API nativa sugerida em listas vazias e proteção contra troca de formato sobre biblioteca existente pelo formulário. Testes sintéticos adicionados; nova CI, pacote oficial e validação com fonte real pendentes. A release oficial anterior permanece 0.33.0 até confirmação.

**0.34.0 — Series Artwork Fallback:** usuário relata que parte das séries agora carrega imagens, parte não. A 0.33.0 tem release e CI bem-sucedidas. Foi identificada ausência de fallback de URLs alternativas para séries identificadas; adicionados vínculo persistente por ID e consulta limitada dos campos de imagem de get_series_info, sem importação de episódios. Não resolve por si só homônimos ou conteúdo sem imagem válida no provedor. CI e aceite real pendentes; solicitar diagnóstico e exemplo de título se persistir.

**0.33.0 — Series Artwork Repair:** usuário informa que as séries seguem sem capas após as versões anteriores. Release 0.32.0 disponível; causa real ainda não confirmada. Removida dependência da importação geral para consultar get_series; reparo explícito pode usar origem de episódios se não houver fonte lembrada, sem alterar lista; conciliação conservadora e contagem de capas efetivas no índice. CI e reprodução do caso real pendentes.

**0.32.0 — Priority Artwork & Metadata:** sequência cumulativa da 0.31.0. Fila compartilhada por identidade e tamanho, prioridades de seleção/busca/viewport/antecipação, recuperação de miniaturas maiores em disco, consulta de episódios somente por seleção pendente ou sincronização de fundo controlada, atualização de metadados sem reimportação. A fonte HTTP continua dependente de consentimento. CI Windows e confirmação real pendentes; não declarar que todas as capas foram reparadas.

**0.31.0 — Smart Catalog & Artwork Engine:** implementação das cinco prioridades: reconhecimento de M3U Xtream, índice independente de capas, reparação de catálogo existente, associação por ID com conciliação conservadora de título/categoria e serviço unificado. Evidência do usuário: após recarga de 277.421 itens, filmes e logos aparecem, séries permanecem sem imagens. A recuperação não troca chaves antigas nem solicita episódios. Nova importação com fonte lembrada em lista vazia usa API nativa. Fonte M3U esquecida ou genérica não pode ser reparada por essa API; HTTP exige consentimento. CI e confirmação real pendentes; não declarar problema resolvido. Nenhuma credencial real publicada.

**CI 49795719374 (0.30.0):** 338 testes unitários, publish win-x64, abertura, transporte JPEG/PNG simulado e cache RAM/disco passaram. Teste da home falhou com 16 ausências no cache e zero erros de decodificação. Identificada inconsistência na fixture: a instância do cache do player era inicializada antes de outra instância gravar miniaturas, portanto seu índice não incluía as novas entradas. A preparação foi reordenada e o teste verifica uma miniatura do catálogo pelo carregador real antes da montagem WPF. Mantidas as exigências de renderização em home, filmes e séries. Nova CI e teste real do provedor pendentes.

**CI 49794217985 (0.30.0):** 338 testes passaram, LibVLC e benchmarks passaram, publish win-x64 e smoke de abertura passaram; teste da home excedeu 20 s antes de confirmar visibilidade da prateleira. ZIP não publicado. Ajuste: teste rola até o cartão real; teste separado de HTTP 200 simulado, JPEG/PNG, RAM e disco; área de antecipação 160 px, prioridade de visíveis, decoder PNG OnLoad/Freeze e diagnóstico detalhado. Nova CI pendente, não declarar capas resolvidas no provedor real.

**0.30.0 — Artwork Recovery:** diagnóstico realizado pelo usuário no Windows: 2.482 canais, 42.799 filmes e 6.930 séries na API, 15/15 amostras de imagens com HTTP 200. Não comprova todos os itens nem decodificação no WPF. Correção do viewport usa contêiner com área válida antes do Source; reagenda em SizeChanged, permite uma nova tentativa após 60 s e contabiliza falhas de processamento sem segredos. Preserva DPAPI, cache, consentimento HTTP, catálogo e histórico. Smoke com cache sintético incluído; CI e confirmação da correção com a conta real pendentes. Nenhuma credencial foi inserida no repositório.

> **Escopo vigente:** player pessoal/local, sem ativação, painel ou revenda. RF-05 foi retirado por decisão do usuário. O [ROADMAP.md](ROADMAP.md) prevalece sobre o escopo gerenciado da especificação original e sobre as pendências históricas deste arquivo.

**Build 0.29.0 solicitado** — Compilação Windows x64 e publicação por GitHub Actions, sem testes ou benchmarks nesta execução. Manifesto, SHA-256 e verificação de procedência mantidos. Resultado ainda não confirmado.

**0.29.0 (não testada)** — Player Experience: indicador de buffer com atraso visual de 350 ms durante reprodução, sincronização de estados e seleção, feedback de som, atalhos sem repetição e README reorganizado com downloads distintos. Sem compilação, testes, benchmarks ou CI manual por solicitação do usuário. Pacote Windows oficial continua na 0.26.0; aceite P0 permanece pendente.

**0.28.0 (não testada)** — Smart Viewport: orçamento compartilhado de capas e logos de linhas, cancelamento de capas automáticas ao minimizar e retomada do destaque, preservação de imagens na consulta manual e saída rápida no modo somente cache. Cancelamento de galeria não exibe erro. Sem compilação, testes, benchmarks ou execução no Windows por solicitação do usuário. Aceite P0 e pacote binário continuam pendentes.

**0.27.0 (não testada)** — Polimento visual, capas, navegação, controles e limpeza de versões antigas. Não houve compilação, testes, benchmarks nem validação no Windows. Ver CHANGELOG.

**0.26.0** — Atualização independente de TV, filmes e séries da API Xtream nativa lembrada. A troca de seção e do respectivo índice FTS ocorre em uma transação. A busca global passou a incluir títulos pendentes. Reprodução externa opcional, com aviso sobre dados na linha de comando. Ao mudar de conta ou servidor, use uma nova lista. O bloqueio automático depende de a fonte nativa anterior ainda estar lembrada.

**Validação local** — Debian x64 com SDK .NET 10.0.405, 338 testes aprovados e compilação cruzada Release de GallerySmoke e WPF sem avisos. Inclui consultas HTTP simuladas por seção, rollback por falha e cancelamento, isolamento de contas e validação dos argumentos do player externo. PlaybackSmoke com LibVLC local passou em MP4, TS e HLS sintéticos, com retomada em 7 s, 20 trocas (p95 de 213 ms), cancelamento e fallback.

**Última publicação conferida** — [0.25.0](https://github.com/Kaihub12/LKO-PLAYER/releases/tag/v0.25.0), [CI Windows](https://github.com/Kaihub12/LKO-PLAYER/actions/runs/49766699111) e [publicação](https://github.com/Kaihub12/LKO-PLAYER/actions/runs/49767494847) aprovadas. Passaram 314 testes, reprodução sintética, transições WPF do mini-player sem vídeo e rollback de binários reais pelo PowerShell. SHA-256 do ZIP idêntico ao do artefato. README atualizado pelo workflow.

**Pendências** — Confirmar a 0.26.0 no Windows, player externo real, reprodução em PiP, atualização integrada entre instalações, provedores, TMDB, GPU, DPI e oito horas no hardware alvo. As entradas abaixo registram as respectivas versões. Consulte [ROADMAP.md](ROADMAP.md) para o escopo.

## Inicialização no Windows

- Adicionado Abrir.cmd para detectar SDK antigo e oferecer instalação via WinGet com confirmação. O pacote do CI inclui o iniciador e abre diretamente o executável.
- No Linux, os 17 testes passaram e a publicação Release autônoma win-x64 terminou com sucesso. Verificada a presença de Desktop.App.exe, CoreCLR, SQLite e LibVLC x64.
- O GitHub não retornou execuções para dcb60f0. O novo fluxo verifica abertura, resposta e encerramento da janela antes de disponibilizar o artefato. Ainda falta confirmar o resultado no Windows, testar o iniciador em um PC com SDK 8 e reproduzir mídia real.


## Interface e biblioteca

- O print enviado confirma que a versão anterior abriu a janela inicial no Windows. A versão atual separa início, catálogo, editor de lista e reprodução. A ilustração vetorial é local. A tela inicial usa os totais do catálogo e o último canal, sem armazenar endereços adicionais.
- Os testes de resumo cobrem lista vazia, conteúdo, favoritos, histórico, limpeza e canais removidos na reimportação. Os 19 testes passaram no Linux. Pacote win-x64 gerado com o SDK 10.0.405.
- A prévia no README simula a área útil do print fornecido. Conferir a renderização nativa no Windows, especialmente campos de busca, seletores, teclado, redimensionamento, retorno do player e tela cheia. O vídeo real e a proteção DPAPI continuam pendentes de validação.

## Exclusão de listas

- O lápis abre a edição do nome e a opção de excluir a lista ativa. A confirmação identifica a lista e começa com o foco em Cancelar.
- A inicialização seleciona a primeira lista existente. Só cria a Lista 1 se nenhuma restar. Uma consulta antiga não recria o banco excluído.
- Sete casos novos passaram. Cobrem remoção da primeira e da última lista, isolamento de favoritos e histórico, números inválidos, leituras concorrentes, arquivo M3U original e falha ao abrir a próxima lista. A compilação cruzada terminou sem avisos ou erros e a publicação autônoma Release win-x64 foi gerada no Linux.
- O GitHub não retornou execuções do CI para 8f707b7. Falta confirmar no Windows o foco inicial em Cancelar, o atalho Esc, a seleção após excluir e o comportamento ao reiniciar. O escopo do Word continua pendente de conferência.


## Retomada de vídeo

- O banco passou para a versão 2. A posição e a duração em milissegundos usam a chave do item na lista. A tabela de progresso não contém o endereço do vídeo. A limpeza do histórico inclui o progresso, e uma reimportação descarta chaves ausentes ou duplicadas.
- A tela inicial e o catálogo mostram o progresso. A barra de reprodução oferece voltar ao início. O fim natural de um vídeo reconhecido remove a posição e retorna ao início. Transmissões continuam sujeitas às tentativas de reconexão.
- Foram executados 49 testes em Linux, dos quais 23 são novos. Os novos casos cobrem migração, persistência, isolamento, reimportação, classificação, duração, saltos, reconexão e reinício. A compilação cruzada e a publicação autônoma Release win-x64 passaram.
- Teste de integração local em Linux com LibVLC 3.0.24, motor real, SQLite e MP4 H.264 de 16 segundos gerado com FFmpeg e servido por HTTP local. O teste pausou e salvou aos 7.000 ms, reabriu o vídeo e retomou aos 7.000 ms. Houve um único evento de término e nenhuma reconexão. Esse teste usou uma saída de vídeo em memória, sem WPF.
- O reconhecimento de vídeo usa o caminho da mídia. Fluxos sem identificação de VOD continuam tratados como transmissão. Para evitar retomar perto do fim, a posição deixa de ser salva nos últimos 5 segundos ou 5% do vídeo, o que for menor.
- O GitHub não retornou execuções de CI para b3d4bc5. No Windows ainda é preciso validar o controle de tempo, a retomada após reiniciar o aplicativo, a limpeza do histórico durante a reprodução, a troca de lista e transmissões ao vivo. A especificação original permanece indisponível no ambiente.

## Conferência da especificação e início do EPG (15/12/2026)

- A especificação original v1.0 de 14/12/2026 foi localizada na biblioteca do usuário e consultada integralmente (13 páginas). A estimativa histórica do README não corresponde à cobertura integral: RF-01 implementado parcialmente; RF-02 e RF-03 parciais; RF-04 iniciado; RF-05 não implementado; RF-06 e RF-07 parciais; RF-08 não validado. M0–M2 ainda exigem aceite; M3–M5 não concluídos.
- CI Windows do commit 3fe84a9: testes unitários, publicação win-x64, abertura da janela responsiva, fechamento e upload aprovados na execução https://github.com/Kaihub12/LKO-PLAYER/actions/runs/49590390105. Artefato disponível no momento da consulta. Isso não comprova reprodução WPF, DPAPI, GPU, DPI ou desempenho em hardware real.
- RF-04/T03: adicionados parser XMLTV com gzip, DTD proibido, limite de 32 Mi caracteres após expansão e 200 mil registros; datas completas em UTC, registros inválidos contabilizados, associação por ID explícito e fallback de nome sem acento somente quando não há ID, ambiguidades sinalizadas e consulta atual/próxima preservando sobreposições. Fixtures exclusivamente sintéticas nos testes.
- Testes novos de domínio escritos; não executados localmente por ausência do SDK .NET e acesso direto à rede. CI Windows desta alteração é o próximo gate. Não há ainda importação pela interface, persistência SQLite do EPG, vínculo com tvg-id persistido, retenção, atualização HTTP/ETag nem grade WPF. Não declarar RF-04/T03 integralmente concluídos.
- Próxima entrega: preservar tvg-id explícito no catálogo com migração, persistir e consultar snapshot EPG por lista, importar XMLTV local com cancelamento e exibir atual/próximo; depois grade, atualização e retenção. Pendências de escopo adicionais: faixas áudio/legenda, classificação TV/filmes/séries, cache, modo econômico, perfis, API/painel/ativação, instalador assinado, atualização segura e matriz T01–T11 com benchmarks e licenças.

## Persistência e interface inicial do EPG (15/12/2026)

- CI Windows da main 5b4bef1 concluída com sucesso: https://github.com/Kaihub12/LKO-PLAYER/actions/runs/49595170814. A suíte anterior, publicação e smoke test WPF passaram.
- RF-04: migração SQLite v3 transacional preserva catálogo, favoritos, histórico e progresso; novo tvg_id explícito sem alterar a chave histórica. Listas antigas exigem reimportação para obter o ID; até lá o vínculo usa nome único. Snapshot EPG isolado por lista, substituição transacional, índice de horário, retenção na importação de 24 h passadas e 7 dias futuros, rejeição de guia sem programação no período. A consulta atual/próxima não escolhe IDs ou nomes ambíguos.
- Interface: importação local XMLTV/gzip com confirmação, limite de arquivo 50 MB e cancelamento cooperativo; botão EPG nas linhas do catálogo consulta horários locais e alerta sobre ausência ou ambiguidade. Nenhum caminho de origem ou credencial do guia é persistido. O limite de expansão do parser permanece 32 Mi caracteres.
- Seis testes de integração SQLite adicionados (migração v2, preservação de chave, isolamento/reabertura/retenção, ambiguidade, rollback, exclusão). Sem SDK .NET local ou DNS direto para GitHub no ambiente atual; a validação desta mudança será pela CI Windows disparada na main. Interação visual do diálogo, cancelamento durante processamento, grade de horários, limpeza periódica, importação HTTP/ETag e atualização programada continuam pendentes; RF-04 não está completo. Testes em hardware real e demais requisitos da especificação seguem pendentes.

## Grade de programação por canal (15/12/2026)

- RF-04: botão EPG abre janela WPF com grade de seis horas por canal, navegação de períodos, retorno ao horário atual, paginação de 100 itens e descrição real selecionada. Exibe também atual/próxima, ausência de guia e associação ambígua. Consultas fora da UI e resultados obsoletos descartados; horários locais com deslocamento explícito.
- A consulta SQLite inclui programas que intersectam o intervalo semiaberto, preserva sobreposições, ordena por horário/título/rowid e limita tamanho e duração das páginas. Compartilha a resolução de identidade com a consulta atual/próxima. Três novos testes cobrem limites, paginação, associação e isolamento.
- A especificação original v1.0 consultada anteriormente continua sendo a referência. A CI Windows 49597373551 do commit 8a56128 estava em execução ao iniciar esta entrega. Sem SDK local; testes da grade dependem da nova CI. Falta validação visual e interação da janela em Windows, grade simultânea de canais, importação HTTP/ETag, atualização periódica e expurgo periódico. RF-04 segue parcial.

- Evidência adicional desta execução: a consulta SQL da grade foi reproduzida em SQLite local via Python, com 3 verificações aprovadas (interseção de intervalos, exclusão dos limites, ordenação e paginação). Não substitui os testes .NET. CI anterior 49597373551: Set up job; Run actions/checkout@v4; Run actions/setup-dotnet@v4; Run dotnet test tests/Unit; Run dotnet publish src/Desktop.App -c Release -r win-x64 --self-contained -o out; Verificar abertura do pacote Windows x64. CI da grade: https://github.com/Kaihub12/LKO-PLAYER/actions/runs/49597805719, status in_progress, conclusão ainda indisponível. Não foram verificadas interações da nova janela em Windows.

## Importação EPG remota (15/12/2026)

- CI Windows 49597373551 (8a56128) e 49597805719 (dc6e13d) concluídas com sucesso: testes .NET, publicação win-x64, smoke test de abertura/fechamento e upload. Evidência: https://github.com/Kaihub12/LKO-PLAYER/actions/runs/49597805719. Ainda não valida interação na grade ou reprodução real WPF.
- RF-04: importação manual de XMLTV por HTTP/HTTPS e arquivo local unificada; seleção de fonte com campo remoto oculto, limite de 50 MB na leitura, 30 s de timeout de download, cancelamento, detecção gzip por assinatura, no máximo cinco redirecionamentos sem downgrade HTTPS. Sem persistência de URL, cookies ou mensagens de exceções de transporte na interface; falhas preservam snapshot anterior. Edição/exclusão da lista bloqueada enquanto a importação está ativa.
- 14 casos de teste adicionados com transporte simulado e arquivo temporário: XML/gzip, fontes inválidas, redirecionamento relativo/downgrade/loop, tamanho, cancelamento, HTTP 401/403/404 e leitura local. Sem SDK .NET local e sem DNS para GitHub, confirmados nesta execução; testes serão executados pela CI Windows da nova alteração. Não se afirma validação nativa da nova interface. Próximo: fonte persistente protegida por DPAPI, ETag/Last-Modified, sincronização 6–12 h e expurgo periódico; grade multicanal e demais RF pendentes. Especificação v1.0 já consultada integralmente é a referência.

## Sincronização EPG e retenção (15/12/2026)

- CI Windows do commit 8e9dd4e concluída com sucesso (testes, publish, smoke test e artefato): https://github.com/Kaihub12/LKO-PLAYER/actions/runs/49598789370.
- RF-04: migração SQLite v4 com fonte remota opcional e validadores ETag/Last-Modified cifrados via ISecretProtector (DPAPI CurrentUser no desktop). Snapshot e configuração são gravados na mesma transação; revisão impede resposta antiga de sobrescrever configuração modificada. Importações locais ou remotas sem opção de salvar removem fonte automática. Desativação mantém programas.
- Atualização automática da lista ativa a cada 8 h com checagem a cada ~30 min enquanto o desktop estiver aberto; botão para atualizar fonte salva agora. Requisições condicionais somente ao recurso exato, 304 mantém guia, sem downgrade HTTPS. Expurgo de 24 h passadas/7 dias futuros nas checagens. Sem dados de provedores reais. Sem sincronização de listas inativas ou com o app fechado; erro automático silencioso, tentativa posterior.
- Cinco casos novos de teste cobrem validadores, redirecionamentos, persistência protegida com dublê, isolamento, intervalo, 304, expurgo e concorrência. Não equivalem a teste DPAPI nativo. CI nova pendente; ambiente sem SDK local. Especificação original v1.0 permanece referência. Falta validação visual/funcional Windows, grade multicanal, métricas, demais RF.

## Grade multicanal (15/12/2026)

- CI Windows do commit a2574dd aprovada: https://github.com/Kaihub12/LKO-PLAYER/actions/runs/49599564643 (testes, publicação, smoke test e artefato).
- RF-04: nova janela Guia de TV com linha do tempo proporcional de 3 h, navegação temporal, filtros nome/categoria/favoritos, paginação de 20 canais, detalhes reais do programa e faixas de sobreposição. Consulta SQLite em snapshot único, reutiliza programas de IDs compartilhados, limita 50 programas/canal, sinaliza ausência/ambiguidade/truncamento. Sem URLs na consulta. Sincronização automática suspensa enquanto a grade modal está aberta.
- Três testes novos: filtros/paginação/isolamento/vínculo, limite/cancelamento, recorte e sobreposição de intervalos. CI da nova versão ainda não executada ao escrever; sem SDK local. Falta validação visual da grade em Windows, DPI e benchmark com 50 mil itens; não declarar RF-04 integralmente validado. Sincronização das listas inativas, teste DPAPI nativo e demais RF continuam pendentes. Especificação original v1.0 consultada anteriormente permanece referência. Próxima entrega: classificação TV/filmes/séries e filtros RF-02.

## Separação da biblioteca (15/12/2026)

- RF-02: classificação conservadora de TV, filme, série e desconhecido; tipo explícito M3U, caminho convencional e categoria, sem inferir pelos parâmetros de acesso. Chave histórica preservada. Migração SQLite v5 baseada nas categorias antigas, sem descriptografar URLs, com índice de tipo. Filtros combináveis de busca, categoria, favoritos, recentes e tipo; seções laterais independentes e acesso a todos os itens.
- 10 casos novos (7 de classificação e 3 de parser/SQLite). Agrupamento de séries/temporadas, imagens e metadados enriquecidos ainda não implementados. Não há classificação garantida para listas sem metadados.
- CI anterior da grade multicanal 49600435538 estava em execução no início desta entrega; https://github.com/Kaihub12/LKO-PLAYER/actions/runs/49600435538. CI da nova versão pendente; sem SDK local. A especificação v1.0 previamente consultada permanece referência. Falta validar navegação WPF, benchmark e os demais requisitos.

- Evidência posterior: CI Windows da grade multicanal 49600435538 concluída com sucesso em todas as etapas (testes, publicação, abertura e upload). Revisão estática da nova classificação identificou três expectativas de igualdade antigas de ChannelRow/LibrarySummary que precisam incluir MediaKind.Live para a categoria TV; corrigidas neste commit complementar. A suíte da classificação ainda depende da CI. Nenhum teste foi declarado executado localmente.

## Seleção de áudio e legendas (15/12/2026)

- RF-03: menu Áudio / CC na barra de reprodução consulta as faixas reais do LibVLCSharp, marca a seleção atual e permite trocar áudio, legenda e desativar legendas. IDs nativos validados novamente antes de selecionar; geração da mídia impede aplicar uma opção antiga após troca/reconexão. Menu indisponível durante abertura/erro/reconexão e sem dados inventados. API conferida na documentação VideoLAN: https://docs.videolan.me/libvlcsharp/api/LibVLCSharp.Shared.MediaPlayer.html.
- Cinco casos unitários adicionados para IDs não sequenciais, duplicidades, desativação, ausência e rótulos limitados. Testes .NET da nova alteração pendentes na CI Windows; SDK local indisponível. A classificação da biblioteca (05c1210) estava em execução na CI 49601036650 ao iniciar. Falta reproduzir mídia autorizada com múltiplas faixas em Windows, validar menu WPF e reconexões. Não há persistência de idioma preferido nem legenda externa. A especificação original v1.0 previamente consultada segue referência. Próximos: agrupamento de séries, modo econômico e demais RF.

- Evidência posterior: CI 49600950297 da classificação inicial falhou com 4 casos (99 aprovados de 103) por expectativas antigas de MediaKind.Unknown em itens TV agora Live; logs confirmam a divergência. O commit corretivo 05c1210, CI 49601036650, passou na suíte de testes, publish Windows x64 e smoke test. CI de faixas: https://github.com/Kaihub12/LKO-PLAYER/actions/runs/49601379683; conclusão ainda pendente no momento da consulta.

## Organização de séries (15/12/2026)

- CI Windows 49601379683 (dab6a26) e 49601036650 (05c1210) concluídas com sucesso, incluindo testes, publicação win-x64, smoke test e artefato. https://github.com/Kaihub12/LKO-PLAYER/actions/runs/49601379683.
- RF-02: índice SQLite v6 para episódios reconhecidos por padrões explícitos S01E02 e 1x02, sem acessar URLs na migração. Mantém chave, favorito e progresso originais; índice reconstruído atomicamente na importação. Agrupa por título exato e categoria para evitar misturar versões. Itens sem padrão permanecem na lista normal. Janela de títulos/temporadas/episódios, busca, páginas de 50 títulos e 100 episódios, ordem numérica e reprodução no player existente.
- Onze casos de teste adicionados: 8 de reconhecimento, agrupamento/ordem/progresso/isolamento/reimportação, paginação e migração v5. SDK .NET não encontrado no ambiente local; CI nova pendente. Não validada interação real WPF, nem agrupamento por identificadores específicos de provedor, imagens/metadados ou preferência de áudio. Especificação v1.0 previamente consultada permanece referência. Próxima prioridade: modo econômico, cache e configurações de reprodução.

## Correção de importação de listas grandes (15/12/2026)

- CI da organização de séries b678678 aprovada: https://github.com/Kaihub12/LKO-PLAYER/actions/runs/49604628061.
- Relato de lista acima de 50 MB: limite M3U ampliado de 50 MiB/100 mil itens para 256 MiB/250 mil itens; processamento incremental de bytes por linha, sem buffer integral nem arquivo temporário com credenciais. Limite de 1 MiB por linha, prazo de leitura 5 min, UTF-8 com fallback Latin-1 por linha. Reutilização de comando SQLite preparado e cancelamento cooperativo com rollback. Itens interpretados ainda ficam em RAM. EPG não alterado.
- Quatro testes novos (arquivo sintético >50 MiB, limites, Latin-1, cancelamento). Não usados dados de provedores. CI nova pendente, sem SDK local; desempenho e consumo de memória com listas reais grandes ainda não medidos.

## Importação direta de catálogos muito grandes (15/12/2026)

- CI Windows 49606773040 do commit 39a71bf aprovada. Novo relato: fonte ultrapassa 250 mil itens. Limite M3U ampliado para 2 milhões de itens e 1 GiB; EPG inalterado. Parser incremental retorna cada item, importador desktop grava diretamente em transação SQLite e reaproveita comandos de canais/episódios. Não materializa lista inteira em RAM. Progresso a cada 2 mil itens; cancelamento e erro fazem rollback, inclusive falha tardia de leitura. Prazo de dois minutos por leitura e resposta HTTP inicial, sem limite total de tempo. Fechamento solicita cancelamento.
- Três novos testes: 250.001 itens via fluxo sintético, rollback em falha tardia e gravação de índice de série, cancelamento após item gravado. CI pendente; SDK local indisponível. Sem dados reais de provedores. Limites não representam benchmark comprovado de 2 milhões; desempenho, espaço em disco e memória em hardware real ainda precisam ser medidos.

## Interface de carregamento da importação (15/12/2026)

- CI Windows do commit c55b4d0 aprovada: https://github.com/Kaihub12/LKO-PLAYER/actions/runs/49607518071.
- Nova barra com gradiente laranja, animação contínua quando o tamanho é desconhecido ou durante finalização, transição suave de percentual baseado nos bytes lidos quando Content-Length/tamanho local é conhecido. Contador de itens, volume lido, estado e cancelamento com rollback. Não exibe percentual fictício; limita leitura a 99% até fase final. Campo da fonte oculto durante importação. Atualizações de bytes limitadas a cerca de 5/s; sem dependências novas.
- Novo teste para progresso real de bytes, total e fase final. CI da nova alteração pendente; não validada animação visual no Windows real. Limites e desempenho da importação de dois milhões de itens permanecem sem benchmark de hardware real.

## Correção da navegação de séries (15/12/2026)

- Relato visual: episódios repetidos na seção Séries e EPG em conteúdo VOD. Grade padrão de títulos agrupados (3 colunas, 50 por página), pesquisa e categoria, navegação direta ao título selecionado na janela de temporadas, alternativa de episódios avulsos. Favoritos e recentes continuam individuais; não há capas fictícias. Barra lateral ligeiramente mais larga e compacta. EPG individual oculto em filmes/séries. Teste adicional do padrão S1 E1 e 4 casos de visibilidade EPG. CI anterior fdb1afd em execução ao iniciar; nova CI pendente; sem SDK local e sem inspeção visual real da nova interface. Catálogo existente preservado, sem reimportação.

## Galeria VOD e capas da fonte (15/12/2026)

- CI Windows fdb1afd concluída com sucesso: https://github.com/Kaihub12/LKO-PLAYER/actions/runs/49609525731. CI da correção de séries 49609927679 em execução ao iniciar. Especificação original v1.0 relocalizada e consultada (RF-02 e RF-06).
- RF-02: galeria paginada de filmes e séries, cartões com capa neutra, título e informação real; filmes preservam filtros favoritos/recentes/categoria/A–Z e reprodução direta. SQLite v7 armazena tvg-logo HTTPS protegido por ISecretProtector, sem URLs nas linhas de consulta. Download opcional com confirmação, só JPEG/PNG, sem redirecionamentos/cookies/credenciais padrão, limite 3 concorrentes, 2 MiB, 8 s por imagem e miniatura reduzida. Não cria cache em disco. Reimportação necessária para recuperar metadados descartados anteriormente. Sem capas inventadas.
- Sete casos novos de teste (seis endereços, parser/persistência/paginação/isolamento). SDK local indisponível; CI nova pendente. Não validada interface visual e decodificação nativa de imagens reais. HTTP e redirecionamentos de capas não suportados nesta etapa. Próximos: modo econômico e cache de imagens limitado, validação de DPI, demais RF.

## Modo econômico e cache em memória (15/12/2026)

- CI Windows 49609927679 da correção de séries concluída com sucesso. CI 49610369600 da galeria tinha testes unitários aprovados e publicação em andamento ao consultar: https://github.com/Kaihub12/LKO-PLAYER/actions/runs/49610369600. Especificação v1.0 consultada novamente, seções 6.3, 10.1, 10.2 e 11.
- RF-06: janela Desempenho com escolha persistente Normal/Econômico e limpeza manual. Modo econômico: barra de importação estática (incluindo espera indeterminada), miniaturas com maior dimensão limitada a 160 px vs 340, 1 download por lote vs 3, cache LRU em memória de 6 MiB vs 24 MiB estimados. Cache thread-safe com hash SHA-256 da URL e dimensão, não guarda endereço em texto na chave. Libera referências dos cartões ao sair da galeria. Cancelamento de lotes em navegação e mudança de modo; sem prévias de vídeo e sem alteração do decoder/resolução. Limite global de 3 downloads; solicitações antigas canceladas podem ainda estar encerrando. Cache em disco de 300 MB, benchmark, configuração de decoder e atualização assinada continuam pendentes.
- Quatro novos testes de política, descarte LRU, substituição/cota e persistência/fallback. Revisão estática e CI nova pendente; ambiente local sem .NET e sem resolução DNS do GitHub. Não há medição real de CPU/RAM nem validação visual do modo econômico no Windows; T06 e T07 ainda abertos. Sem dados de provedores.

## Revisão de escopo (15/12/2026)

- Decisão do usuário: aplicativo próprio/local, sem ativação. Removidos do backlog obrigatório painel, revenda, licenças/ativação remotas, marca gerenciada, multiempresa, servidor de contas, cobrança e validações exclusivas dessas funções. Manter apenas recursos locais e conectividade necessária às fontes autorizadas. Original v1.0 não alterada; roadmap revisado prevalece.
- P0: CI e correções, experiência de streaming, biblioteca e EPG, desempenho/cache, player, privacidade local, instalador e atualização segura, testes reais Windows. P1/P2 locais opcionais, sem bloquear a conclusão do núcleo. Não há novo código ou teste de execução nesta revisão documental.

## Cache persistente de capas (15/12/2026)

- CI Windows 49610891663 (ccf355c) concluída com sucesso, incluindo testes, publicação win-x64, smoke e artefato: https://github.com/Kaihub12/LKO-PLAYER/actions/runs/49610891663. AGENTS, ROADMAP e PROJECT_STATE consultados; escopo exclusivamente local mantido. Especificação v1.0 localizada novamente, seção 6.3 recomenda cache de 300 MB.
- RF-06 local: cache de miniaturas PNG em disco com limite de 300 MB normal / 60 MB econômico (escolha de engenharia), chave hash de endereço e tamanho, LRU por data de acesso, escrita temporária e limite por entrada de 1 MiB. Somente imagens reduzidas, sem copiar metadados da origem. Reaproveitamento automático local ao abrir galeria; rede continua mediante confirmação. RAM 24/6 MiB, limpeza manual de ambas as camadas, exibição de ocupação e redução de cota ao mudar de modo. Sem alteração de catálogo, URLs ou favoritos. Cache descartável; falhas de I/O não impedem download/reprodução.
- Quatro testes de persistência, LRU/cota, chaves/limites e substituição. Revisão estática concluída, CI da alteração pendente. Ambiente local sem SDK .NET e sem resolução DNS GitHub. Limitações: cache pressupõe uma instância ativa, sem TTL/ETag, miniaturas podem ficar desatualizadas, arquivos temporários órfãos após interrupção abrupta ainda precisam de limpeza; teste real de WPF/PNG e benchmark pendentes. Próximos: favoritos nas galerias, detalhes e próximo episódio, configurações de reprodução. Sem dados de provedores.

## Favoritos de filmes e séries nas galerias (15/12/2026)

- AGENTS.md, ROADMAP.md e PROJECT_STATE.md conferidos; especificação v1.0 localizada, RF-02 exige favoritos e filtros. CI do cache ea3de43 (49611746373) ainda em execução ao iniciar. Sem SDK .NET local; git ls-remote falha por DNS neste ambiente.
- Estrela independente da ação de reproduzir/abrir série, atualização assíncrona, estado visual e filtro de favoritos. Séries agrupadas podem ser favoritadas por título exato e categoria, em tabela local separada dos episódios; preservação na reimportação e isolamento entre listas. A tabela é criada idempotentemente na migração de séries, sem alterar colunas existentes. A tela geral Favoritos segue listando itens individuais; títulos favoritos ficam em Séries > Favoritos. Nenhum dado de provedor publicado.
- Três testes novos de favoritos de série, isolamento, reimportação, ausência e paginação. CI nova pendente e interação WPF não validada. Próximos: próximo episódio, detalhes e configurações de reprodução. Não declarar RF-02 validado por completo.

## Próximo episódio (15/12/2026)

- AGENTS.md, ROADMAP.md e PROJECT_STATE.md conferidos; especificação v1.0 encontrada na biblioteca e RF-02/RF-03 consultados anteriormente. CI Windows do cache ea3de43 (49611746373) concluída com sucesso; CI dos favoritos 49612091586 em execução ao iniciar.
- Consulta de próximo episódio por identidade atual ID/chave, título e categoria exatos, ordenação numérica temporada/episódio; não mistura listas, filmes ou versões e não escolhe sucessor ambíguo. Botão no player e confirmação após fim natural do VOD reconhecido; consulta assíncrona, rejeita resultado atrasado após troca, não inicia reprodução automaticamente. Reutiliza player, histórico e progresso existentes. Decisão: navegar ao próximo disponível, sem inventar episódios ausentes.
- Quatro testes de sequência, mudança de temporada, isolamento, ambiguidade, reimportação, progresso e nomes sem numeração. Ambiente local verificado: dotnet ausente e DNS do GitHub indisponível; CI nova pendente. Fim natural ainda depende da política VOD por URL existente; testar transição real no Windows e classificação explícita de VOD em etapa posterior. Próximos: detalhes e configurações de reprodução. Nenhuma credencial ou fonte real utilizada.

## Correção da consulta do próximo episódio (15/12/2026)

- CI dos favoritos 3989905 (49612091586) concluída com sucesso. CI 400fca1 (49612501794) falhou: 150 aprovados, 4 falhas, todos em NextEpisodeTests com SQLite Error 1 near series_episodes. Causa: concatenação de literais raw C# sem separadores entre a CTE, ChannelSelect e JOIN, formando c.keyJOIN.
- Corrigidos os dois separadores explícitos na consulta. Reproduzido o erro original e verificadas 8 asserções da SQL corrigida com SQLite 3.46.1 local (sequência, temporada, favorito/progresso, isolamento de categoria/tipo, chave antiga e duplicidade). Isso não substitui a suíte C#; dotnet não está instalado no ambiente. CI Windows da correção pendente.
- Escopo vigente: player pessoal/local, ROADMAP.md prevalece. Especificação v1.0 já localizada e consultada para RF-02/RF-03; nesta entrega a prioridade foi corrigir a regressão, sem ampliar funcionalidades. Ainda falta validar transição real e detalhes de biblioteca, buffer e aceleração. Nenhuma URL ou credencial de provedor utilizada.

## Configuração de buffer e decodificação (15/12/2026)

- AGENTS, ROADMAP e PROJECT_STATE conferidos. Especificação v1.0 localizada, seção 5.1: perfis 500/1500/3000 ms, auto/software e fallback controlado; seção 10.1 estabelece metas de medição, não garantias. CI 49614650800 da correção SQL: testes, publish win-x64 e smoke aprovados; upload em andamento na consulta.
- RF-03/RF-06 local: preferências persistentes de buffer e decodificação, compatíveis com JSON anterior, aplicadas por sessão via MediaPlayer.NetworkCaching e EnableHardwareDecoding documentados pelo VideoLAN. Padrão 1500 ms e auto; software explícito. Fallback experimental apenas na primeira falha antes do primeiro Playing, dentro das três tentativas existentes; não identifica GPU como causa. Novo título de dica mostra configuração solicitada, não decoder efetivo. Mudança de buffer não limpa cache. Diálogo rolável. Nenhum serviço de ativação ou provedor adicionado.
- Sete casos de teste (5 perfis/limites, política de fallback e persistência). SDK local confirmado ausente e git sem DNS; CI nova pendente. Falta testar mídia real em Windows, verificar efeito nativo do buffer, decoder efetivo, métricas de CPU/GPU e latência; reconexão ainda genérica, sem classificação confiável de erro HTTP. Próxima entrega: detalhes da biblioteca e correções de reprodução. Sem credenciais ou fontes reais.

## Detalhes de filmes e episódios (15/12/2026)

- AGENTS.md, ROADMAP.md e PROJECT_STATE.md consultados. Especificação v1.0 localizada novamente, seções 3.2 e 4.1 (detalhes/sinopse/progresso e metadados explícitos). CI 49614650800 da correção SQL concluída com sucesso; CI de buffer/decoder 49615273762 em execução ao iniciar.
- RF-02: botão Detalhes separado do clique de reprodução; janela de filme com capa já carregada, título/categoria, ano/sinopse explícitos, favorito e posição salva. Janela de séries mostra metadados do episódio selecionado com consulta assíncrona e descarte de resultados antigos. SQLite v8 adiciona sinopse protegida e ano opcional, sem alterar a chave ou histórico. Parser aceita variantes tvg-description/description e tvg-year/year com limites; nenhum metadado inferido, nenhum serviço externo. Reimportação necessária para obter campos descartados em versões anteriores. Não há sinopse agregada da série, pois metadados dos episódios não comprovam sinopse global.
- Três novos testes de parser, persistência/isolamento/progresso/identidade e limites. CI pendente; sem SDK .NET local. Falta validação visual em Windows, teste de migração real de catálogos grandes e fontes autorizadas com metadados. Próxima prioridade: atualizar listas M3U e persistir fonte protegida opcionalmente, correções do player e distribuição local. Nenhuma credencial de provedor utilizada.

## Fonte lembrada e atualização manual M3U (15/12/2026)

- AGENTS.md, ROADMAP.md e PROJECT_STATE.md consultados; especificação v1.0 localizada novamente, seção 6.1/6.2 (proteção DPAPI, atualização independente e operação cancelável). CI de buffer/decoder 49615273762 concluída com sucesso; CI de detalhes 49615677905 com testes unitários aprovados e publicação em andamento ao iniciar.
- RF-01 local: SQLite v9, fonte opcional protegida pelo mesmo ISecretProtector/DPAPI CurrentUser, timestamp da importação, botão de atualização manual e esquecimento separado do catálogo. Fonte lembrada nunca é preenchida no campo visual. Catálogo e fonte são gravados na mesma transação, com rollback em falha/cancelamento; novo import sem consentimento remove referência anterior. Mantém chave, favoritos e progresso conforme regras existentes. Suporta HTTP(S) e caminho completo local, sem contato automático; sem URLs/credenciais nos logs. Não há sincronização agendada ou validadores HTTP M3U ainda; EPG inalterado.
- Quatro novos testes de isolamento, esquecimento, rollback tardio, validação da fonte, reimportação e progresso. CI nova pendente; SDK local indisponível. Falta validação DPAPI e UI real, teste de atualização de listas grandes e implementação de política de atualização automática/condicional. Escopo pessoal/local preservado. Nenhum dado de provedor utilizado.

## Reprodução por tipo de mídia e benchmark do catálogo (15/12/2026)

- Base conferida em `0039e7f`. A [CI Windows da atualização manual M3U](https://github.com/Kaihub12/LKO-PLAYER/actions/runs/49616200054) passou. As mudanças de detalhes e de fonte lembrada foram preservadas. AGENTS e ROADMAP consultados. O DOCX não estava acessível nesta execução. Escopo local mantido segundo ROADMAP.
- Corrigida a divergência entre catálogo, retomada e fim natural. Filmes e episódios com endereço sem extensão podem salvar a posição e concluir sem reconexão. TV mantém reconexão mesmo em caminho de vídeo. A análise do caminho continua para tipo desconhecido. Nove casos unitários novos. A DPAPI CurrentUser foi extraída para Infrastructure e é compartilhada com as ferramentas de teste no Windows.
- Debian 13 x64, SDK 10.0.405, Release. Passaram 177 de 177 testes. Compilação cruzada da solução com zero erros e avisos. Publicação autônoma win-x64 conferida com executável, CoreCLR, SQLite, DPAPI e LibVLC x64.
- [Teste de reprodução](tests/PlaybackSmoke/README.md) com LibVLC 3.0.24 e MP4/H.264 local gerado para o teste. Fonte recuperada e esquecida, pausa, retomada em 7.000 ms, 147 quadros até o fim do episódio, uma conclusão, zero reconexões e próximo episódio localizado. O mesmo vídeo classificado como TV reconectou uma vez. Teste em memória, sem interação WPF.
- [Benchmark](tools/CatalogBenchmark/README.md) com 50.000 itens sintéticos, banco novo, duas CPUs lógicas e .NET 10.0.16. Importação em 1.267,3 ms, CPU acumulada de 2.349,5 ms durante a carga completa, pico de RAM de 73,4 MiB e banco de 12,3 MiB. Em 20 amostras aquecidas, p95 de 1,50 ms para busca FTS5, 6,81 ms para a última página, 3,49 ms para categoria e tipo e 20,51 ms para resumo. Medição isolada com SHA-256 em Linux, sem custo de DPAPI, rede, interface ou GPU.
- Pendem a CI desta entrega, validação de DPAPI nativa, medições em hardware Windows com WPF, áudio, legendas, HLS/TS e MP4, aceleração efetiva e fallback, DPI, trocas repetidas e estabilidade de 8 h. Seguem abertos backup/restauração, instalador e atualização verificada com rollback. Nenhuma fonte de provedor utilizada.

## Resumo do início em listas grandes e testes HLS e MPEG-TS (15/12/2026)

- A [CI Windows de af0a469](https://github.com/Kaihub12/LKO-PLAYER/actions/runs/49616818618) passou com 177 testes, publicação win-x64, abertura e fechamento da janela e envio do pacote. O motor LibVLC com MP4/H.264 sintético produziu 140 quadros antes do fim, com retomada em 7 s, zero reconexões do episódio e uma reconexão de TV. A proteção e recuperação da fonte com DPAPI CurrentUser passaram no agente Windows.
- No mesmo agente x64, versão 10.0.26100, .NET 10.0.16 e quatro CPUs lógicas, o benchmark de 50 mil itens com DPAPI levou 9.574,7 ms na importação, usou 5.250 ms de CPU na carga completa, pico de RAM de 125,3 MiB e 24,6 MiB no disco. P95 em ms de 2,67 na busca, 23,14 na última página, 19,21 no filtro e 37,89 no resumo antes da otimização. Não mede renderização ou GPU.
- Otimizado o resumo da tela inicial. O índice de chaves atende às consultas de favoritos, recentes e último item sem juntar cada linha do catálogo às duas tabelas. Mantida a consulta única e adicionada cobertura para duplicatas, empates e chave removida. Sem migração de banco.
- Comparação local antes e depois, em Release no mesmo ambiente Linux, com 20 medições aquecidas e favoritos e histórico vazios. P95 do resumo caiu de 20,51 para 9,70 ms com 50 mil itens e de 215,84 para 80,49 ms com 500 mil. A nova importação de 500 mil itens levou 7.279,8 ms com pico de 75,2 MiB e banco de 125,6 MiB, sem DPAPI. Resultados pontuais, sem garantia para outros equipamentos.
- O teste de reprodução agora cobre também MPEG-TS direto e HLS com um segmento local de seis segundos. A primeira execução Linux revelou a dependência ausente libaribb24 do plugin MPEG-TS. Com a biblioteca instalada na pasta de teste, houve 97 quadros no TS e 85 no HLS, ambos com término natural sem novas reconexões. 178 testes unitários aprovados, compilação Release sem avisos e publicação win-x64 conferida.
- Conferir a nova CI Windows. O teste decodifica vídeo em memória. Permanecem abertos reprodução na janela WPF com áudio e legendas, HLS adaptativo, aceleração e fallback em hardware Windows, troca repetida, DPI, estabilidade de 8 h, backup/restauração e distribuição com atualização verificada e rollback.

## Trocas consecutivas e limite de importação (15/12/2026)

- O teste de integração agora alterna 20 vezes entre um MP4 e um MPEG-TS locais sem parada manual entre sessões. Medição desde a solicitação de troca até o evento de reprodução e pelo menos um quadro novo após a abertura. A abertura inicial não entra nos percentis. Em Linux, houve 20 trocas com vídeo, sem término inesperado ou reconexão, mediana de 65 ms e p95 de 267 ms. Na mesma execução passaram 178 testes, compilação Release sem avisos e publicação autônoma win-x64.
- Exercitado o limite de 2.000.000 de itens com `dotnet run -c Release --project tools/CatalogBenchmark -- 2000000` em Debian x64. O gerador sequencial alimentou parser e SQLite em 26.868,8 ms, com SHA-256 sintético, pico de 81,1 MiB e 504,6 MiB no disco ao final. Tempo de CPU acumulado de 41.449,7 ms. P95 das consultas de 47,51 ms na busca, 270,17 ms na última página, 140,50 ms no filtro e 289,14 ms no resumo. O teste não cobre leitura de arquivo de 1 GiB nem o custo de DPAPI no limite de itens.
- [CI de cf80d35](https://github.com/Kaihub12/LKO-PLAYER/actions/runs/49617579234) concluída no Windows com 178 testes aprovados. DPAPI, retomada em 7 s, TV reconectada uma vez, fim natural de MP4, MPEG-TS e HLS com 136, 95 e 81 quadros respectivamente. Sucesso na publicação, abertura e fechamento da janela WPF e envio do artefato. Em 50 mil itens com DPAPI foram 9.595,6 ms de importação e 124,7 MiB de pico. O p95 do resumo caiu de 37,89 para 25,69 ms em duas execuções distintas da CI.
- A CI anterior alertou sobre ações Node.js 20. Atualizadas as três ações oficiais para versões Node.js 24 fixadas pelos SHAs das versões estáveis. O workflow recebe acesso de leitura ao conteúdo e o checkout dispensa credenciais persistidas.
- [CI de 064d376](https://github.com/Kaihub12/LKO-PLAYER/actions/runs/49618425278) concluída em Windows x64 com as ações atualizadas e 178 de 178 testes unitários aprovados. DPAPI nativa, retomada em 7 s, uma reconexão de TV e 20 trocas seguidas com quadros sem reconexões adicionais. Mediana de 40 ms e p95 de 241 ms nas trocas. Os testes de fim natural contaram 137 quadros até concluir o episódio MP4, 94 no MPEG-TS e 80 no HLS. A reprodução em memória foi executada separadamente da abertura e fechamento da janela.
- O benchmark de 50 mil itens com DPAPI na mesma execução mediu 7.518,8 ms na importação, 3.453,1 ms de CPU durante a carga, 61,6 MiB de pico de RAM e banco de 24,6 MiB. P95 em ms de 1,91 na busca, 15,12 na última página, 14,46 no filtro e 17,36 no resumo. Há variação entre agentes hospedados. O ZIP x64 do commit foi publicado como artefato 16915329512. O SHA-256 informado no envio coincide com o da API do GitHub. Sem recálculo independente do arquivo nesta máquina.
- Próximas validações P0 em equipamento Windows incluem vídeo e interação na janela WPF, áudio, legendas, DPI, HLS com troca de qualidade, GPU e aceleração efetiva, fallback e estabilidade de 8 h. Permanecem pendentes backup e restauração local, instalador e atualização segura com rollback e preservação de dados. O teste de mídia sintética de curta duração não encerra o aceite do player.

## Purple Cinema 0.1.0 — primeira etapa (15/12/2026)

- Base f68d068, CI 49619361127 concluída com sucesso. AGENTS e ROADMAP conferidos; CHANGELOG ausente, criado. Especificação Purple Cinema fornecida pelo usuário aplicada; escopo pessoal/local mantido.
- Paleta roxa central em Theme.xaml, substituição dos tons laranja e cinza-azulados nos diálogos, EPG, controles e importação. Fundo abstrato próprio. Barra lateral mais estreita, Minha lista, busca e Configurações recolhíveis; ações existentes preservadas. Galeria com pôsteres de aproximadamente 2:3, WrapPanel e limite existente de 50 por página. Prateleira horizontal Continuar assistindo com até 12 itens com posição e histórico reais, excluindo TV e chaves ambíguas.
- Dois testes novos. Versão 0.1.0 definida explicitamente em Directory.Build.props como linha de desenvolvimento (antes não havia versão centralizada). Não foi criada release, CI pendente. Ainda faltam inspeção visual real, virtualização, demais prateleiras e capas do destaque, detalhes integrados, player/EPG e demais P0. Não há alegação de conclusão da reformulação.

## Purple Cinema 0.2.0 — descoberta (15/12/2026)

- CI 49628241166 da 0.1.0 concluída com sucesso. AGENTS, ROADMAP, CHANGELOG e PROJECT_STATE consultados. Especificação Purple Cinema fornecida pelo usuário usada como base. Player local, sem ativação.
- Home com seis prateleiras limitadas a 12 títulos cada, omite vazias; setas de navegação, acesso à galeria e reprodução/temporadas. Destaque utiliza último acesso ou primeiro filme disponível, capa da fonte e sinopse explícita quando disponíveis. Sem rankings ou metadados inventados. Preferência de capas automáticas persistente e desativada por padrão, respeita HTTPS, cache e limites existentes. Cancelamento ao navegar; carga inicial limitada a 18/36 capas conforme modo. Não equivale a virtualização ou lazy loading por viewport.
- Versão 0.2.0; CI pendente, SDK .NET ausente no ambiente atual, sem inspeção WPF. Não há release individual nesta execução. Próximos: páginas integradas, controle de reprodução, EPG, busca e P0 restantes; categorias na home e virtualização ainda não concluídas.

## Purple Cinema 0.3.0 — integração seletiva (15/12/2026)

- Base 5966602, CI 49630798837 em execução na consulta inicial. AGENTS e estado consultados. ZIP lko-purple-cinema.zip inspecionado (MainShell, PosterCard, PosterGalleryView, HeroBanner e SeriesDetailView). O protótipo não foi copiado integralmente: reaproveitadas as ideias de menu horizontal, pôster 2:3, gradiente de leitura e virtualização por linhas, adaptadas ao WPF e às ações existentes. Mantém catálogo, DPAPI, LibVLC, EPG, cache, consentimento e paginação.
- Ações de detalhe/favorito continuam independentes do botão de reprodução; não são ocultadas do teclado. VirtualizingStackPanel com Recycling por linha, até 50 cartões de dados por página, largura recalculada ao redimensionar. Oito casos unitários de layout. Ainda não é lazy loading de capas por viewport; a carga de imagens mantém os limites anteriores. Não foram integrados serviços nem janelas incompatíveis do ZIP.
- SDK local não encontrado; CI 0.3.0 pendente, sem teste visual real. Nenhuma release publicada. Próximos: páginas integradas de detalhes/temporadas e player, restante P0.

## 0.4.0 — Compatibilidade de capas (15/12/2026)

- Base ec9c93f, CI Windows 49631523614 concluída com sucesso. Usuário relatou capas ausentes apesar de aparecerem no IBO. Código anterior descartava HTTP, formatos além de JPEG/PNG, MIME genérico, redirects e campos alternativos; home limitada a 18/36 cartões e sem logos na lista. Provedor real não consultado.
- Preserva campos alternativos e HTTP via DPAPI; HTTP exige opção explícita, independente do consentimento automático. Até quatro redirects validados sem downgrade, sem cookies/credenciais padrão. JPEG/PNG/WebP por assinatura, ImageSharp 3.2.1 (NuGet verificado), 4 MiB, 4096 por lado e 8.388.608 pixels, 12 s de rede, primeiro quadro e PNG reduzido sem metadados. Cache mantém cotas; modo econômico limita novas solicitações. Logos em linhas realizadas com cancelamento e guarda de contexto; home consulta todas as prateleiras limitadas. Diagnóstico agregado sem URLs. Sete casos novos.
- CI pendente; reimportação necessária para recuperar endereços descartados. SDK local indisponível, sem teste de provedor real ou captura WPF. Xtream Codes ainda não integrado. HTTP pode expor dados em trânsito; permanece desativado. Não garante capas para todos os itens. Sem release estável.

## 0.4.1 — Correção de CI (15/12/2026)

- CI 49657232034 da 0.4.0: 195/195 testes passaram; etapa PlaybackSmoke Release falhou no build devido à exigência de licença SixLabors.ImageSharp 3.2.1; benchmark, publish e smoke WPF não executados. A versão 0.3.0 permanece a última com CI integral aprovada.
- Removida a dependência ImageSharp, sem desativar verificações de licença. SkiaSharp 3.119.4 MIT, pacote Linux sem dependências nativas apenas nos testes. Leitura por SKCodec com formato confirmado, limite antes da alocação, primeiro quadro, rejeição de decodificação parcial, escala CPU e PNG novo. Testes existentes atualizados. Referências: https://www.nuget.org/packages/SkiaSharp/3.119.4 e https://learn.microsoft.com/en-us/dotnet/api/skiasharp.skcodec.getpixels?view=skiasharp-3.119 .
- dotnet ausente e DNS GitHub indisponível no container local. CI nova pendente; validar DLL nativa no pacote Windows e reprodução. Não avançar para Xtream enquanto CI regressiva estiver aberta. Não houve release nem teste com provedor real.

## 0.4.2 — Desempenho de importação e navegação (15/12/2026)

- CI Windows 49658516966 da 0.4.1 concluída com sucesso. Usuário relatou demora na leitura da lista. Código revisado: DPAPI por item e metadados repetidos; consultas de seções pequenas podiam percorrer o catálogo. Sem telemetria do equipamento/provedor do usuário, não atribuir toda a demora a esses fatores.
- Cache ponderado de até 4 MiB por importação para proteção repetida de capas/sinopses; descartado ao final, URLs de reprodução continuam protegidas individualmente. Metadados idênticos podem compartilhar ciphertext durante a importação; não se grava texto adicional em disco. Otimizadas consultas de favoritos/histórico/retomada/séries favoritas por tabela pequena, sem alterar paginação, filtro ou ordem. HTTP aceita gzip/deflate/Brotli, limite de bytes descomprimidos e rollback mantidos. Benchmark inclui capas/sinopses repetidas e quatro consultas vazias; dois testes de proteção e semântica.
- SDK local ausente; CI nova pendente. Não afirmar ganho de tempo sem medição comparável. Rede lenta e processamento inicial de catálogo grande permanecem possíveis gargalos. Próximos: carregamento de capas prioritário por viewport e Xtream autorizado. Nenhuma fonte real ou credencial usada.

## 0.4.3 — Recursos SQLite (15/12/2026)

- CI 49660168261 da 0.4.2 falhou no teste CoreTests.Excluir_numero_invalido_ou_inexistente_nao_altera_a_biblioteca: IOException na limpeza de catalogo-2.db em uso. Demais etapas não executadas. Última CI integral aprovada: 49658516966 (0.4.1). AGENTS, ROADMAP, CHANGELOG e PROJECT_STATE consultados.
- Foram encontrados comandos SQLite de inicialização/migração e consultas sem descarte explícito. Adicionados auxiliares Exec/Scalar que descartam comandos, ownership explícito de readers simples e descarte de conexão em falha de abertura. Teste novo verifica exclusão imediata após 10 ciclos de uso. Sem mudar SQL, transações, criptografia, cache ou comportamento de listas. A causa exata do bloqueio não está comprovada; validar na CI. SDK local indisponível. Nenhuma release nem integração Xtream declarada; prioridade seguinte é importação Xtream e carregamento prioritário de capas.

## 0.5.0 — Xtream M3U Plus e capas sob demanda (15/12/2026)

- Base c2f8d0e: preservada integralmente a correção SQLite 0.4.3 publicada em paralelo; CI 49662316232 consultada durante a preparação, ainda em execução. A 0.4.2 teve 196/197 testes aprovados, com falha de limpeza de arquivo SQLite. Não declarar correção validada antes do resultado.
- Integração Xtream via get.php (M3U Plus), formulário com senha mascarada e HTTP mediante consentimento. Usa parser streaming, limite, progresso, cancelamento, rollback e proteção DPAPI existentes. Sem consulta JSON player_api.php, sem garantia de compatibilidade com todo servidor. Fonte lembrada opcionalmente; testes com dados sintéticos.
- Capas automáticas da galeria agora consultadas na realização dos contêineres WPF, canceladas na reciclagem, com cache e cotas existentes. Botão manual preservado. PNG reduzido e sem metadados do SkiaSharp reaproveitado no cache em disco, evitando segunda codificação WPF. Home mantém carga limitada anterior. Não há medição visual, de rede ou de memória nova. SDK local indisponível e DNS direto do GitHub falhou; CI Windows da mudança pendente; sem teste real de provedor.

## 0.6.0 — Xtream Native experimental (15/12/2026)

- CI Windows 49663136074 da 0.5.0 aprovada: 208/208 testes, DPAPI e vídeo sintético, 20 trocas sem reconexão, publicação x64 e abertura WPF. Benchmark 50 mil itens: 11.501,6 ms, 65,7 MiB de pico, sem rede ou renderização. AGENTS, ROADMAP, CHANGELOG e PROJECT_STATE consultados.
- Modo JSON opcional usa player_api.php para login, categorias, TV, VOD e séries/episódios; exportação M3U Plus continua disponível. Arrays lidos progressivamente com limite de 256 MiB por resposta e detalhes de 8 MiB; uma série por vez, sem redirects na API e sem URLs em mensagens. Fonte lembrada usa DPAPI e substituição transacional existente. IDs estáveis dentro do modo JSON; usar lista nova ao trocar de modo para não perder associação com chaves M3U. Referência comunitária de convenções: https://github.com/worldofiptvcom/xtream-codes-api/blob/master/docs/player-api/overview.md .
- Três testes sintéticos de integração/validação escritos; SDK local ausente e DNS GitHub indisponível. CI nova pendente. Não testado com provedor real, listas gigantes de séries ou WPF. Sem atualização incremental, consulta de detalhes individuais de filmes, nem compatibilidade garantida com variantes não padronizadas.

## 0.7.0 — Viewport e desempenho (15/12/2026)

- Base 3fff060, CI 0.6.0 49664367565 ainda em execução na preparação. Roadmap e documentação consultados. Home e galeria consultam imagens pela interseção de seus contêineres com ScrollContentPresenter e janela, com varredura espaçada e até 1/3 solicitações de pôsteres; cancelamento ao sair do viewport e ao navegar. Destaque carrega separadamente. Manual continua disponível.
- Faixas de exclusão fixas por hash evitam downloads simultâneos da mesma chave e reconsultam cache antes de rede; falhas podem ser tentadas novamente. Cotas existentes preservadas. Progresso por fase da API e timeout por inatividade de leitura, sem contar tempo de importação de episódios no timeout do array. Sete casos de geometria adicionados. SDK local ausente; CI pendente, sem inspeção WPF nem medição de rede ou RAM total.

## 0.8.0 — Purple Cinema detalhes (15/12/2026)

- Base 219a6ef. ROADMAP, CHANGELOG e PROJECT_STATE consultados. CI da 0.6.0 com testes unitários aprovados e demais etapas em execução durante preparação; 0.7.0 ainda sem resultado final. Página de detalhes integrada à biblioteca, com capa (respeita consentimento), sinopse real quando disponível, progresso, favoritos, temporadas e episódios paginados. Navegação de retorno e Esc, guardas de sequência para consultas antigas. Janelas anteriores permanecem no código, sem remover serviços, catálogo ou reprodução.
- Home oferece até 24 atalhos de categorias reais e acesso ao filtro completo. Minha lista combina itens e séries favoritas em prateleira de 12 cartões; filtros rápidos por tipo permitem consultar o restante. Três testes de composição da prateleira. SDK local indisponível, CI pendente. Sem inspeção WPF real, sem novos metadados inventados nem teste em provedor real. A busca unificada completa e demais P0 permanecem pendentes.

## 0.9.0 — Player & TV (15/12/2026)

- Base f785adf, CI Windows 49665012252 da 0.8.0 aprovada integralmente. AGENTS, ROADMAP, CHANGELOG e PROJECT_STATE consultados. Seek proporcional com limites, confirmação por mouse/teclado e checkpoint existente. Buffering nativo sinalizado separadamente da máquina de estados para não fabricar evento Playing. Controles fora da superfície nativa WPF. Próximo episódio automático opcional, desativado por padrão; mantém confirmação anterior quando desativado.
- TV ao vivo mostra agora/a seguir com consulta SQLite assíncrona e renovação de 30 s, vínculo ambíguo sinalizado, botão para guia individual. Guardas de sessão e timer encerrado ao parar/trocar. Sete casos novos de teste de seek e preferência. SDK local indisponível; CI pendente. Sem teste visual, de provedor real ou de hardware. Não é aceite P0 integral.

## 0.10.0 — Backup e distribuição local (15/12/2026)

- Base e86ff1a, CI 0.9.0 49665833504 consultada em andamento. ROADMAP, CHANGELOG e PROJECT_STATE conferidos. Backup consistente SQLite da lista ativa, preserva fontes protegidas, histórico, favoritos, EPG e progresso. Arquivo novo fora da pasta de dados, máximo 2 GiB, marcador vinculado ao protetor e quick_check. Restauração como nova lista por arquivo temporário, sem overwrite. Não é backup portátil entre usuários nem assinatura integral; use apenas arquivos próprios confiáveis. Nome da lista e configurações globais não incluídos.
- Instalação manual por usuário com verificação do manifesto SHA-256 do pacote, pastas de versão, atalho e retorno à versão anterior. Hashes detectam corrupção, não autenticam editor sem canal confiável; ainda falta assinatura de código. Sem atualização automática pela internet. Três testes unitários de backup e etapa de instalação no CI. SDK local indisponível, CI pendente, sem aceite visual/hardware real. Versão pré-estável 0.10.0, não 1.0.0.

## Documentação da página inicial (15/12/2026)

- README reorganizado, banner SVG de identidade (não captura do aplicativo), links de builds, instruções de instalação, recursos, limites e documentação. Removidas afirmações antigas contraditórias. CI 0.9.0 49665833504 aprovada: 228 testes, 50 mil itens em 7.489,4 ms e pico de 61,7 MiB no benchmark. CI 0.10.0 ainda em andamento durante edição. Somente documentação; sem alteração de versão ou código.

## Canal de distribuição ZIP (15/12/2026)

- CI 0.10.0 49666108258 aprovada integralmente, inclusive instalação inicial. Artefato 16938763911 (184.050.973 bytes, SHA-256 e61cf8d4353646476c547d3a6af93fce8bbac68d6016a8fabe00b967454d0bdf) disponível. README aponta ao ZIP compilado e à área de releases.
- Workflow de pré-release verifica build, digest e manifesto, publica ZIP original e checksum, sem sobrescrever release existente. Execução pendente no momento deste commit. Sem assinatura digital nem aceite P0 completo.

## 0.10.1 — Correção de galeria (15/12/2026)

- Usuário relatou encerramento ao abrir Filmes na 0.10.0. CI anterior 49666108258 aprovada, mas smoke só abria janela inicial. Encontrado RangeBase.Value ligado a VodCard.ProgressFraction sem Mode=OneWay; WPF usa binding bidirecional por padrão (https://learn.microsoft.com/en-us/dotnet/api/system.windows.controls.primitives.rangebase.value). Causa plausível, não confirmada por log do PC. Binding explícito e reconstrução de linhas deferida fora do SizeChanged. Novo GallerySmoke usa pasta temporária, dados sintéticos e navegação real WPF com filmes, séries, paginação e resize; sem rede real, sem desabilitar testes. CI pendente; SDK local indisponível. Preservar catálogos e consentimento de capas. Não declarar reprodução do erro do usuário sem evidência.

## 0.11.0 — Smart Artwork (15/12/2026)

- Base b6aec31; hotfix 0.10.1 em validação na CI 49667500345. Release ZIP 0.10.0 publicada pelo workflow 49666901414. AGENTS, ROADMAP, CHANGELOG e PROJECT_STATE consultados. Implementação independente do binding WPF: aliases M3U e Xtream, resolução de caminhos de imagem da API, sem copiar credenciais, sem downgrade por redirect. Consentimento HTTPS/HTTP preservado; atalho visível na home. API de referência comunitária: https://github.com/worldofiptvcom/xtream-codes-api/blob/master/docs/player-api/vod-info.md . Seis testes novos e cenário Xtream ampliado; SDK local ausente, CI pendente, sem fonte real. Ainda falta get_vod_info sob demanda e fallback de metadados. Roadmap registra dez entregas subsequentes; validar hotfix e CI antes de disponibilizar ZIP novo.

## Distribuição contínua (15/12/2026)

- CI 0.10.1 49667500345 aprovada, incluindo galeria populada, paginação, redimensionamento e instalação inicial. Artefato validado disponível. Workflow publish-zip dispara em builds bem-sucedidos da main, confere origem, SHA, versão, digest e manifesto sem executar conteúdo do ZIP, publica pré-release sem substituir a existente. Bootstrap do hotfix aprovado e da 0.11.0 se aprovada. Publicação ainda não confirmada no momento do commit; sem assinatura digital. Não é aceite em hardware real.

## 0.12.0 — Xtream VOD Info (15/12/2026)

- Base 2ec55bb; CI 0.10.1 aprovada e pré-release ZIP confirmada, CI 0.11.0 com testes unitários aprovados e etapas restantes em execução durante preparação. Implementação independente: lookup get_vod_info só para filmes visíveis, detalhes ou consulta manual, após falha/ausência de capa e consentimento de rede. Somente fonte lembrada nativa ou get.php com URL de mídia exatamente correspondente ao servidor/conta/ID; HTTP exige consentimento separado. Cache de metadados em RAM 2 MiB, positivo por 15 min, duas consultas concorrentes, timeout 15 s e limite da resposta já existente; dados de autenticação não registrados. Não grava enriquecimento no catálogo, não usa TMDB nem consulta todos os filmes na importação. Página de detalhes invalida refresh anterior. Sete casos sintéticos novos. SDK local indisponível; CI pendente, sem provedor real. Não publicar ZIP até CI aprovada.

## 0.13.0 — Artwork Reliability (15/12/2026)

- Base e395d8a; CI 0.11.0 havia aprovado testes, publicação, galeria e instalação, upload ainda em execução durante preparação. 0.12.0 publicada como código e CI pendente. Cache negativo LRU de 128 KiB para capas e 128 KiB para VOD, com intervalos de 45 s a 5 min, não persistido, cancelamentos de navegação não registrados como falha. Retry uma vez para 408/502/503/504 e 429 com Retry-After curto; prazo total anterior preservado, não repetir bloqueios de autorização. Botão manual limpa cache negativo; diagnóstico agregado sem URLs. Oito casos sintéticos de política. Sem TMDB automático nem chave embutida. CI pendente, sem SDK local ou teste real de provedor; não publicar pacote não aprovado.

## 0.14.0 — Fast Catalog (15/12/2026)

- Base 29a0a21. CI 0.11.0 confirmada: 237 testes, 50 mil itens em 14.263,3 ms, busca FTS p95 5,00 ms, última página p95 26,44 ms, categoria/tipo p95 19,82 ms, RAM pico 65,2 MiB. CI 0.12/0.13 ainda em andamento durante preparação; mudança independente do carregamento de capas. Indexação FTS em lotes nativos de 10 mil no final da mesma transação; cancelamento entre lotes preserva catálogo anterior. Paginação por CTE materializada de IDs antes de JOIN apenas no caminho padrão (favoritos/recentes/A–Z preservados), índices categoria/tipo, consulta de séries sem OR opcional e sem contar avulsos em favoritos. Dois testes novos, incluindo fronteira FTS e preservação de progresso/favoritos. Benchmark adicional de galeria/busca de séries. Sem SDK local, CI pendente, sem comparação controlada nem ganho declarado. Schema user_version 9 mantido; índices aditivos e nenhum dado novo sensível. Publicar ZIP apenas após CI aprovada.

## 0.15.0 — Purple Cinema UI (15/12/2026)

- Base d254935. Releases 0.12.0 e 0.13.0 confirmadas na API GitHub; CI 0.14.0 aprovada em testes unitários, playback e benchmark, publicação em curso durante preparação. Pôsteres dimensionados a partir da largura disponível, sem refazer linhas quando somente dimensões mudam; mantém virtualização, proporção 2:3, sem corte de imagens pelo Stretch. Destaque com título em múltiplas linhas, margem menor, editor rolável e janela mínima 680×440 DIP. Atalhos Ctrl+1 Início, Ctrl+2 TV, Ctrl+3 Filmes, Ctrl+4 Séries, Ctrl+5 Minha lista fora do player. Cinco casos de teste de geometria; smoke WPF inclui 720/910/1366 DIP e verifica largura de cartões. SDK local indisponível, CI pendente; não houve captura visual nem DPI físico ou provedor real. Próxima 0.16.0 Player Reliability após validar regressões.

## 0.16.0 — Player Reliability (15/12/2026)

- Base ae5d4dc; CI 0.15.0 49669661714 com unitários aprovados durante preparação. Watchdog monotônico de 30 s abertura/45 s buffering contínuo, verificação UI a cada 2 s somente no player, pausa/reconexão não contam. Mantém política existente de três tentativas e fallback software; espera cancelável ao abrir/parar/descartar. Botão Tentar novamente após erro terminal reutiliza Play e checkpoint. Três testes unitários de relógio/política. SDK local ausente; CI pendente, sem teste de provedor real, sem comprovação de redução de RAM ou aceite prolongado.

## 0.17.0 — Live TV & Search (15/12/2026)

- Base 19f577a. Guia filtra media_kind Movie/Series inclusive se tvg-id preenchido; Unknown mantido para listas não classificadas. Categorias elegíveis, seleção acessível por botão e validação ID/chave antes de Play. Atalhos Atualizar lista/guia reutilizam confirmação e transações existentes, sem iniciar download sem fonte lembrada. Um teste de regressão do filtro. Busca de canais existente preservada; busca por título de programa ainda pendente. CI Windows pendente, SDK local indisponível; sem validação visual ou provedor real.

## 0.18.0 — Backup Library (15/12/2026)

- Base 3d2672b; CI 0.15.0 49669661714 integralmente aprovada; 0.16.0/0.17.0 código na main e CI pendente. Backup completo .lkolib contém snapshots SQLite com marcador de usuário, nomes e preferências; ZIP com manifesto limitado e SHA-256 por entrada, até 64 listas/8 GiB (2 GiB cada). Restauração valida tamanhos, hashes e todos os bancos em diretório isolado antes de mover como novas listas; não extrai caminhos arbitrários, sem overwrite, reversão em melhor esforço dos próprios arquivos em caso de falha. Não é transação atômica entre arquivos nem snapshot simultâneo multi-lista; somente backups próprios do mesmo usuário. Preferências aplicadas somente após confirmação, preservando consentimento atual de rede. Dois testes sintéticos, SDK local ausente, CI pendente; sem teste visual/hardware/provedor. Próximos 0.19.0 e 0.20.0 após validar regressões.

## 0.19.0 — Distribution (15/12/2026)

- Base f02eafc. ZIP 0.15.0 confirmado. Na preparação, CI 0.16.0/0.17.0 haviam aprovado unitários, playback e compilação; 0.18.0 ainda em testes. Instalador limita manifesto, recusa caminhos absolutos/traversal, links/junções e origem contendo destino, verifica identidade da instalação existente. Smoke PowerShell com fixtures não executáveis testa upgrade, reinstalação, rollback bidirecional e rejeição de pacote/versão anterior adulterados mantendo estado. CI anterior continua testando instalação real do pacote e abertura WPF separada. Workflow de release usa rascunho até verificar dois assets; release existente não sobrescrita. README aponta 0.15.0 aprovada e explica SHA-256. Sem certificado ou assinatura, sem SDK/Windows local, CI 0.19.0 pendente; não declarar rollback real de binários nem 1.0 estável.

## 0.20.0 — Release Readiness (15/12/2026)

- Base f62fb97. CI 0.17 (49670425822), 0.18 (49670606554) e 0.19 (49671154999) confirmadas success; ZIP 0.19 e checksum enviados. Releases 0.17/0.18 ausentes na consulta, embora CI aprovada; workflow reconcilia runs conhecidos e recentes do ciclo, sem sobrescrever assets existentes. Adicionado teste de troca de mídia durante retry pendente com verificação de geração e quadros, correção de ordem de registro do CTS antes de notificar evento; CI também abre executável instalado. Matriz P0/protocolo real em docs/ACCEPTANCE.md. SDK/Windows local indisponível, CI 0.20 pendente; sem ensaio de 8h, GPU/DPI real, assinatura nem ganho de RAM comprovado. Dez entregas implementadas, não dez releases confirmadas nem aceite integral. Manter automação P0 ativa.

## Correção da publicação 0.20.0 (15/12/2026)

- Build 0.20.0 original 49672264504 confirmado success; publicação 49672264606 falhou HTTP 403 na criação da release 0.17.0, depois do ZIP ter passado SHA-256. Tags 0.17/0.18/0.20 ainda ausentes na consulta. GitHub restringe a criação de tags/releases de commits históricos quando os workflows divergem e o token não possui permissão Workflows. Removido replay obrigatório de releases históricas; cada execução trata apenas o build associado, com identidade da tag verificada e criação somente no HEAD atual, ou tag histórica pré-criada no SHA correto por credencial autorizada. Dispatch manual recebe run_id. Não retaggear releases existentes nem solicitar segredos no chat. Novo build 0.20.0 do commit de correção necessário; publicação pendente de confirmação. Backfill 0.17/0.18 requer tags autorizadas nos commits 3d2672b169fc5c95f9f1f06f0829b81373d3b174 e f02eafc981e7a1531a4d85c7da140ca11a431ff8; artifacts dos runs 49670425822/49670606554. Referência: https://docs.github.com/en/rest/releases/releases .

## 0.20.1 — Importação Xtream (15/12/2026)

- Base 0215f9a; CI Windows build 49673167768 aprovada. Usuário relatou demora de importação. A API nativa solicitava get_series_info em sequência, uma vez por série, além de categorias e listas; isso pode dominar latência em catálogos extensos. M3U permanece opção padrão e evita essas consultas. Não foi acessado o provedor real nem credenciais do usuário.
- Consulta de séries em lotes de até três, processamento dos resultados em ordem original, cancelamento dos pedidos irmãos em falha, propagação da causa e transação SQLite existente preservada. Cada resposta continua limitada a 8 MiB e a importação a 2 milhões de itens. Lotes pequenos não são lazy loading de episódios; permanecem N pedidos e o provedor pode limitar concorrência. Contagem de títulos consultados na fase de importação e orientação no formulário para usar M3U quando a velocidade for prioritária. Dois testes HTTP sintéticos de concorrência/ordem e falha. CI nova pendente; sem SDK local e sem medição real. Próximo: avaliar carregamento de temporadas sob demanda sem perder favoritos e histórico, e medir download, gravação e indexação separadamente.

## 0.21.0 — Catálogo híbrido Xtream

- Catálogo básico com títulos consultáveis antes de episódios, quando a fonte nativa é lembrada. Títulos e pendências em SQLite; DPAPI preservado; faixas de fundo e seleção, coalescência por ID/geração na instância, retomada automática e retry de um minuto. Capas visíveis usam o cache existente. Sem novos trabalhos de fundo durante reprodução; cancelamento cooperativo.
- Sem SDK local e acesso Git direto nesta sessão. Testes e benchmark Windows ainda dependem da CI. Pesquisa global plana não inclui títulos sem episódios; pesquisa na galeria Séries sim. Não há preempção entre instâncias ou cache de episódios reaproveitado em reimportação; não declarar aceite integral.

## 0.21.1 — Cobertura e benchmark

- Acrescentados dois testes de integração com servidor sintético: prioridade da busca e retomada após reabrir SQLite, preservação de favoritos/histórico/progresso, e consulta compartilhada. Benchmark de 60 séries com atraso artificial de 15 ms por detalhe compara tempo para catálogo disponível e seleção; não é benchmark de provedor real. Filtros antecipados na agregação; CI pendente. A versão só deve ser distribuída após CI aprovada.

## 0.22.0 — Hotfix de capas

- CI 0.21.1 falhou em CS8999 no literal SQL de ChannelStore.Series.cs (run 49675128280). Corrigida a indentação e montagem de filtros; confirmação depende da nova CI. Capas automáticas e HTTP continuam opt-in, com oferta ao finalizar importação. M3U remoto resolve caminhos relativos sem herdar query; detalhes VOD examinam info, movie_data e raiz. Decoder existente preservado. Sem teste real no provedor e sem SDK local.

## 0.23.0 — Capas e atualização integrada

- Corrige fila de viewport interrompida enquanto importação está ativa; reagendamento após montagem e liberação. Fallback de filme com rota Xtream explícita e consentimento, sem transferir credenciais para outra origem; grava endereço cifrado se mídia ainda corresponder. Séries visíveis podem solicitar detalhes faltantes.
- Atualizador opt-in consulta somente releases do repositório fixo, verifica checksum e manifesto, extrai com limites e instala em pasta versionada por usuário, mantendo a anterior. Não há assinatura de editor nem garantia de rollback automático. CI 0.22.0 passou (49675496562), mas publicação falhou (49676160828) na verificação de tag; normalização de null adicionada, causa exata não comprovada. CI 0.23.0 e teste de provedor pendentes.

## 0.24.0 — Núcleo e distribuição

- Base 9d03b5a. CI 0.23 aprovada, publicação 49678241670 falhou porque a resposta JSON de tag ausente foi tratada como SHA. A rotina usa matching-refs com filtro exato e atesta o ZIP antes da publicação.
- Abertura, biblioteca, capas, sincronização, reprodução e atualização descritas no changelog. Debian x64, .NET 10.0.405, 305 testes aprovados, compilação cruzada WPF, PlaybackSmoke LibVLC 3.0.24 e InstallerSmoke PowerShell 7.7.1 com fixtures aprovados. FTS p95 de 1,90 e 4,75 ms com 50 e 200 mil itens sintéticos, sem WPF ou DPAPI. Trocas de mídia locais p95 de 212 ms em 20 amostras.
- CI Windows, atestação, publicação, atualização real entre binários, hardware alvo, provedor, TMDB e ensaio de 8 h ainda pendentes. O README aponta para a lista de releases e mantém a alternativa 0.19.0.
