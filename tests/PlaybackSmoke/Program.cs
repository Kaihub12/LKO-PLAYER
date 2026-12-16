using System.Collections.Concurrent;
using System.Diagnostics;
using System.Net;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using Core.Domain;
using Infrastructure;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;
using Playback.LibVlc;

try
{
    var dir = Directory.CreateTempSubdirectory("lko-play-");
    try
    {
        // Porta dinâmica em loopback. A única resposta possível é o padrão de teste.
        var bytes = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "pattern.mp4"));
        var segment = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "pattern.ts"));
        const string playlist = """
            #EXTM3U
            #EXT-X-VERSION:3
            #EXT-X-TARGETDURATION:6
            #EXT-X-MEDIA-SEQUENCE:0
            #EXTINF:6.0,
            pattern.ts
            #EXT-X-ENDLIST

            """;
        var builder = WebApplication.CreateSlimBuilder();
        builder.Logging.ClearProviders();
        builder.WebHost.ConfigureKestrel(k => k.Listen(IPAddress.Loopback, 0));
        await using var app = builder.Build();
        app.MapMethods("/item/{id:int}", ["GET", "HEAD"],
            () => Results.Bytes(bytes, "video/mp4", enableRangeProcessing: true));
        app.MapMethods("/pattern.ts", ["GET", "HEAD"],
            () => Results.Bytes(segment, "video/mp2t", enableRangeProcessing: true));
        app.MapMethods("/pattern.m3u8", ["GET", "HEAD"],
            () => Results.Text(playlist, "application/vnd.apple.mpegurl"));
        await app.StartAsync();
        var address = app.Urls.Single();
        await RunAsync(dir.FullName, address);
    }
    finally { dir.Delete(true); }
    return 0;
}
catch (Exception e)
{
    Console.Error.WriteLine($"Falha no teste de reprodução ({e.GetType().Name}).");
    return 1;
}

static async Task RunAsync(string directory, string address)
{
    var sources = new[] { $"{address}/item/1", $"{address}/item/2", $"{address}/list.m3u" };
    ISecretProtector protector = OperatingSystem.IsWindows() ? new Dpapi() : new TestSources(sources);
    var dbPath = Path.Combine(directory, "catalog.db");
    var store = new ChannelStore(dbPath, protector);
    var playlist = $"""
        #EXTM3U
        #EXTINF:-1 tvg-type="series",Teste S01E01
        {sources[0]}
        #EXTINF:-1 tvg-type="series",Teste S01E02
        {sources[1]}
        """;
    async IAsyncEnumerable<string> Lines()
    {
        using var reader = new StringReader(playlist);
        while (await reader.ReadLineAsync() is { } line) yield return line;
    }
    await store.ReplaceAsync(M3uParser.ParseItemsAsync(Lines()), rememberedSource: sources[2]);
    if (File.ReadAllBytes(dbPath).AsSpan().IndexOf(Encoding.UTF8.GetBytes(address)) >= 0)
        throw new InvalidDataException();
    store = new ChannelStore(dbPath, protector);
    if (store.ReadSavedCatalogSource()?.Location != sources[2]) throw new InvalidDataException();
    store.ForgetCatalogSource();
    if (store.ReadSavedCatalogSource() is not null) throw new InvalidDataException();
    var row = store.Search("", "", false, 2).First();
    var uri = new Uri(store.Url(row.Id));
    if (uri.AbsoluteUri != sources[0] || row.Kind != MediaKind.Series || !VodPolicy.IsVideo(uri, row.Kind))
        throw new InvalidDataException();
    Console.WriteLine($"Catálogo e recuperação da fonte OK ({protector.GetType().Name}).");

    Play(store, row, uri, sources[1]);
}

