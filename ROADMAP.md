# Roadmap — LKO PLAYER pessoal/local

Revisão de escopo aprovada pelo usuário em 15/12/2026. Substitui os requisitos de operação gerenciada da especificação Especificacao_Tecnica_IPTV_Windows.docx v1.0; o documento original permanece referência técnica histórica, não meta integral. O produto é um player Windows de uso próprio e local, sem fornecimento de conteúdo. A internet pode ser necessária para consumir fontes autorizadas, programação, imagens e atualização opcional; o aplicativo e o catálogo local não exigem cadastro ou servidor de ativação.

## Plano vigente — pesquisa comparativa de 17/12/2026

Prioridade: sair da lista de pequenos ajustes e fechar jornadas que o usuário consegue verificar no Windows. Esta sequência organiza as próximas entregas; não atribui números de versão nem remove os requisitos P0. Veja [evidências, referências e limites da comparação](docs/COMPARATIVO-PLAYERS.md) e a [matriz de aceite](docs/ACCEPTANCE.md). A manutenção existente pode avançar em paralelo, sem contar como fechamento destes marcos.

A 0.42.0 prioriza a abertura da aba Séries e a hierarquia da navegação. A confirmação com listas autorizadas e Windows real continua pendente; diagnóstico de abertura de um episódio específico é um caso separado.

| Ordem | Entrega | Resultado verificável |
|---|---|---|
| 1 · P0 | Séries Xtream que abrem mesmo com itens incompletos | Uma resposta com episódio válido e outro sem extensão mantém o válido acessível; o incompleto recebe estado claro, sem inventar extensão. Resposta parcial não apaga episódios bons do cache nem cruza fontes ou IDs de série. |
| 2 · P0 | Imagem certa no lugar certo | Pôster da série, fundo dos detalhes e miniatura do episódio têm papéis distintos. Usar os campos válidos do provedor, inclusive alternativas, sem trocar pôster por imagem arbitrária. Priorizar o que está na tela, tentar cache antes da rede quando aplicável e permitir reparar um título sem reimportar. |
| 3 · P0 | Buscar, abrir, voltar e continuar | Voltar de detalhes ou reprodução restaura lista, categoria, filtro, busca, página, rolagem e foco. Retomar usa o episódio e a posição corretos, inclusive com títulos iguais de fontes diferentes. Medir a jornada em catálogo grande e validar com teclado. |
| 4 · P0 | Saber por que algo não abriu | Separar estados e ações de fonte, catálogo, guia, imagens e reprodução. Distinguir dados ausentes/inválidos, falha HTTP, mídia indisponível e falha de decodificação; um problema não deve obrigar a recarregar tudo. Preservar dados salvos e manter diagnóstico sem credenciais. |
| 5 · P1 | Atalhos úteis da biblioteca | Considerar fixar grupos por fonte/tipo, origem visível na busca unificada e consultar o guia sem perder a TV atual. Só avançar sem comprometer desempenho ou os P0. |

**Validação comum:** medir tempo até o primeiro resultado e detalhe utilizável, tempo de retorno, p50/p95 e pico de memória em catálogo sintético comparável. Registrar separadamente teste automatizado de Windows e aceite em hardware modesto com fonte autorizada. Conservar SQLite, DPAPI, favoritos, histórico, backups, modo econômico e atualização opcional. O alvo permanece Windows pessoal/local; os apps mobile/TV são referências de fluxos, não um projeto de portar plataforma, trocar LibVLC por ExoPlayer ou adicionar revenda.

## Primeira entrega do plano — 0.41.0

- **Itens 1 e 2:** detalhes Xtream com resultado parcial seguro, fundo e miniatura independentes do pôster. O reparo pontual já funciona para séries Xtream nativas identificadas. Faltam aceite com fonte autorizada e cobertura das listas legadas sem vínculo inequívoco.
- **Item 3:** retorno dos detalhes para a galeria com contexto e atalho de retomada por série. Restauração a partir da home e ao sair da reprodução, e verificação em DPI/hardware reais, continuam pendentes.
- **Item 4:** diagnósticos distintos do guia XMLTV e associação por canal, sem substituir o guia salvo em caso de falha. Falhas de imagens e de reprodução ainda não têm diagnóstico integrado.
- **Medição:** benchmark sintético da jornada no catálogo local, separado da interface e do aceite Windows. Ver [estado](PROJECT_STATE.md) e [aceite](docs/ACCEPTANCE.md).

## Histórico de entregas e validações

## Validação da 0.40.0

