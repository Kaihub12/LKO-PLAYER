# IPTV Desktop (versão inicial)
Reprodutor para Windows de fontes **autorizadas**. Não fornece canais nem listas.

Requisitos para compilar: Windows x64 e SDK do .NET 10.

    dotnet test tests/Unit
    dotnet run --project src/Desktop.App

Informe a URL ou o caminho de um M3U, importe e dê duplo clique num canal.

## Várias listas

A Lista 1 mantém o catálogo anterior. Para adicionar outra fonte, clique em **+ Nova lista** antes de informar o arquivo ou endereço. A importação substitui apenas os canais da lista selecionada. Cada lista mantém seus próprios favoritos e histórico. Ao trocar de lista, a reprodução para e os filtros são limpos.

Ao reabrir o aplicativo, escolha a lista pelo número. Para atualizar seus canais, informe a origem novamente.
