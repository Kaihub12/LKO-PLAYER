# Estado do projeto (15/12/2026)
**Implementado:** tela inicial com atalhos e contagens filtradas, gestão de listas com exclusão confirmada, ordem alfabética, barra de reprodução, temporizador, saltos de 10 segundos, seletor de arquivos, limpeza de histórico por lista, diagnóstico local do SQLite, listas independentes com preservação do catálogo original, importação M3U (URL/arquivo, limites, validação da fonte e mensagens específicas para HTTP 401, 403 e 404), catálogo SQLite com FTS5, troca transacional,
categorias, pesquisa assíncrona com atraso de 250 ms, favoritos, histórico (filtro "Assistidos recentemente"), URLs cifradas com DPAPI, player LibVLC com 3 reconexões, tela cheia, atalhos, CI.

**Verificado em Linux com SDK 10.0.405** — 26 testes passaram em `dotnet test tests/Unit --no-restore -c Release`. Compilação cruzada com `dotnet build src/Desktop.App -p:EnableWindowsTargeting=true` sem erros ou avisos.

**Pendente** — validar tela inicial, barra de reprodução, temporizador, saltos, troca de listas e execução no Windows, DPAPI e reprodução real. Conferir escopo com Especificacao_Tecnica_IPTV_Windows.docx quando disponível. Versões dos pacotes não foram verificadas na documentação oficial.

**Limitações:** a camada Application ainda não foi separada.

**Próximas tarefas:** 1) verificar publicação pelo CI Windows; 2) testar reprodução real; 3) validar os diálogos de importação e exclusão no Windows;
4) continuar assistindo e progresso de VOD; 5) EPG, filmes e séries; 6) painel e instalador.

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