static void Play(ChannelStore store, ChannelRow row, Uri uri, string nextAddress)
{
    var previous = SynchronizationContext.Current;
    using var ui = new TestDispatcher();
    SynchronizationContext.SetSynchronizationContext(ui);
    // RV32 com largura, altura e início de memória alinhados para o decodificador.
    var memory = Marshal.AllocHGlobal(160 * 96 * 4 + 31);
    var buffer = (memory + 31) & ~(nint)31;
    try
    {
        using var engine = new LibVlcEngine();
        var player = engine.Player;
        int frames = 0, ends = 0, retries = 0;
        player.SetVideoFormat("RV32", 160, 96, 640);
        player.SetVideoCallbacks((_, planes) => { Marshal.WriteIntPtr(planes, buffer); return IntPtr.Zero; },
            null, (_, _) => Interlocked.Increment(ref frames));
        var state = PlaybackState.Idle;
        engine.StateChanged += value =>
        {
            state = value;
            if (value == PlaybackState.Ended) ends++;
            if (value == PlaybackState.Reconnecting) retries++;
        };

        void WaitFor(string step, Func<bool> ready)
        {
            var clock = Stopwatch.StartNew();
            while (!ready())
            {
                ui.Step();
                if (state == PlaybackState.Error || clock.Elapsed > TimeSpan.FromSeconds(20))
                {
                    Console.Error.WriteLine($"Etapa {step}, estado {state}, quadros {frames}, tentativas {retries}.");
                    throw new TimeoutException();
                }
            }
        }

        var options = new PlaybackOptions(500, SoftwareDecoding: true);
        engine.Open(uri, options, row.Kind);
        WaitFor("abertura", () => state == PlaybackState.Playing && player.IsSeekable &&
            player.Length > 0 && Volatile.Read(ref frames) >= 2);
        var session = new VideoSession(null);
        player.Time = 7000;
        WaitFor("salto", () => player.Time is >= 6800 and < 9000);
        engine.TogglePause();
        WaitFor("pausa", () => state == PlaybackState.Paused);
        session.Observe(player.Time, player.Length, player.IsSeekable);
        store.SaveProgress(row.Key, session.Checkpoint ?? throw new InvalidDataException());
        engine.Stop();

        var resume = new VideoSession(store.LoadProgress(row.Key));
        int before = Volatile.Read(ref frames);
        engine.Open(uri, options, row.Kind);
        WaitFor("reabertura", () => state == PlaybackState.Playing && player.IsSeekable &&
            player.Length > 0 && player.Time >= 0 && Volatile.Read(ref frames) > before);
        var target = resume.Observe(player.Time, player.Length, player.IsSeekable) ?? throw new InvalidDataException();
        player.Time = target;
        WaitFor("retomada", () => Math.Abs(player.Time - target) < 1500);
        Console.WriteLine($"Posição retomada em {player.Time} ms.");
        WaitFor("fim natural", () => state == PlaybackState.Ended);
        if (ends != 1 || retries != 0 || Volatile.Read(ref frames) - before < 5 ||
            store.ReadNextEpisode(row) is not { } next || store.Url(next.Id) != nextAddress)
            throw new InvalidDataException();
        engine.Stop();
        Console.WriteLine($"Fim natural OK. Quadros {frames}, reconexões {retries}, próximo episódio localizado.");

        // O mesmo conteúdo classificado como TV deve reconectar ao chegar ao fim.
        engine.Open(uri, options, MediaKind.Live);
        WaitFor("TV", () => state == PlaybackState.Playing && player.Length > 0 && player.IsSeekable);
        player.Time = player.Length - 1800;
        WaitFor("reconexão", () => state == PlaybackState.Reconnecting);
        WaitFor("retorno da TV", () => state == PlaybackState.Playing);
        engine.Stop();
        if (retries != 1 || ends != 1) throw new InvalidDataException();
        Console.WriteLine("TV reconectada uma vez e encerrada pelo teste.");

        // O manifesto aponta para o mesmo segmento de seis segundos, via caminho relativo.
        foreach (var file in new[] { "pattern.ts", "pattern.m3u8" })
        {
            var startFrames = Volatile.Read(ref frames);
            int startEnds = ends;
            engine.Open(new Uri(uri, "/" + file), options, MediaKind.Movie);
            WaitFor(file, () => state == PlaybackState.Ended);
            int decoded = Volatile.Read(ref frames) - startFrames;
            if (ends != startEnds + 1 || retries != 1 || decoded < 5)
                throw new InvalidDataException();
            engine.Stop();
            Console.WriteLine($"Fim natural OK em {file}, {decoded} quadros, sem novas reconexões.");
        }

        // Trocar enquanto a sessão anterior ainda reproduz, como na seleção de outro canal.
        var inputs = new[] { uri, new Uri(uri, "/pattern.ts") };
        var elapsed = new double[20];
        var retriesBefore = retries;
        var endsBefore = ends;
        for (int i = 0; i <= elapsed.Length; i++)
        {
            var start = Stopwatch.GetTimestamp();
            state = PlaybackState.Idle;
            engine.Open(inputs[i % inputs.Length], options, MediaKind.Live);
            int prior = Volatile.Read(ref frames);
            WaitFor("troca de canal", () => state == PlaybackState.Playing && Volatile.Read(ref frames) > prior);
            if (retries != retriesBefore || ends != endsBefore) throw new InvalidDataException();
            if (i > 0) elapsed[i - 1] = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
        }
        engine.Stop();
        Array.Sort(elapsed);
        Console.WriteLine($"20 trocas com vídeo sem reconexão. Até Playing e quadro novo: p50 {elapsed[9]:F0} ms, p95 {elapsed[18]:F0} ms.");

        // Forçar fim de uma TV sintética; trocar durante a espera de reconexão.
        engine.Open(uri, options, MediaKind.Live);
        WaitFor("TV antes da troca durante retry", () => state == PlaybackState.Playing && player.Length > 0 && player.IsSeekable);
        player.Time = player.Length - 1800;
        WaitFor("retry pendente", () => state == PlaybackState.Reconnecting);
        var retryCount = retries;
        engine.Open(new Uri(nextAddress), options, MediaKind.Movie);
        int generation = engine.MediaGeneration;
        int frameCount = Volatile.Read(ref frames);
        WaitFor("nova mídia após cancelar retry", () => state == PlaybackState.Playing && Volatile.Read(ref frames)>frameCount);
        var settle = Stopwatch.StartNew();
        while (settle.Elapsed < TimeSpan.FromSeconds(2))
        {
            ui.Step();
            engine.CheckHealth();
            if (engine.MediaGeneration != generation || retries != retryCount || state == PlaybackState.Error)
                throw new InvalidDataException("Retry antigo afetou a nova mídia.");
        }
        Console.WriteLine("Reconexão pendente cancelada ao trocar de mídia; geração e quadros novos verificados.");

        // Sem bombear o dispatcher, nem o término de Stop nem callbacks antigos podem abrir
        // uma das seleções intermediárias. O último pedido é o único que deve produzir vídeo.
        for (int i = 0; i < 25; i++) engine.Open(inputs[i % inputs.Length], options, MediaKind.Live);
        if (engine.CanControl || engine.CanSelectTracks || engine.MediaGeneration != generation + 25)
            throw new InvalidDataException("A mídia em encerramento ainda recebeu controles.");
        state = PlaybackState.Idle;
        int starts = 0;
        engine.StateChanged += value => { if (value == PlaybackState.Playing) starts++; };
        WaitFor("última seleção", () => state == PlaybackState.Playing);
        frameCount = Volatile.Read(ref frames);
        WaitFor("vídeo da última seleção", () => Volatile.Read(ref frames) > frameCount);
        engine.Open(uri, options, MediaKind.Live);
        engine.Stop();
        settle.Restart();
        while (settle.Elapsed < TimeSpan.FromMilliseconds(400)) ui.Step();
        if (state != PlaybackState.Idle || engine.CanControl || starts != 1 || retries != retryCount || ends != endsBefore)
            throw new InvalidDataException("Mídia cancelada reaberta.");
        Console.WriteLine("25 seleções em sequência e cancelamento durante a troca aprovados.");

        // Rota local ausente: em modo automático uma falha antes de Playing deve
        // testar software dentro do mesmo orçamento de três reconexões.
        engine.Open(new Uri(uri, "/missing.ts"), new PlaybackOptions(500), MediaKind.Live);
        WaitFor("fallback de abertura", () => state == PlaybackState.Reconnecting);
        if (!engine.UsingSoftwareFallback || retries != retryCount + 1)
            throw new InvalidDataException("Fallback de abertura ausente.");
        settle.Restart();
        while (state != PlaybackState.Error && settle.Elapsed < TimeSpan.FromSeconds(20))
        {
            ui.Step();
            engine.CheckHealth();
        }
        if (state != PlaybackState.Error || engine.CanControl || retries != retryCount + 3)
            throw new InvalidDataException("Falha persistente sem limite de tentativas.");
        engine.Stop();
        Console.WriteLine("Falha HTTP local, fallback por software e limite de três reconexões aprovados.");
    }
    finally
    {
        Marshal.FreeHGlobal(memory);
        SynchronizationContext.SetSynchronizationContext(previous);
    }
}

sealed class TestDispatcher : SynchronizationContext, IDisposable
{
    readonly BlockingCollection<Action> queue = new();
    public override void Post(SendOrPostCallback callback, object? state) => queue.Add(() => callback(state));
    public void Step() { if (queue.TryTake(out var work, 20)) work(); }
    public void Dispose() => queue.Dispose();
}

// Fora do Windows, só permite recuperar os endereços sintéticos da execução atual.
sealed class TestSources(string[] sources) : ISecretProtector
{
    public byte[] Protect(string text) => SHA256.HashData(Encoding.UTF8.GetBytes(text));
    public string Unprotect(byte[] bytes) => sources.Single(source => Protect(source).SequenceEqual(bytes));
}
