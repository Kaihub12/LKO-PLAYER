# Estado do projeto (15/12/2026)
**Implementado:** tela inicial com atalhos e contagens filtradas, nomes de listas, ordem alfabética, barra de reprodução, temporizador, saltos de 10 segundos, seletor de arquivos, limpeza de histórico por lista, diagnóstico local do SQLite, listas independentes com preservação do catálogo original, importação M3U (URL/arquivo, limites, validação da fonte e mensagens específicas para HTTP 401, 403 e 404), catálogo SQLite com FTS5, troca transacional,
categorias, pesquisa assíncrona com atraso de 250 ms, favoritos, histórico (filtro "Assistidos recentemente"), URLs cifradas com DPAPI, player LibVLC com 3 reconexões, tela cheia, atalhos, CI.

**Verificado em Linux com SDK 10.0.405** — 17 testes passaram em `dotnet test tests/Unit`. Compilação cruzada com `dotnet build src/Desktop.App -p:EnableWindowsTargeting=true` sem erros ou avisos.

**Pendente** — validar tela inicial, barra de reprodução, temporizador, saltos, troca de listas e execução no Windows, DPAPI e reprodução real. Conferir escopo com Especificacao_Tecnica_IPTV_Windows.docx quando disponível. Versões dos pacotes não foram verificadas na documentação oficial.

**Limitações:** listas numeradas independentes, sem exclusão; camada Application ainda não separada;
visual básico.

**Próximas tarefas:** 1) verificar publicação pelo CI Windows; 2) testar reprodução real; 3) excluir listas com confirmação; 4) validar os novos diálogos no Windows;
5) continuar assistindo e progresso de VOD; 6) EPG, filmes e séries; 7) painel e instalador.
