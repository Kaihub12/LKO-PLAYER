using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using Core.Domain;
using Infrastructure;

CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
var journey = args.FirstOrDefault() == "--jornada";
var values = journey ? args[1..] : args;
var count = 50_000;
if (values.Length > 1 || (values.Length == 1 && !int.TryParse(values[0], out count)) ||
    count is < 1_000 or > M3uParser.MaxItems)
{
    Console.Error.WriteLine($"Uso: [--jornada] [quantidade entre 1000 e {M3uParser.MaxItems}].");
    return 2;
}

try
{
    var dir = Directory.CreateTempSubdirectory("lko-bench-");
    try
    {
        if (journey)
            await JourneyBenchmark.RunAsync(dir, count, Lines(count));
        else
        {
            await RunAsync(dir, count);
            await RunHybridAsync(dir);
        }
    }
    finally
    {
        dir.Delete(recursive: true);
    }
    return 0;
}
catch (Exception ex)
{
    Console.Error.WriteLine($"Falha no benchmark ou na limpeza dos dados temporários ({ex.GetType().Name}).");
    return 1;
}

static async Task RunAsync(DirectoryInfo dir, int count)
{
    const int page = 50;
    const double mib = 1024 * 1024;
    Console.WriteLine($"{RuntimeInformation.OSDescription} | {RuntimeInformation.ProcessArchitecture} | {RuntimeInformation.FrameworkDescription} | {Environment.ProcessorCount} CPUs lógicas");
    ISecretProtector protector = OperatingSystem.IsWindows() ? new Dpapi() : new DigestOnly();
    var mode = protector is DigestOnly ? "SHA-256 sintético (sem DPAPI)" : "DPAPI nativa (usuário atual)";
    Console.WriteLine($"{count} itens sintéticos | {mode} | sem rede, interface ou reprodução");
    var store = new ChannelStore(Path.Combine(dir.FullName, "benchmark.db"), protector);
    using var process = Process.GetCurrentProcess();
    var cpuStart = process.TotalProcessorTime;
    var timer = Stopwatch.StartNew();
    var imported = await store.ReplaceAsync(M3uParser.ParseItemsAsync(Lines(count)));
    timer.Stop();
    if (imported != count) throw new InvalidDataException();
    Console.WriteLine($"Importação M3U + SQLite   {timer.Elapsed.TotalMilliseconds:F1} ms | {count / timer.Elapsed.TotalSeconds:F0} itens/s");

    Measure("Busca FTS5", i =>
    {
        var index = 10 * (i * (count / 10) / 20);
        var rows = store.Search($"estacao {index:D7}", "", false, page);
        return rows.Count == 1 && rows[0].Id == index + 1 && rows[0].Kind == MediaKind.Live;
    });
    Measure("Prefixo frequente", _ =>
    {
        var rows = store.Search("est", "", false, page);
        return rows.Count == page && rows[0].Id == 1 && rows[^1].Id == 82 && rows.All(row => row.Kind == MediaKind.Live);
    });
    Measure("Correção de grafia", i =>
    {
        var index = 10 * (i * (count / 10) / 20);
        var rows = store.Search($"estacoa {index:D7}", "", false, page);
        return rows.Count == 1 && rows[0].Id == index + 1 && rows[0].Kind == MediaKind.Live;
    });
    Measure("Última página", _ =>
    {
        var rows = store.Search("", "", false, page, offset: count - page);
        return rows.Count == page && rows[0].Id == count - page + 1 && rows[^1].Id == count;
    });
    Measure("Categoria e tipo", _ =>
    {
        int offset = count / 10 - page;
        var rows = store.Search("", "Filmes 6", false, page, kind: MediaKind.Movie, offset: offset);
        return rows.Count == page && rows[0].Id == offset * 10 + 7 &&
               rows.All(row => row.Group == "Filmes 6" && row.Kind == MediaKind.Movie);
    });
    Measure("Resumo", _ => store.Summary() is { Groups: 10, Channels: var total } && total == count);
    Measure("Favoritos vazios", _ => store.Search("", "", true, 12).Count == 0);
    Measure("Recentes vazios", _ => store.Search("", "", false, 12, recents: true).Count == 0);
    Measure("Retomada vazia", _ => store.ReadContinueWatching().Count == 0);
    Measure("Séries favoritas vazias", _ => store.ReadSeries("", "", favorites: true).Titles.Count == 0);
    Measure("Galeria séries", _ => store.ReadSeries("", "Séries 8").Titles.Count == Math.Min(50,(count+99)/100));
    Measure("Busca de série", _ => store.ReadSeries("Programa 00000", "Séries 8").Titles.Count == 1);

    process.Refresh();
    Console.WriteLine($"CPU acumulada na carga   {(process.TotalProcessorTime - cpuStart).TotalMilliseconds:F1} ms");
    Console.WriteLine($"RAM do processo          {process.WorkingSet64 / mib:F1} MiB final | {process.PeakWorkingSet64 / mib:F1} MiB de pico");
    Console.WriteLine($"SQLite em disco          {dir.EnumerateFiles().Sum(file => file.Length) / mib:F1} MiB");
}

