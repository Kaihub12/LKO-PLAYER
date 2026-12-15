# Estado do projeto (15/12/2026)
**Implementado:** tela inicial com atalhos e contagens filtradas, nomes de listas, ordem alfabética, barra de reprodução, temporizador, saltos de 10 segundos, seletor de arquivos, limpeza de histórico por lista, diagnóstico local do SQLite, listas independentes com preservação do catálogo original, importação M3U (URL/arquivo, limites, validação da fonte e mensagens específicas para HTTP 401, 403 e 404), catálogo SQLite com FTS5, troca transacional,
categorias, pesquisa assíncrona com atraso de 250 ms, favoritos, histórico (filtro "Assistidos recentemente"), URLs cifradas com DPAPI, player LibVLC com 3 reconexões, tela cheia, atalhos, CI.

**Verificado em Linux com SDK 10.0.405** — 19 testes passaram em `dotnet test tests/Unit`. Compilação cruzada com `dotnet build src/Desktop.App -p:EnableWindowsTargeting=true` sem erros ou avisos.

**Pendente** — validar tela inicial, barra de reprodução, temporizador, saltos, troca de listas e execução no Windows, DPAPI e reprodução real. Conferir escopo com Especificacao_Tecnica_IPTV_Windows.docx quando disponível. Versões dos pacotes não foram verificadas na documentação oficial.

**Limitações:** listas numeradas independentes, sem exclusão; camada Application ainda não separada.

**Próximas tarefas:** 1) verificar publicação pelo CI Windows; 2) testar reprodução real; 3) excluir listas com confirmação; 4) validar os novos diálogos no Windows;
5) continuar assistindo e progresso de VOD; 6) EPG, filmes e séries; 7) painel e instalador.

## Inicialização no Windows

- Adicionado Abrir.cmd para detectar SDK antigo e oferecer instalação via WinGet com confirmação. O pacote do CI inclui o iniciador e abre diretamente o executável.
- No Linux, os 17 testes passaram e a publicação Release autônoma win-x64 terminou com sucesso. Verificada a presença de Desktop.App.exe, CoreCLR, SQLite e LibVLC x64.
- O GitHub não retornou execuções para dcb60f0. O novo fluxo verifica abertura, resposta e encerramento da janela antes de disponibilizar o artefato. Ainda falta confirmar o resultado no Windows, testar o iniciador em um PC com SDK 8 e reproduzir mídia real.


## Interface e biblioteca

- O print enviado confirma que a versão anterior abriu a janela inicial no Windows. A versão atual separa início, catálogo, editor de lista e reprodução. A ilustração vetorial é local. A tela inicial usa os totais do catálogo e o último canal, sem armazenar endereços adicionais.
- Os testes de resumo cobrem lista vazia, conteúdo, favoritos, histórico, limpeza e canais removidos na reimportação. Os 19 testes passaram no Linux. Pacote win-x64 gerado com o SDK 10.0.405.
- A prévia no README simula a área útil do print fornecido. Conferir a renderização nativa no Windows, especialmente campos de busca, seletores, teclado, redimensionamento, retorno do player e tela cheia. O vídeo real e a proteção DPAPI continuam pendentes de validação.
