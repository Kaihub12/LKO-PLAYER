# Aceite P0 — LKO PLAYER local

Auditoria em 15/12/2026. Escopo normativo: ROADMAP.md. Nenhum percentual de produto concluído sem aceitação de todos os critérios. As dez entregas 0.11.0–0.20.0 representam implementação, não certificação de estabilidade.

## Evidências confirmadas antes da 0.20.0
- CI 0.17.0: https://github.com/Kaihub12/LKO-PLAYER/actions/runs/49670425822 — success.
- CI 0.18.0: https://github.com/Kaihub12/LKO-PLAYER/actions/runs/49670606554 — success.
- CI 0.19.0: https://github.com/Kaihub12/LKO-PLAYER/actions/runs/49671154999 — success; inclui smoke de instalação, upgrade e rollback com fixtures.
- Release 0.19.0: ZIP e SHA-256 enviados, não draft. Releases 0.17/0.18 ausentes na consulta durante auditoria: reconciliação adicionada, resultado ainda pendente.
- CI 0.20.0: pendente; não presumir aprovação.

| P0 | Evidência automatizada | Falta para aceite |
|---|---|---|
| CI vigente | build Windows x64, unitários, smoke de player/galeria/instalação | Aprovação da CI 0.20.0 e correção de qualquer regressão |
| Biblioteca | dados sintéticos, paginação, galeria responsiva, filtros, favoritos, progresso, URLs e cache de capas | Capas e metadados de fonte autorizada real, inspeção de detalhes e navegação |
| Reprodução | MP4/TS/HLS locais sintéticos, 20 trocas, pausa, seek e retomada; watchdog unitário | Áudio/legendas, GPU e decodificação reais, rede instável, oito horas |
| Fontes e EPG | testes de M3U/Xtream, transação, XMLTV, separação VOD e TV | Importação/refresh de provedor real, teste manual do guia |
| Desempenho | benchmark 50 mil itens; caches limitados, modo econômico | Comparação controlada em hardware modesto; CPU/RAM/GPU, latência e listas maiores; investigar pico de RAM |
| Privacidade | DPAPI Windows sintética, backups e restauração unitários | Restaurar biblioteca real, conferir persistência/ausência de segredos em logs; hashes não autenticam pacote |
| Distribuição | ZIP oficial, SHA-256, instalação x64, rollback com fixtures | Assinatura digital; rollback de binários reais, atalho e atualização em máquina de teste |
| Aceite real | runner Windows e galeria em larguras lógicas 720/910/1366 DIP | Windows 10/11 reais, 1366×768, DPI 100/125/150/200%, teclado, sessão contínua 8h e trocas repetidas |

## Casos do plano vigente e cobertura parcial na 0.41.0

A 0.41.0 acrescenta regressões sintéticas de resposta parcial Xtream, funções das imagens e persistência, retomada por identidade reparo pontual de imagens sem reimportar e guia XMLTV. Há teste automatizado WPF para voltar dos detalhes à galeria e verificar o atalho de retomada. O benchmark mede as consultas ao catálogo local, não a interface. A execução desses cenários no Windows depende da CI; o aceite manual de todos os casos abaixo segue pendente.

A [CI da 0.40.0](https://github.com/Kaihub12/LKO-PLAYER/actions/runs/50147648017) e a [publicação do ZIP](https://github.com/Kaihub12/LKO-PLAYER/releases/tag/v0.40.0) foram verificadas. Isso não aprova os novos casos do [roadmap](../ROADMAP.md), nem substitui Windows real.

| Caso | Evidência exigida na entrega |
|---|---|
| Resposta Xtream parcial | Fixture com episódios válido e inválido na mesma série: manter o válido, não inferir extensão, preservar cache e progresso; conferir que outra fonte/série não recebe dados da primeira. Windows: abrir o episódio válido e ver um estado claro para o indisponível. |
| Imagens por função | Provar casos de pôster válido, alternativa em cache sem rede, só fundo, miniatura de episódio em metadados aninhados e nenhuma imagem. No WPF, fundo não ocupa automaticamente todo campo de pôster; homônimos não compartilham imagem; reparo de um título não reimporta a lista. |
| Voltar e retomar | Buscar em catálogo grande, descer na lista, abrir detalhes, reproduzir e voltar com mouse e teclado. Comparar fonte, categoria, filtro, busca, página, rolagem e foco; retomar o mesmo episódio na posição salva. Incluir 1366×768 e escala de 100% e 200%. |
| Diagnóstico localizado | Simular ausência de metadados, erro da fonte, falha de imagem, guia sem correspondência e erro de reprodução. Cada estado indica a ação pertinente e mantém biblioteca e atividade; logs de suporte sem URL de mídia, usuário, senha ou tokens. |
| Desempenho e aceite real | Antes/depois com mesma versão de fixture, máquina, perfil de cache e catálogo; registrar p50/p95 da busca/detalhe, latência até retorno e pico de RAM. Em Windows modesto com fonte autorizada, registrar o que abriu e o estágio do que falhou, separadamente dos dados sintéticos. |

## Aba Séries e navegação (0.42.0)

- Abrir Séries com catálogo local já preenchido, inclusive sem conexão; capas não devem bloquear a seleção de títulos.
- Com a mesma consulta visível, provocar uma falha transitória, verificar que os títulos já exibidos não somem e repetir a consulta sem reimportar. Testar também primeira consulta, busca sem resultados e troca de lista enquanto uma consulta anterior está pendente.
- Navegar por Início, TV, Filmes e Séries em janela estreita e pelo teclado. Conferir que busca, categorias, favoritos, manutenção, temporadas e episódios continuam acessíveis.
- Conferir a jornada no Windows e em uma biblioteca autorizada real separadamente. Testes com catálogos sintéticos não identificam por si só a causa no provedor.

## Protocolo manual pendente
Usar somente fonte própria/autorizada, sem publicar URL, usuário ou senha. Anotar versão e commit do manifesto, Windows, CPU, GPU, RAM, resolução, escala e perfil de desempenho. Conferir hash do ZIP antes da instalação. Fazer backup antes de atualizar.
1. Importar fonte local e fonte autorizada, cancelar atualização no meio e comprovar catálogo anterior.
2. Abrir Início/Filmes/Séries/TV, navegar por teclado, alterar DPI/resolução, verificar capas, detalhes e recuperação de foco.
3. Reproduzir HLS/TS/MP4 autorizados, testar áudio, legendas, pause/seek, retomada, troca repetida, desconexão e recuperação; registrar erros sem segredos.
4. Registrar CPU/RAM/GPU, p50/p95 de troca, quantidade de itens, modo econômico/normal; separar aplicativo, catálogo e decoder. Realizar sessão de oito horas com registro de falhas e crescimento de memória.
5. Fazer backup de todas as listas, restaurar como novas e conferir favoritos, histórico e posições. Instalar versão anterior e nova, verificar abertura e rollback real sem perda de dados.
6. Registrar cada resultado como aprovado, falhou ou não executado, com evidência sanitizada. Não marcar como aprovado um item sem ensaio correspondente.

Certificado de assinatura e hardware/fonte de teste não disponíveis nesta sessão. Não publicar 1.0 estável antes do aceite P0.