static async Task RunHybridAsync(DirectoryInfo dir)
{
    const int titles=60;
    ISecretProtector protector=OperatingSystem.IsWindows() ? new Dpapi() : new ReversibleFixture();
    var source=XtreamApiSource.CreateLocation("https://example.invalid","fixture","fixture");
    using var eagerHandler=new HybridFixture(titles);
    using var eagerClient=new HttpClient(eagerHandler);
    var eager=new ChannelStore(Path.Combine(dir.FullName,"eager.db"),protector);
    var timer=Stopwatch.StartNew();
    await eager.ReplaceAsync(XtreamApiSource.StreamAsync(source,client:eagerClient),rememberedSource:source);
    var eagerMs=timer.Elapsed.TotalMilliseconds;
    using var hybridHandler=new HybridFixture(titles);
    using var hybridClient=new HttpClient(hybridHandler);
    var hybrid=new ChannelStore(Path.Combine(dir.FullName,"hybrid.db"),protector);
    timer.Restart();
    await hybrid.ReplaceAsync(XtreamApiSource.StreamAsync(source,client:hybridClient,deferredSeries:true),rememberedSource:source);
    var hybridMs=timer.Elapsed.TotalMilliseconds;
    if(eagerHandler.Details!=titles || hybridHandler.Details!=0) throw new InvalidDataException("Contagem de consultas incorreta.");
    timer.Restart();
    var title=hybrid.ReadSeries("Série 060","").Titles.Single();
    await hybrid.EnsureSeriesAsync(title,CancellationToken.None,hybridClient);
    var selectedMs=timer.Elapsed.TotalMilliseconds;
    if(hybridHandler.Details!=1 || hybrid.ReadEpisodes(title,1).Episodes.Count!=1) throw new InvalidDataException("Detalhe híbrido incorreto.");
    Console.WriteLine($"Xtream sintético: {titles} séries, uma latência artificial de 15 ms por detalhe; sem rede real.");
    Console.WriteLine($"Completo: {eagerMs:F1} ms | {eagerHandler.Details} consultas antes da navegação");
    Console.WriteLine($"Híbrido: {hybridMs:F1} ms | 0 consultas de episódios antes da navegação");
    Console.WriteLine($"Busca + série selecionada: {selectedMs:F1} ms | {hybridHandler.Details} consulta");
}

static void Measure(string name, Func<int, bool> query)
{
    var samples = new double[20];
    for (int i = -1; i < samples.Length; i++)
    {
        var start = Stopwatch.GetTimestamp();
        if (!query(Math.Max(0, i)))
        {
            Console.Error.WriteLine($"Resultado incorreto em {name}.");
            throw new InvalidDataException();
        }
        if (i >= 0) samples[i] = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
    }
    Array.Sort(samples);
    Console.WriteLine($"{name,-24} p50 {samples[9]:F2} ms | p95 {samples[18]:F2} ms");
}

static async IAsyncEnumerable<string> Lines(int count)
{
    await Task.Yield();
    yield return "#EXTM3U";
    for (var i = 0; i < count; i++)
    {
        var group = i % 10;
        var (route, category, title) = group switch
        {
            < 6 => ("live", "TV", $"Estação {i:D7}"),
            < 8 => ("movie", "Filmes", $"Filme {i:D7}"),
            _ => ("series", "Séries", $"Programa {i / 100:D5} S01E{(i % 100 / 10) * 2 + group - 7:D2}")
        };
        var art = group >= 8 ? $" tvg-logo=\"https://example.invalid/cover/{i / 100}.png\" tvg-description=\"Sinopse sintética {i / 100}\"" : "";
        yield return $"#EXTINF:-1 tvg-id=\"item{i}\" group-title=\"{category} {group}\"{art},{title}";
        yield return $"https://example.invalid/{route}/{i}";
    }
}

// Só o gerador sintético usa este substituto irreversível, sem custo de DPAPI.
sealed class DigestOnly : ISecretProtector
{
    public byte[] Protect(string text) => SHA256.HashData(Encoding.UTF8.GetBytes(text));
    public string Unprotect(byte[] data) => throw new NotSupportedException();
}

sealed class ReversibleFixture : ISecretProtector
{
    public byte[] Protect(string text)=>Encoding.UTF8.GetBytes(text);
    public string Unprotect(byte[] data)=>Encoding.UTF8.GetString(data);
}

sealed class HybridFixture(int titles) : HttpMessageHandler
{
    int _details;
    public int Details=>Volatile.Read(ref _details);
    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,CancellationToken ct)
    {
        var fields=request.RequestUri!.Query.TrimStart('?').Split('&').Select(p=>p.Split('=',2)).ToDictionary(p=>p[0],p=>p[1]);
        var action=fields.GetValueOrDefault("action","");
        string json=action switch
        {
            ""=>"""{"user_info":{"auth":1}}""",
            "get_series_categories"=>"""[{"category_id":1,"category_name":"Séries"}]""",
            "get_series"=>System.Text.Json.JsonSerializer.Serialize(Enumerable.Range(1,titles).Select(i=>new {series_id=i,name=$"Série {i:D3}",category_id=1})),
            "get_live_categories" or "get_live_streams" or "get_vod_categories" or "get_vod_streams"=>"[]",
            "get_series_info"=>"",
            _=>throw new InvalidOperationException()
        };
        if(action=="get_series_info")
        {
            Interlocked.Increment(ref _details);
            await Task.Delay(15,ct);
            json="""{"episodes":{"1":[{"id":"""+fields["series_id"]+""","episode_num":1,"container_extension":"mp4"}]}}""";
        }
        return new(System.Net.HttpStatusCode.OK){Content=new StringContent(json)};
    }
}
