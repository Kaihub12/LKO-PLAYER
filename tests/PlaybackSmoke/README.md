# Teste de reprodução com LibVLC

Na raiz do projeto, com o SDK .NET 10 x64, execute

```powershell
dotnet run --project tests/PlaybackSmoke -c Release
```

O teste usa o motor do aplicativo e um vídeo MP4/H.264 sintético de 16 segundos. Um servidor temporário responde apenas no adaptador de loopback, em porta dinâmica, com suporte a intervalos de bytes. O teste não usa listas pessoais nem consulta provedores. O servidor e o vídeo de teste ficam fora do aplicativo distribuído.

1. Importa dois episódios M3U com tipo explícito e endereços sem extensão em um banco temporário. Verifica a ausência do endereço legível no arquivo SQLite, a recuperação da fonte após reabrir o catálogo e o esquecimento da fonte sem apagar os episódios.
2. Aguarda quadros decodificados em memória, salta para sete segundos, pausa e grava a posição. Reabre o episódio, retoma e verifica fim natural sem reconexão e disponibilidade do próximo episódio.
3. Abre o mesmo vídeo como TV, salta para perto do fim e exige uma reconexão seguida de reprodução.
4. Reproduz seis segundos de MPEG-TS diretamente e por um manifesto HLS sob demanda. Exige quadros decodificados e um fim natural sem novas reconexões em cada formato. O manifesto usa um segmento local com caminho relativo.
5. Alterna 20 vezes entre MP4 e MPEG-TS enquanto a mídia anterior ainda está em reprodução. Cada troca exige o estado `Playing` e um novo quadro após a abertura, sem término ou reconexão. O cronômetro inclui a parada da sessão anterior e o despacho de eventos. A primeira abertura é descartada. Os valores p50 e p95 são a décima e a décima nona medições em ordem crescente.

No Windows, o teste usa o pacote LibVLC x64 e a DPAPI do usuário atual. Em Linux x64, é preciso ter o LibVLC 3 com seus plugins de vídeo, MPEG-TS e streaming adaptativo instalados. Fora do Windows, um substituto restrito aos endereços do teste permite verificar o catálogo sem validar DPAPI.

O teste usa decodificação por software e buffer solicitado de 500 ms. A renderização WPF, a aceleração por hardware, o som, as legendas, as mudanças de qualidade do HLS e a reprodução prolongada exigem validação separada. A saída informa apenas a etapa e métricas técnicas.

## Origem do vídeo

O arquivo `pattern.mp4` foi gerado localmente com o padrão de teste do FFmpeg, sem imagens externas. Para gerar novamente, na pasta deste teste, use

```text
ffmpeg -f lavfi -i testsrc=size=160x96:rate=5:duration=16 -pix_fmt yuv420p -c:v libx264 -threads 1 -g 5 -bf 0 -crf 32 -movflags +faststart -map_metadata -1 -fflags +bitexact -flags:v +bitexact pattern.mp4
ffmpeg -i pattern.mp4 -t 6 -c:v copy -an -f mpegts pattern.ts
```
