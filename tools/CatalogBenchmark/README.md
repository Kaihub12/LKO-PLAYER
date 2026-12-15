# Benchmark local do catálogo

Execute na raiz com o SDK .NET 10. O projeto é opcional e usa 50 mil itens por padrão.

```powershell
dotnet run --project tools/CatalogBenchmark -c Release -- 50000
```

Para testar listas maiores, substitua `50000` por uma quantidade entre 1000 e 2000000. Compare execuções na mesma máquina, em Release, com a mesma quantidade de itens. A ferramenta retorna 0 em caso de sucesso, 1 em caso de falha e 2 para argumentos inválidos.

## O que a medição cobre

- Uma importação em banco novo, após criar o esquema. O tempo inclui geração progressiva de linhas M3U em memória, análise pelo `M3uParser`, classificação, inserção e indexação via `ChannelStore.ReplaceAsync`. Cada bloco de dez entradas inclui seis canais, dois filmes e dois episódios.
- Uma consulta de aquecimento e 20 medições por operação. Cada amostra inclui a abertura da conexão SQLite, a consulta e a conferência do resultado. Os percentis p50 e p95 correspondem à 10ª e à 19ª amostra em ordem crescente. A busca FTS5 usa termos sem acento e nomes acentuados. A paginação e o filtro por categoria e tipo usam páginas de 50 itens.
- Tempo de CPU acumulado pelo processo durante a carga, incluindo aquecimentos e consultas. A RAM indica o conjunto residente final e o pico informado pelo sistema desde o início do processo. O tamanho em disco soma os arquivos do banco ao final.

## Proteção e limites da medição

O modo aparece na saída e é selecionado automaticamente conforme o sistema.

- No Windows, a importação usa a DPAPI nativa do aplicativo no escopo do usuário atual. O tempo inclui a proteção de cada endereço. Se a DPAPI falhar, a execução termina com erro.
- Nos demais sistemas, o banco temporário guarda apenas um resumo SHA-256 irreversível de cada endereço. Esse modo serve para acompanhar o desempenho do catálogo e não estima o custo da DPAPI no Windows.

O gerador só usa dados sintéticos e endereços reservados, sem acesso à rede. A ferramenta remove o diretório temporário ao concluir ou capturar uma falha. A medição não inclui a descriptografia dos endereços, download, interface, reprodução ou GPU. O aceite desses itens exige validação separada no Windows.
