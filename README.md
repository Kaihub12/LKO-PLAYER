<div align="center">

<img src="docs/brand.svg" alt="LKO PLAYER — Purple Cinema" width="100%">

# LKO PLAYER

**Sua biblioteca. Seu player. Seu controle.**

Player pessoal para Windows · TV ao vivo · Filmes · Séries

[![Windows](https://img.shields.io/badge/Windows-x64-7854CF?style=flat-square)](#requisitos)
[![Código-fonte](https://img.shields.io/badge/MAIN-0.42.0-6D28D9?style=flat-square)](#versão-de-desenvolvimento)
[![Pacote Windows](https://img.shields.io/badge/Windows%20ZIP-0.42.0-512BD4?style=flat-square)](#baixar-para-windows)

[![Baixar aplicativo Windows 0.42.0](https://img.shields.io/badge/BAIXAR_APLICATIVO-0.42.0_Windows_x64-8B5CF6?style=for-the-badge)][zip-windows]
[![Baixar código 0.42.0](https://img.shields.io/badge/BAIXAR_C%C3%93DIGO-0.42.0_main-4C1D95?style=for-the-badge)][zip-source]

[Releases](https://github.com/Kaihub12/LKO-PLAYER/releases) · [Instalação](#baixar-para-windows) · [Recursos](#recursos) · [Novidades](#novidades-da-0420) · [Roadmap](ROADMAP.md) · [Changelog](CHANGELOG.md)

</div>

---

## Escolha seu download

| Pacote | Versão | Conteúdo |
|---|---|---|
| [Aplicativo Windows x64][zip-windows] | **0.42.0** | Executável, runtime, LibVLC, instalador e manifesto. Pré-release oficial. |
| [Código-fonte da main][zip-source] | **0.42.0** | Requer SDK .NET 10. Consulte a [CI Windows](https://github.com/Kaihub12/LKO-PLAYER/actions/workflows/build.yml). |

[zip-source]: https://github.com/Kaihub12/LKO-PLAYER/archive/refs/heads/main.zip

> O ZIP de código-fonte não é o instalador. O binário oficial só muda após a validação no GitHub Actions. O atualizador do aplicativo continua usando as releases oficiais com verificação de integridade.

## Novidades da 0.42.0

Navegação com os destinos principais em destaque e uma aba Séries que mantém a página já carregada em caso de erro. Listas com episódios sem numeração reconhecível podem exibi-los como avulsos. O ZIP acima passou pela [CI Windows](https://github.com/Kaihub12/LKO-PLAYER/actions/runs/50415424586) e teve a [publicação verificada](https://github.com/Kaihub12/LKO-PLAYER/actions/runs/50416269426).

## Novidades da 0.41.0

Episódios válidos aparecem mesmo quando a resposta Xtream é parcial. Nos detalhes, fundo e miniatura têm lugar próprio, e **Continuar** recupera a posição salva na série. Ao voltar dos detalhes, a galeria recupera o ponto da busca; erros do guia ficam separados e não removem o guia salvo. A tabela acima indica qual ZIP já foi publicado.

## Novidades da 0.40.0

O número ao lado do logo identifica o aplicativo aberto, inclusive quando executado direto do ZIP. A tela Desempenho distingue a versão em uso, o pacote publicado e uma publicação ainda incompleta. Também preservamos capas válidas durante o reparo e exibimos os episódios já salvos sem esperar a resposta do Xtream.

## Novidades da 0.39.0

Capas alternativas locais antes da rede, busca e paginação mais leves, importação M3U com menos alocações, mais formatos de episódios Xtream, saltos mais previsíveis no vídeo e atualizador com progresso e cancelamento melhorados. Veja as 18 mudanças no [changelog](CHANGELOG.md).

## Novidades da 0.38.0

Busca mais leve em favoritos e histórico, menos cópias na importação M3U, compatibilidade com mais formatos de episódios Xtream, gravação da posição após saltos ignorados pelo player e nova tentativa no download de atualizações. O teste da galeria cobre a capa alternativa em cache sem rede.

## Novidades da 0.37.0

Capas alternativas de séries reaproveitadas sem rede, busca alfabética mais leve, categorias Xtream mais consistentes, ajuste na retomada em buffering e cancelamento durante a verificação da atualização.

## Novidades da 0.36.0

Ao cancelar uma consulta de capa de série, o player libera a próxima tentativa sem esperar 90 segundos. O Xtream aceita listas de imagens nos campos de capa de canais, filmes e séries. A importação ignora IDs de categoria inválidos e usa a categoria informada no item quando disponível.

## Novidades da 0.35.0

Teste de conexão Xtream com status e validade da conta, conexões ativas e limite quando informados pela fonte. API nativa recomendada em listas novas, opção de lembrar fonte protegida no formulário. Corrige SQL do fallback de capas.

## Novidades da 0.34.0

Alternativas de capas de séries por `series_id`: quando a capa inicial está ausente ou falha, consulta os detalhes do provedor para outros endereços válidos. Cache protegido, concorrência limitada e sem reimportar episódios.

## Novidades da 0.33.0

Reparo de séries com consulta direta a `get_series`, diagnóstico das associações, suporte explícito a listas sem fonte lembrada e conciliação conservadora de títulos decorados. Use **Mais e configurações → Reparar capas de séries** após atualizar.

## Novidades da 0.32.0

**Priority Artwork & Metadata** — downloads compartilhados por chave, seleção e pesquisa prioritárias, recuperação de miniaturas do disco, episódios independentes das capas e botão **Atualizar metadados** nos detalhes. Validação Windows e pacote 0.32.0 pendentes.

## Novidades da 0.31.0

**Smart Catalog & Artwork Engine** — reconhecimento de links Xtream em novas listas lembradas, índice de capas independente dos episódios e ação **Mais e configurações → Reparar capas de séries** para listas M3U Xtream existentes. Mantém chaves, favoritos e histórico. A compilação da 0.31.0 ainda não foi confirmada; o download oficial permanece 0.30.0 até a publicação.

## Novidades da 0.30.0

**Artwork Recovery** — usa a área do cartão para iniciar a consulta de imagens mesmo sem bitmap, reage a alterações de tamanho, tenta novamente uma vez e contabiliza falhas da fila de capas. A primeira CI compilou, mas o teste da home falhou; o ajuste adiciona antecipação limitada, diagnóstico de cache e validação de JPEG/PNG. A nova validação Windows e o pacote 0.30.0 estão pendentes; o link de download continua apontando para o pacote anterior até a publicação.

## Novidades da 0.29.0

**Player Experience** — indicação de buffer com atraso de 350 ms durante reprodução para evitar piscadas breves, estados de pausa/abertura/reconexão mais coerentes, ícone e dica de volume atualizados, atalhos de tela cheia e mute protegidos contra repetição involuntária. Inclui melhorias de capas e viewport das versões anteriores.

## Versão de desenvolvimento

Para usar o [ZIP da main][zip-source] (0.42.0), extraia tudo em uma pasta no Windows e abra `Abrir.cmd`. É necessário o SDK .NET 10; o script orienta a instalação quando necessário. Para apenas instalar e usar, prefira o pacote Windows publicado.

## Conheça o LKO PLAYER

Um player independente para organizar e reproduzir suas fontes autorizadas, sem conta obrigatória no aplicativo, assinatura de ativação ou painel de revenda. A biblioteca e as preferências ficam no computador.

### Purple Cinema

- Início com destaque, categorias, Minha lista e Continuar assistindo.
- Galerias responsivas de filmes e séries, capas sob demanda e detalhes integrados.
- Temporadas, episódios, favoritos e retomada de reprodução.
- Tema escuro roxo, sem prévias em vídeo ou efeitos gráficos pesados.

## Baixar para Windows

[**Baixar o ZIP Windows x64 — 0.42.0**][zip-windows] · [SHA-256][sha-windows] · [Publicações e notas](https://github.com/Kaihub12/LKO-PLAYER/releases)

[zip-windows]: https://github.com/Kaihub12/LKO-PLAYER/releases/download/v0.42.0/LKO-PLAYER-0.42.0-win-x64.zip
[sha-windows]: https://github.com/Kaihub12/LKO-PLAYER/releases/download/v0.42.0/LKO-PLAYER-0.42.0-win-x64.zip.sha256

O ZIP contém o aplicativo compilado, runtime .NET, LibVLC, instalador e manifesto SHA-256. Não é o ZIP do código-fonte.

1. Baixe o ZIP da release oficial ou consulte os builds de desenvolvimento na CI.
2. Extraia o ZIP inteiro em uma pasta.
3. Abra **Desktop.App.exe** ou instale conforme a seção abaixo.

A distribuição é pré-estável. Os links só avançam após a publicação e conferência da integridade do pacote. Uma compilação bem-sucedida não substitui testes.

### Instalação por usuário

Nos pacotes aprovados a partir da 0.10.0, extraia todos os arquivos e, com o player fechado, execute pelo PowerShell 7:

```powershell
pwsh -File .\Instalar.ps1
```

Na versão 0.25.0, abra **Desempenho → Voltar à versão anterior** para restaurar a instalação local. O botão mostra a versão disponível e só aparece na instalação ativa se houver uma cópia anterior com hash do manifesto registrado. O player verifica os arquivos antes de abrir a cópia. Seus dados ficam na pasta original.

Também é possível voltar pelo PowerShell 7 com o aplicativo fechado.

```powershell
pwsh -File .\Instalar.ps1 -Rollback
```

O instalador verifica o manifesto SHA-256, mantém pastas versionadas e cria um atalho. Os dados ficam em `%LOCALAPPDATA%\IptvDesktop`. O manifesto verifica integridade, mas não substitui assinatura digital do editor. Baixe somente do repositório confiável. A CI da 0.25.0 verificou instalação, retorno à 0.24.0 e reabertura dos dois executáveis pelo instalador PowerShell.

## Recursos

| Área | Funcionalidades |
|---|---|
| Fontes | M3U/M3U8 local e remoto; Xtream Codes via M3U Plus e API JSON experimental; atualização de fonte lembrada |
| TV ao vivo | Categorias, logos, EPG XMLTV, guia multicanal, programação atual e próxima |
| Filmes e séries | Pôsteres, sinopses e ano quando fornecidos; temporadas, episódios e detalhes integrados |
| Reprodução | LibVLC, HLS/TS/MP4 compatíveis, áudio e legendas disponíveis, tela cheia, volume, seek, retomada e próximo episódio opcional |
| Biblioteca | Múltiplas listas, pesquisa, paginação, favoritos e histórico |
| Desempenho | Importação progressiva, SQLite/FTS, cache limitado, carregamento por viewport e modo econômico |
| Privacidade | Credenciais protegidas por DPAPI CurrentUser; capas automáticas mediante consentimento |
| Backup (0.10.0) | Snapshot por lista e restauração como nova lista; testes unitários aprovados |

O LKO PLAYER **não fornece conteúdo, assinaturas, listas ou credenciais**, não contorna DRM e depende das permissões e formatos oferecidos pela sua fonte.

## Primeiros passos

- Na home, escolha **Abrir arquivo** ou **Usar link**. No importador, selecione **Xtream** para informar servidor, usuário e senha.
- Prefira HTTPS. HTTP sem criptografia deve ser permitido apenas para fontes confiáveis.
- Para capas e logos automáticos, abra **Mais e configurações > Desempenho** e habilite a opção correspondente. Para consultar o TMDB quando faltarem capas de filmes Xtream, configure também a variável local `LKO_TMDB_READ_TOKEN` com seu token de leitura. Só há consulta com ID de filme fornecido pelo provedor. This product uses the TMDB API but is not endorsed or certified by TMDB.
- Para TV, importe um guia XMLTV local ou remoto no menu **Importar EPG**. O guia pode ser atualizado automaticamente enquanto o aplicativo estiver aberto, se a fonte for lembrada.
- Para manter bibliotecas separadas, use **Nova lista**. Ao alternar de M3U para Xtream JSON, prefira criar outra lista para preservar as associações anteriores de progresso e favoritos.

### Atualização por seção e busca na 0.26.0

Para fontes da API Xtream nativa com **Lembrar a fonte** ativado, abra **Mais e configurações → Atualizar lista**. Escolha **TV ao vivo**, **Filmes**, **Séries** ou **Atualizar tudo**. A atualização parcial consulta apenas as categorias e os títulos da seção escolhida. Se houver erro, cancelamento ou uma seção vazia, os dados anteriores permanecem. Arquivos M3U e M3U Plus continuam com atualização integral.

Na **Biblioteca**, digite o nome para ver até 12 séries ainda em sincronização. Selecione uma para priorizar a consulta dos episódios. Para outro servidor ou usuário Xtream, crie uma **Nova lista**. Isso mantém atividades de contas com IDs iguais em bibliotecas distintas.

### Player externo na 0.26.0

Durante a reprodução, escolha **Áudio / CC ⋯ → Abrir em player externo** e selecione um executável local confiável. O caminho vale só na sessão. A cada abertura, o aplicativo pede confirmação antes de entregar o endereço HTTP ou HTTPS ao programa. O endereço pode incluir credenciais visíveis na linha de comando e no histórico do outro programa. Use o LibVLC integrado para evitar esse compartilhamento.

### Atualizar dentro do aplicativo

Desde a 0.24.0, a verificação ao abrir é opcional. Na 0.25.0 é possível acompanhar o download e cancelar antes da reinicialização. O player exige confirmação e compara o ZIP ao artefato do build aprovado. Se os metadados da CI expirarem, use a publicação oficial para instalação manual. Para verificar agora, abra **Desempenho > Atualizar pelo GitHub**. O aplicativo verifica versões publicadas com ZIP e SHA-256, instala lado a lado em `%LOCALAPPDATA%\LKO Player` e reinicia. Os dados de biblioteca permanecem em `IptvDesktop`. O checksum e o manifesto não equivalem a assinatura digital; confie somente no repositório oficial. A primeira versão com o botão precisa ser instalada manualmente.

### Atalhos

| Atalho | Função |
|---|---|
| Ctrl+K | Buscar |
| Espaço | Pausar/retomar durante reprodução, fora de controles interativos |
| F / Alt+Enter | Alternar tela cheia |
| Ctrl+P | Alternar o mini-player sempre visível durante a reprodução (0.25.0) |
| Backspace | Voltar ao canal anterior |
| Page Up / Page Down | Canal anterior / seguinte (desde 0.27.0) |
| ← / → | Retroceder / avançar 10 s em VOD (desde 0.27.0) |
| ↑ / ↓ | Ajustar volume (desde 0.27.0) |
| Esc | Sair do mini-player, da tela cheia ou dos detalhes |
| M | Silenciar |

## Desempenho medido

Resultados da [CI Windows x64 da 0.25.0](https://github.com/Kaihub12/LKO-PLAYER/actions/runs/49766699111) com catálogos sintéticos e DPAPI.

| Métrica | Resultado |
|---|---:|
| Testes unitários e de integração | 314 aprovados |
| WPF com biblioteca vazia, até responder | 1,540 s |
| WPF ociosa com biblioteca vazia | 126,5 MiB de memória residente e 0,00% de CPU em 10 s |
| Da digitação até o resultado na WPF, 180 itens | 95 ms |
| Importação M3U e SQLite, 50 mil / 200 mil | 7,49 s / 21,79 s |
| Pesquisa FTS5 sem interface, p95, 50 mil / 200 mil | 1,91 ms / 4,72 ms |
| 20 trocas de mídia até o primeiro quadro, p95 | 213 ms |

As medições no executor do GitHub não incluem o download da lista ou o uso prolongado em hardware doméstico.

O modo Econômico reduz miniaturas de 340 para 160 px, limita a uma solicitação simultânea de imagem e reduz a cota do cache em RAM de 24 para 6 MiB e em disco de 300 para 60 MB. As cotas não representam a memória total do aplicativo.

## Backup e segurança

Em **Mais e configurações > Backup da lista**, salve um arquivo novo `.lkobak` fora da pasta de dados. **Restaurar lista** cria outra lista sem substituir as existentes.

O backup inclui catálogo, fontes protegidas, favoritos, histórico, progresso e EPG. Não inclui o nome da lista nem preferências globais. Use somente backups próprios e confiáveis no mesmo contexto de proteção do usuário Windows; não compartilhe o arquivo. A proteção DPAPI não torna o arquivo inteiro criptografado ou assinado.

## Requisitos

- Windows x64; compatibilidade final com Windows 10/11 ainda sujeita a testes em hardware real.
- Espaço disponível para o pacote, catálogo e cache.
- Conexão à internet para fontes remotas autorizadas, EPG e imagens.
- .NET 10 SDK somente para compilar o código-fonte.

## Desenvolvimento

```powershell
git clone https://github.com/Kaihub12/LKO-PLAYER.git
cd LKO-PLAYER
.\Abrir.cmd
```

Para atualizar uma cópia já clonada:

```powershell
git pull --ff-only; if ($LASTEXITCODE -eq 0) { .\Abrir.cmd }
```

Testes e publicação:

```powershell
dotnet test tests/Unit
dotnet run --project tests/PlaybackSmoke -c Release
dotnet run --project tools/CatalogBenchmark -c Release -- 50000
dotnet publish src/Desktop.App -c Release -r win-x64 --self-contained -o out
```

**Arquitetura:** C# / .NET 10 · WPF · LibVLCSharp · SQLite/FTS · SkiaSharp · DPAPI.

## Evolução

**Próximos passos:** validar a navegação e as imagens com fonte autorizada no Windows, ampliar o retorno a partir da reprodução, validar o reparo nas fontes autorizadas e concluir os diagnósticos por etapa. Veja o [roadmap](ROADMAP.md) e a [pesquisa comparativa](docs/COMPARATIVO-PLAYERS.md).

| Versão | Entrega |
|---|---|
| 0.1–0.4 | Purple Cinema, biblioteca, cache e otimizações |
| 0.5 | Login Xtream via M3U Plus |
| 0.6 | API Xtream JSON experimental |
| 0.7 | Capas por viewport e desempenho |
| 0.8 | Detalhes integrados e Minha lista |
| 0.9 | Player & TV |
| 0.10 | Backup por lista e distribuição local |
| 0.26 | Atualização Xtream por seção, busca unificada e player externo |
| 0.27 | Polimento Purple Cinema (código não testado) |
| 0.28 | Smart Viewport (código não testado) |
| 0.29 | Player Experience (código não testado) |
| 1.0 | Meta de estabilidade — ainda não lançada |

Ainda faltam aceite visual e teste prolongado de oito horas em Windows real, compatibilidade com provedores autorizados e assinatura Authenticode.

### Documentação

- [Roadmap e critérios de aceite](ROADMAP.md)
- [Estado do projeto e evidências](PROJECT_STATE.md)
- [Pesquisa comparativa de players](docs/COMPARATIVO-PLAYERS.md)
- [Matriz de aceite e protocolo Windows](docs/ACCEPTANCE.md)
- [Histórico de versões](CHANGELOG.md)
- [Teste de reprodução LibVLC](tests/PlaybackSmoke/README.md)
- [Benchmark de catálogo](tools/CatalogBenchmark/README.md)
- [Regras de desenvolvimento](AGENTS.md)

---

<div align="center">

**LKO PLAYER · Purple Cinema**  
Desenvolvido para uso pessoal, com foco em privacidade, organização e desempenho.

</div>

### Backup completo da biblioteca (a partir da 0.18.0, após CI aprovada)

No menu **Mais e configurações**, use **Backup completo** para guardar todas as listas, nomes e preferências em `.lkolib`. **Restaurar biblioteca** cria listas novas, valida os arquivos e permite aplicar preferências separadamente, sem mudar o consentimento de rede. Use apenas arquivos próprios do mesmo usuário Windows; o pacote não é integralmente criptografado nem assinado. Limites: 64 listas, 8 GiB no total e 2 GiB por lista.

### Verificar o ZIP oficial

Baixe o ZIP e o arquivo `.sha256` da mesma publicação. Antes de extrair, compare o hash com o resultado de `Get-FileHash -Algorithm SHA256 .\LKO-PLAYER-0.24.0-win-x64.zip`, ajustando o nome à versão baixada. Se o hash divergir, descarte o arquivo. A partir da 0.24.0, o GitHub também permite verificar a procedência pelo comando `gh attestation verify .\LKO-PLAYER-0.24.0-win-x64.zip --repo Kaihub12/LKO-PLAYER`. A atestação cobre o ZIP e o fluxo de publicação. O executável ainda não tem assinatura Authenticode.

## Preparação para 1.0

Consulte [a matriz de aceite P0](docs/ACCEPTANCE.md). A 0.20.0 encerra a implementação do ciclo de dez entregas, não o aceite integral do produto. O teste de longa duração em Windows real, DPI, fonte autorizada, desempenho em hardware modesto e assinatura permanecem pendentes.