- Testar terceiro reparo da mesma série já associada, sem apagar miniatura válida ou misturar origens.
- Verificar lista antiga intacta após cancelar a importação, consulta de busca obsoleta interrompida e temporadas Xtream salvas em caso de indisponibilidade.
- Confirmar no WPF o indicador de buffering no miniplayer e os estados do atualizador. [CI Windows aprovada](https://github.com/Kaihub12/LKO-PLAYER/actions/runs/50147648017) e [ZIP oficial publicado](https://github.com/Kaihub12/LKO-PLAYER/releases/tag/v0.40.0). Aceite em Windows real com fonte autorizada segue pendente.

## Validação da 0.39.0

- Confirmar galeria WPF com capa em cache antes da rede e atualização manual resistente a respostas tardias.
- Conferir histórico filtrado e episódios paginados, limites de importação M3U e consulta Xtream sob demanda.
- Validar busca, retomada, instalação, cancelamento do atualizador e ZIP oficial na CI Windows. Manter o aceite em hardware modesto e com fonte autorizada separado.

## Validação da 0.38.0

- Executar a galeria WPF sem rede de imagens: conferir a capa alternativa, a capa normal e o cartão legítimo sem imagem.
- Medir catálogo sintético grande; testar busca em atividade, episódios Xtream planos, retomada após salto e uma nova tentativa de atualização.
- CI Windows e ZIP oficial confirmados. A compatibilidade com catálogos autorizados reais e o uso prolongado em hardware modesto continuam como aceite separado.

## Validação da 0.37.0

- Confirmar no Windows a reabertura de uma capa alternativa sem rede, paginação de buscas amplas e preservação de categorias Xtream da fonte.
- Testar pausa/retomada durante buffering e cancelamento durante verificação do ZIP. A CI Windows e a publicação oficial foram confirmadas. Os cenários com catálogo autorizado real ainda precisam de validação.

## Validação da 0.36.0

- Abrir uma série sem capa, sair durante a consulta e voltar imediatamente. Conferir a nova tentativa e o cache após a resposta.
- Conferir fontes com listas de imagens e categorias inconsistentes. Verificar também a preservação de grupos válidos.

## Fora do escopo
- RF-05 integral: ativação por código, licença gerenciada, revogação remota, marca branca sincronizada.
- Painel web, ASP.NET Core/PostgreSQL para revenda, clientes, organizações, multiempresa, papéis administrativos, tokens de ativação, cobrança, nuvem obrigatória e testes exclusivamente associados.
- A autenticação exigida pelo provedor da fonte continua permitida. Não contornar DRM ou direitos de acesso.
- Recursos opcionais locais não são condição de conclusão do núcleo.

## Correção prioritária 0.30.0 — Artwork Recovery

- CI inicial falhou no teste de home; rolar até cartão, verificar Source real e testar separadamente transporte, decoder, cache e renderização. Não publicar por bypass da validação.

- Validar carregamento automático na home, galeria e linhas mesmo sem Source; retry limitado e diagnóstico sem segredos. A amostra de 15 imagens do provedor respondeu HTTP 200 no Windows. Confirmar renderização real com o usuário antes de considerar resolvido. Se persistir, instrumentar importação, SQLite e decodificação separadamente.

## 0.31.0 — Smart Catalog & Artwork Engine

- Implementadas as cinco primeiras prioridades de catálogo/capas: reconhecimento do link Xtream em lista nova lembrada, índice de capas por ID, reparação M3U legado sem reimportar, conciliação de identidade e serviço compartilhado. Validar com CI e catálogo real; depois compartilhar downloads concorrentes e priorizar fila por pesquisa.

## 0.32.0 — Priority Artwork & Metadata

- Fila limitada compartilhada, prioridade de seleção e busca, episódios sob demanda com fundo controlado, reaproveitamento persistente de miniaturas e atualização de metadados sem reimportação implementados. Validar CI/Windows e catálogo real; próximo: indicador de progresso e aceite de desempenho.

## 0.33.0 — Series Artwork Repair

- Validar diagnóstico de recuperação de capas com lista M3U legada sem fonte lembrada e títulos decorados. Confirmar quantidade de associações e renderização no Windows com o provedor real.

## 0.34.0 — Series Artwork Fallback

- Validar alternativas por ID quando cover falta ou falha, inclusive persistência e identidade. Acompanhar diagnóstico das séries que permanecem sem imagem, sem misturar homônimos.

## 0.35.0 — Xtream Connection

- Corrigir SQL do fallback de capas da 0.34.0, validar diagnóstico de conta, modo nativo em listas novas, consentimento para lembrar fonte e proteção da biblioteca legada. Validar CI e uso real antes de declarar concluído.

## Requisitos permanentes de entrega (P0 e opcionais)

| Prioridade | Entrega | Critério de aceite |
|---|---|---|
| P0 | Corrigir e validar CI vigente | Testes, build/publish win-x64, smoke; nenhuma regressão aberta |
| P0 | Biblioteca e navegação | Capas fornecidas pela fonte, cache limitado, galerias responsivas, filtros por tipo/categoria, detalhes reais quando disponíveis, favoritos de filmes/séries, temporadas, próximo episódio e progresso; pesquisa/paginação sem travar |
| P0 | Reprodução | HLS/TS/MP4 autorizados, áudio/legendas, volume, seek, tela cheia, retomada, reconexão limitada, erros claros, configurações de buffer e aceleração/decodificação, fallback controlado; testar no Windows |
| P0 | Fontes e EPG | Importação/atualização M3U local ou remota com cancelamento, listas grandes e rollback, fonte protegida opcionalmente lembrada, programação atual/próxima e grade, XMLTV seguro, sincronização e separação TV/VOD |
| P0 | Desempenho e armazenamento | Modo econômico persistente, cache de capas limitado em RAM/disco com descarte e limpeza, diagnóstico sanitizado, ausência de travamentos, benchmark com 50 mil itens e listas grandes; medir CPU/RAM/GPU e latência |
| P0 | Privacidade e confiabilidade | Proteção DPAPI nativa, não registrar segredos, backup/restauração local e exclusão controlada, preservar dados na migração e na atualização |
| P0 | Distribuição local | Executável x64 autônomo, instalador por usuário, atualização manual ou opcional segura com assinatura/verificação, rollback e preservação dos dados. Nenhuma ativação ou conta do aplicativo |
| P0 | Aceite real | Windows 10 legado/11 suportado conforme hardware, DPI 100–200%, teclado, 1366×768, testes de vídeo real autorizado, estabilidade de 8 h e trocas repetidas; registrar resultados e lacunas |
| P1 opcional | Personalização local | Perfis exclusivamente locais e controle parental opcional, atalhos editáveis, mini-player, segundo monitor, importador de API autorizada quando documentada |
| P2 opcional | Multiview | Só se necessário e suportado pelo hardware; não bloqueia conclusão P0 |

## Matriz de rastreabilidade
- RF-01 a RF-04: mantidos no núcleo local.
- RF-05: excluído, não contar como pendência.
- RF-06: mantido, atualização sem licenciamento remoto.
- RF-07: múltiplas listas mantidas; perfis, PIN parental e atalhos editáveis são melhorias locais P1, não obrigatórias para concluir P0.
- RF-08: melhorias locais P1/P2, sem painel.
- T01–T07, T09–T11: manter critérios aplicáveis ao player local; T08 restrito a privacidade e proteção local, sem testes de tenants ou tokens gerenciados. Metas da especificação são alvos de medição, não resultados garantidos.

## Conclusão
Validar todos os itens P0 aplicáveis, inclusive execução e reprodução real no Windows, segurança local e instalação/atualização. Compilação e smoke isolados não substituem aceite. P1/P2 podem permanecer no backlog após o núcleo estar validado. Se faltar hardware, certificado de assinatura ou mídia autorizada de teste, documentar o bloqueio sem inventar resultados; não declarar 100% nem pausar a automação por falsa conclusão. Atualizar PROJECT_STATE.md a cada entrega.

## Purple Cinema — reformulação solicitada em 15/12/2026

- Etapa 1 (0.1.0): tema roxo, navegação, pôsteres responsivos e prateleira de retomada; CI aprovada, inspeção visual pendente. Paginação limita a 50 cartões, não equivale a virtualização integral.
- Etapa 2 (0.2.0): prateleiras de filmes, séries, favoritos, TV e recentes, destaque com capa/sinopse e consentimento persistente implementados; CI pendente. Categorias na home e priorização por viewport ainda pendentes.
- Etapa 3: detalhes integrados, temporadas e episódios na página, progresso e conclusão real, Minha lista unificada.
- Etapa 4: player cinematográfico, controles compatíveis com superfície VLC WPF, buffering e próximo episódio configurável, TV e EPG integrados, busca unificada.
- Etapa 5: restantes P0 do roadmap, acessibilidade, benchmark, DPI, Windows real e distribuição segura. Sem efeitos pesados nem serviços de ativação.

### Integração seletiva do pacote Purple Cinema (0.3.0)

- Menu superior, linguagem visual de pôsteres e virtualização por linhas adaptados ao código existente. Não copiar serviços de rede, backup, player ou banco do protótipo. Próximas integrações: página de detalhes e temporadas, carregamento prioritário por viewport, player e TV, busca e backup multi-lista. Validar CI e inspeção WPF antes de declarar a etapa concluída.

### Capas e compatibilidade com fontes autorizadas
- 0.4.0: HTTP opcional, campos de imagem alternativos, logos, WebP e redirecionamentos; 195 testes passaram, mas build Release falhou por licença da biblioteca.
- 0.4.1: substituir decoder por SkiaSharp MIT; CI pendente. Validar antes de ampliar integração Xtream Codes, que passa a ser prioridade expressa do usuário (sem cadastro obrigatório no aplicativo, sem contorno de direitos de acesso). Próximos: importação autorizada com credenciais protegidas, categorias e metadados reais, catálogo transacional, testes sintéticos e validação de provedor autorizado; depois páginas de conteúdo, player e demais P0.

- 0.4.2: otimização de importação M3U, consultas de seções pequenas e compressão HTTP. CI e medição comparável pendentes; preservar transação e segurança. Priorizar carregamento por viewport e importador Xtream após validar estabilidade.

- 0.4.3: corrigir descarte de recursos SQLite após falha de limpeza de arquivo na CI 0.4.2; confirmar CI antes de ampliar a integração Xtream. Sem desabilitar testes nem alterar critérios de aceite.

- 0.5.0: entrada Xtream via exportação M3U Plus, importação transacional existente e capas da galeria por contêiner realizado. Cache em disco reutiliza a miniatura PNG sanitizada. Validar CI, fontes autorizadas e inspeção WPF. API JSON nativa, metadados detalhados, carregamento por viewport na home e medições comparáveis continuam pendentes.

- 0.6.0: modo Xtream JSON experimental com autenticação, categorias, TV, filmes e episódios por série. M3U mantido. Validação real, atualização incremental, detalhes VOD completos, formatos alternativos de servidor e latência de séries pendentes. Próximos: viewport na home, cache e interface.

- 0.7.0: viewport real na home e galeria, cancelamento de capas fora da tela, exclusão por chave e progresso por fase Xtream. Validar WPF, desempenho e redes reais; não confundir limite do cache com RAM total da UI.

- 0.8.0: detalhes de filmes e séries dentro da janela principal, temporadas/episódios paginados, atalhos de categorias e Minha lista combinada na home com filtros rápidos. Aceite WPF e navegação em hardware real pendentes; demais P0 mantidos.

- 0.9.0: seek interativo, indicador de buffering, próximo episódio configurável e EPG no cabeçalho da TV. Validar controles WPF, áudio e vídeo em hardware real; backup, distribuição e aceite continuam P0.

- 0.10.0: backup/restauração por lista e distribuição manual versionada. Ainda faltam backup global/configurações, assinatura confiável, atualização automática segura (opcional), inspeção Windows em hardware real e aceite de 8 h. Não declarar 1.0.0 estável.

- 0.10.1: priorizar falha relatada ao abrir Filmes. Corrigir binding de progresso e reagrupamento durante layout; validar galeria populada na CI e com catálogo real. Capas continuam pendentes.

## Histórico: ciclo de dez entregas após 0.10.1 (15/12/2026)

| Entrega planejada | Escopo | Aceite mínimo |
|---|---|---|
| 0.11.0 | Smart Artwork — campos, compatibilidade de URL e configuração visível | Testes sintéticos e CI Windows, verificar capas reais sem prometer compatibilidade universal |
| 0.12.0 | Xtream VOD Info sob demanda | get_vod_info só quando necessário; sem N+1 na importação; cache, timeout e segurança |
| 0.13.0 | Artwork Reliability | cache negativo temporário, retry limitado, diagnóstico sem segredos, fallback opcional de metadados documentado (sem chaves embutidas) |
| 0.14.0 | Fast Catalog | medir importação e busca, reduzir gargalos de listas grandes e séries sem perda de dados |
| 0.15.0 | Purple Cinema UI | corrigir cortes e escalas, navegação responsiva, teclado e smoke WPF preenchido |
| 0.16.0 | Player Reliability | seek, buffering, retomada, erros, reconexão e testes de formatos autorizados |
| 0.17.0 | Live TV & Search | EPG, pesquisa unificada, atualização de fontes com rollback |
| 0.18.0 | Backup Library | exportação/restauração multi-lista e preferências, sem sobrescrever dados |
| 0.19.0 | Distribution | ZIP oficial por versão aprovada, integridade, instalação/rollback e assinatura quando disponível |
| 0.20.0 | Release Readiness | matriz P0, testes de carga, estabilidade, acessibilidade e aceite real quando possível |

Sequência proposta, ajustável à CI e a regressões. Antes de lançar próxima entrega, validar hotfix 0.10.1 e corrigir qualquer falha crítica. Versões sem CI aprovada não recebem release; não declarar 1.0.0 até cumprir todos os P0. Não criar dez versões vazias; cada versão representa uma mudança funcional verificável.

- 0.12.0: implementado fallback Xtream VOD sob demanda para fontes lembradas nativas e exportação get.php, sem busca de terceiros nem consultas por filme durante a importação. Validação CI e provedores reais pendente. Para fontes não lembradas, reimportar marcando lembrar fonte; URLs não vinculadas são ignoradas.

- 0.13.0: cache negativo, retry HTTP limitado e diagnóstico agregado implementados. Fallback externo opcional (por exemplo, TMDB com chave do usuário) continua proposta, sem chave embutida e sem consulta externa implícita. Validar CI e fonte real.

- 0.14.0: Fast Catalog — FTS em lotes de 10 mil na transação, paginação de IDs antes de junções, índices categoria/tipo, consulta de séries sem predicados opcionais OR e sem contagem desnecessária em favoritos. Novas medições de galeria e busca de séries, dois testes de regressão. Validar benchmark antes de quantificar ganho; sem alteração de esquema incompatível com backups anteriores.

- 0.15.0: Purple Cinema UI — cartões proporcionais ao viewport, títulos longos em destaque, margens compactas, editor com rolagem, janela mínima 680×440 DIP e atalhos Ctrl+1 a Ctrl+5. Smoke em larguras lógicas 720/910/1366; não equivale a teste de DPI real. Validar CI e inspeção visual.

- 0.16.0: watchdog de abertura/buffering e cancelamento de reconexão, retry manual após erro; três testes de política. Ensaio prolongado, redes reais e investigação de RAM permanecem pendentes.

- 0.17.0: grade EPG sem VOD, reprodução por seleção do canal e atalhos de atualização de fonte/guia lembrados com rollback existente. Busca por canal e categorias mantida; busca global por título de programa não implementada. Validar CI e uso real.

- 0.18.0: backup de biblioteca em .lkolib com nomes, snapshots e preferências; restauração como novas listas após validar todos os arquivos. Sem overwrite, consentimentos de rede preservados; limites e hashes não substituem assinatura. Reversão de arquivos em melhor esforço, snapshots individuais não simultâneos. CI pendente.

- 0.19.0: distribuição — validação de caminhos/links/identidade, smoke de upgrade e rollback com fixtures não executáveis e teste real de instalação existente mantido; publicação em rascunho até ambos assets. Assinatura digital e aceite real pendentes. Rascunho incompleto exige intervenção/revisão, nunca substituir pacote existente.

- 0.20.0: Release Readiness — teste nativo de cancelamento de reconexão ao trocar mídia, abertura do binário instalado, reconciliação de releases faltantes e matriz P0 em docs/ACCEPTANCE.md. Fim da implementação das dez entregas, não aceite estável. CI e hardware real pendentes; automação continua em pendências P0.

- 0.20.1: reduzir latência da importação Xtream com lotes de três consultas de séries, contador e orientação de M3U. Validar CI e medição em fonte autorizada. Episódios sob demanda e métricas de fases continuam pendentes.

- 0.21.0: catálogo híbrido de séries para API nativa com fonte lembrada. Validação CI e benchmark, busca global de títulos sem episódios, refinamento de preempção e cache durante reimportação pendentes.


- 0.28.0 — Smart Viewport: concorrência compartilhada de capas automáticas de linhas e pôsteres, cancelamento ao minimizar e retomada do destaque. Consulta manual reaproveita capas existentes. Sem testes ou compilação por solicitação do usuário; critérios P0 de aceite e distribuição permanecem pendentes.


- 0.29.0 — Player Experience: estabilização visual do estado de buffer, feedback de som e atalhos, organização da página inicial do GitHub. Sem compilação ou testes por solicitação do usuário. Distribuição binária e aceite P0 permanecem pendentes.
