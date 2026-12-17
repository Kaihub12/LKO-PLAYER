# Pesquisa de players → decisões para o LKO PLAYER

Revisão de 17/12/2026. Este documento fundamenta o [roadmap](../ROADMAP.md); não é inventário de recursos implementados nem comparação de velocidade entre concorrentes.

## IBO New e IBO Revenda

- [IBO New — Google Play](https://play.google.com/store/apps/details?id=com.ibonew.app) (`com.ibonew.app`): organiza TV, filmes e séries separadamente. A inspeção estática de uma [cópia arquivada](https://apkpure.net/ibonew/com.ibonew.app/download) expôs modelos distintos para imagens da série e do episódio, campos como `backdropPath` e referências a Glide e Media3.
- [IBO Revenda — Google Play](https://play.google.com/store/apps/details?id=com.colinet.boxv3) (`com.colinet.boxv3`): dá visibilidade a adicionar lista e à ajuda do revendedor. Uma [cópia arquivada](https://apkpure.net/colinet-box-v3/com.colinet.boxv3/download) inclui ExoPlayer, Glide e Realm, além de modelos de capa de temporada, miniatura e retomada. Para o LKO, a lição é tornar entrada, estado da fonte e retomada claros, não adotar o modelo comercial.
- Os pacotes arquivados foram examinados sem instalação nem execução. Símbolos indicam o que está empacotado, não o caminho executado, o funcionamento em qualquer provedor, nem uma vantagem de desempenho. Não foi localizado código-fonte público atribuível aos dois apps. As referências aos arquivos são para rastreabilidade, não recomendação de instalação.

## O que o LKO 0.40.0 faz hoje: amostras controladas

| Entrada | Resultado observado | Decisão |
|---|---|---|
| Um episódio válido e outro sem `container_extension` | A leitura rejeitou toda a resposta | P0: falhar por episódio, não por série; não inventar extensão; preservar registros válidos já salvos. |
| Imagem informada só em `info.backdrop_path` como lista | Série com episódio válido, sem imagem reconhecida no cenário | P0: tratar fundo separadamente do pôster, validando origem e campos. |
| Miniatura só em `episode.info.movie_image` | Episódio válido, sem miniatura reconhecida no cenário | P0: ler a miniatura onde está, priorizar cache e tela visível, e não aplicar a imagem de outro item. |

Base: [leitura de detalhes Xtream no código da 0.40.0](https://github.com/Kaihub12/LKO-PLAYER/blob/cd236bdebada5e30f0c1f86941a9ca27f824cf9f/src/Infrastructure/XtreamApiSource.cs#L275-L323). A amostra não usou catálogo ou credenciais reais. Não comprova que todo título ausente tem uma dessas causas, nem que o IBO abriria uma mídia específica.

## Referências complementares e sinais de uso

| Referência | O que interessa ao LKO | Limite da evidência |
|---|---|---|
| [IPTVnator — código aberto](https://github.com/4gray/iptvnator), [notas da v0.26](https://4gray.github.io/iptvnator/blog/v0-26-release-notes/), [relato Xtream](https://github.com/4gray/iptvnator/issues/1292) | Progresso do catálogo e do EPG separados, priorização do visível e cancelamento sem sacrificar dados já úteis. | Código de referência, não é o código do IBO; relato individual não mede desempenho comparável. |
| [Ibo Player](https://apps.apple.com/br/app/ibo-player/id1547652240) e [UHF](https://getuhf.com/) | Organização simples e busca fácil de localizar. Comentários isolados no Ibo pedem voltar na navegação ao vivo e pesquisar entre categorias. Aplicar ao Windows na forma de retorno previsível, busca contextual e origem identificável. | Ibo Player, IBO New e IBO Revenda são apps distintos. |
| [TiviMate](https://play.google.com/store/apps/details?id=ar.tvplayer.tv), [Sparkle TV](https://play.google.com/store/apps/details?id=se.hedekonsult.sparkle) e [Televizo](https://play.google.com/store/apps/details?id=com.ottplay.ottplay) | A amostra de avaliações valoriza simplicidade, busca e guia; cita problemas pontuais de seek, guia, navegação em séries longas e acesso ao guia durante a reprodução. Priorizar preservar contexto e explicar qual parte falhou. | Comentários de conveniência, sem afirmar frequência, causa técnica ou superioridade geral. |

As medidas propostas são do LKO: tempo para achar, abrir, voltar e retomar em Windows modesto; imagens corretas por tela; episódios válidos preservados. Não copiar código proprietário, substituir o motor por analogia, nem adicionar ativação, revenda ou backend obrigatório.
