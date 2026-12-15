# LKO PLAYER para Windows
Reprodutor para Windows de fontes **autorizadas**. Não fornece canais nem listas.

## Abrir no Windows x64

Na pasta do repositório, execute no PowerShell:

```powershell
git pull --ff-only; if ($LASTEXITCODE -eq 0) { .\Abrir.cmd }
```

Também é possível clicar duas vezes em **Abrir.cmd**. Se o SDK ativo for antigo (erro NETSDK1045), o iniciador oferece a instalação do SDK .NET 10 x64 pelo WinGet. Confirme com **S** para instalar. O .NET 8 pode continuar instalado.

Para usar sem compilar, procure uma execução bem-sucedida de **build** na [página de Actions](https://github.com/Kaihub12/LKO-PLAYER/actions/workflows/build.yml). Com uma conta GitHub conectada, baixe o artefato `iptv-…`, extraia o ZIP inteiro e abra **Desktop.App.exe**. Esse pacote inclui o runtime do .NET. A disponibilidade depende da conclusão e retenção dos artefatos.

## Início

A tela inicial mostra a lista ativa, o número de canais exibidos e as categorias disponíveis. Selecione **Canais** para limpar os filtros, **Favoritos** para ver os canais marcados ou **Recentes** para consultar o histórico. Dê dois cliques em um canal para assistir. **Parar** retorna ao início.

## Progresso estimado

**50% dos marcos implementados** · 6 de 12, com peso igual, segundo o [estado do projeto](PROJECT_STATE.md). A estimativa é provisória até a conferência da especificação original. Cada marco representa uma entrega e pode exigir um esforço diferente.

| Implementados | Pendentes ou parciais |
|---|---|
| Importação M3U | Gestão completa de listas, incluindo exclusão |
| Catálogo e pesquisa | Guia de programação (EPG) |
| Favoritos e histórico | Filmes e séries |
| Reprodução e controles | Progresso e retomada de VOD |
| Início e atalhos | Painel e instalador |
| Diagnóstico local | Validação no Windows com mídia real |

## Compilação

Requisitos para compilar: Windows x64 e SDK do .NET 10.

    dotnet test tests/Unit
    dotnet run --project src/Desktop.App

Informe a URL ou o caminho de um M3U, importe e dê duplo clique num canal.

## Várias listas

A Lista 1 mantém o catálogo anterior. Para adicionar outra fonte, clique em **+ Nova lista** antes de informar o arquivo ou endereço. A importação substitui apenas os canais da lista selecionada. Cada lista mantém seus próprios favoritos e histórico. Ao trocar de lista, a reprodução para e os filtros são limpos.

Ao reabrir o aplicativo, escolha a lista pelo número. Para atualizar seus canais, informe a origem novamente.

## Ferramentas da lista ativa

- **Arquivo…** abre o seletor de arquivos M3U e M3U8. Confira a lista ativa antes de substituir o conteúdo.
- **Limpar histórico** pede confirmação e mantém os favoritos.
- **Diagnóstico** verifica o banco local com SQLite quick_check e mostra os totais de canais e categorias, além das versões do sistema e do .NET. A verificação não testa a disponibilidade das transmissões.

## Organização e reprodução

Use **Renomear** para atribuir um nome local à lista. O nome fica em texto simples no computador, portanto evite dados privados. **Ordenar de A a Z** aplica a ordem alfabética em português inclusive ao histórico. Desmarque para recuperar a ordem anterior.

A barra abaixo do vídeo permite pausar, retomar, parar, silenciar, ajustar o volume e entrar em tela cheia. Use Esc para sair. Os botões **−10 s** e **+10 s** funcionam quando a mídia informa a duração e permite saltos.

O temporizador interrompe a reprodução após 15, 30 ou 60 minutos, mesmo se você trocar de canal. Escolha **Sem temporizador** para cancelar.
