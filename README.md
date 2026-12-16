<div align="center">

<img src="docs/brand.svg" alt="LKO PLAYER — Purple Cinema" width="100%">

**Sua biblioteca. Seu player. Seu controle.**

Reprodutor IPTV pessoal para Windows, com interface cinematográfica roxa,  
TV ao vivo, filmes, séries e organização local da sua biblioteca.

[![Windows](https://img.shields.io/badge/Windows-x64-7854CF?style=flat-square)](#requisitos)
[![.NET](https://img.shields.io/badge/.NET-10-512BD4?style=flat-square)](#desenvolvimento)
[![Build](https://github.com/Kaihub12/LKO-PLAYER/actions/workflows/build.yml/badge.svg?branch=main)](https://github.com/Kaihub12/LKO-PLAYER/actions/workflows/build.yml)

[![Baixar ZIP Windows x64](https://img.shields.io/badge/BAIXAR_ZIP-Windows_x64-8B5CF6?style=for-the-badge)][zip-windows]

[**Releases**](https://github.com/Kaihub12/LKO-PLAYER/releases) · [Instalação](#baixar-para-windows) · [Recursos](#recursos) · [Roadmap](ROADMAP.md) · [Changelog](CHANGELOG.md)

</div>

---


> **Código-fonte 0.28.0 não testado:** [baixar ZIP da main](https://github.com/Kaihub12/LKO-PLAYER/archive/refs/heads/main.zip). O botão de download Windows continua apontando para o último pacote publicado, não para a 0.28.0.
>
> **0.27.0 não testada.** Atalhos novos no player: Page Up/Down troca de canal, ← → saltam 10 s em vídeos. Nas prateleiras, Shift + roda rola a fileira.

## Conheça o LKO PLAYER

Um player independente para organizar e reproduzir suas fontes autorizadas, sem conta obrigatória no aplicativo, assinatura de ativação ou painel de revenda. A biblioteca e as preferências ficam no computador.

### Purple Cinema

- Início com destaque, categorias, Minha lista e Continuar assistindo.
- Galerias responsivas de filmes e séries, capas sob demanda e detalhes integrados.
- Temporadas, episódios, favoritos e retomada de reprodução.
- Tema escuro roxo, sem prévias em vídeo ou efeitos gráficos pesados.

## Baixar para Windows

[**Baixar o ZIP Windows x64**][zip-windows] · [SHA-256][sha-windows] · [Publicações e notas](https://github.com/Kaihub12/LKO-PLAYER/releases)

[zip-windows]: https://github.com/Kaihub12/LKO-PLAYER/releases/download/v0.26.0/LKO-PLAYER-0.26.0-win-x64.zip
[sha-windows]: https://github.com/Kaihub12/LKO-PLAYER/releases/download/v0.26.0/LKO-PLAYER-0.26.0-win-x64.zip.sha256

O ZIP contém o aplicativo compilado, runtime .NET, LibVLC, instalador e manifesto SHA-256. Não é o ZIP do código-fonte.

1. Baixe o ZIP da release oficial ou consulte os builds de desenvolvimento na CI.
2. Extraia o ZIP inteiro em uma pasta.
3. Abra **Desktop.App.exe** ou instale conforme a seção abaixo.

A distribuição é pré-estável. Os links acima só avançam depois da publicação do pacote validado.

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

| Versão | Entrega |
|---|---|
| 0.1–0.4 | Purple Cinema, biblioteca, cache e otimizações |
| 0.5 | Login Xtream via M3U Plus |
| 0.6 | API Xtream JSON experimental |
| 0.7 | Capas por viewport e desempenho |
| 0.8 | Detalhes integrados e Minha lista |
| 0.9 | Player & TV |
| 0.10 | Backup por lista e distribuição local |
| 1.0 | Meta de estabilidade — ainda não lançada |

Ainda faltam aceite visual e teste prolongado de oito horas em Windows real, compatibilidade com provedores autorizados e assinatura Authenticode.

### Documentação

- [Roadmap e critérios de aceite](ROADMAP.md)
- [Estado do projeto e evidências](PROJECT_STATE.md)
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
