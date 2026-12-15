# Estado do projeto (14/12/2026)
**Implementado:** importação M3U (URL/arquivo, limites), catálogo SQLite com FTS5, troca transacional,
categorias, pesquisa assíncrona com atraso de 250 ms, favoritos, histórico (filtro "Assistidos recentemente"), URLs cifradas com DPAPI, player LibVLC com 3 reconexões, tela cheia, atalhos, CI.

**Não testado:** nada foi compilado nem executado. Versões dos pacotes não foram verificadas na documentação oficial.

**Limitações:** uma única fonte; sem distinção de erro de autenticação/formato; camada Application ainda não separada;
visual básico.

**Próximas tarefas:** 1) compilar e corrigir pelo CI; 2) testar reprodução real; 3) múltiplas fontes; 4) tela de diagnóstico;
5) continuar assistindo e progresso de VOD; 6) EPG, filmes e séries; 7) painel e instalador.
