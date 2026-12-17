using System.Diagnostics;
using System.Runtime.InteropServices;
using Core.Domain;
using Infrastructure;

internal static class JourneyBenchmark
{
    const int Samples = 20;

    public static async Task RunAsync(DirectoryInfo dir, int count, IAsyncEnumerable<string> lines)
    {
        ISecretProtector protector = OperatingSystem.IsWindows() ? new Dpapi() : new ReversibleFixture();
        var mode = OperatingSystem.IsWindows() ? "DPAPI do usuário" : "UTF-8 reversível, só fixture";
        Console.WriteLine($"jornada-m3u-v1 | {count} itens | {mode} | Release recomendado");
        Console.WriteLine($"{RuntimeInformation.OSDescription} | {RuntimeInformation.ProcessArchitecture} | {RuntimeInformation.FrameworkDescription} | {Environment.ProcessorCount} CPUs lógicas");
        Console.WriteLine("SQLite local recém-importado; 1 jornada de aquecimento + 20 amostras. Sem WPF, provedor, rede ou reprodução.");
        var store = new ChannelStore(Path.Combine(dir.FullName, "jornada.db"), protector);
        if (await store.ReplaceAsync(M3uParser.ParseItemsAsync(lines)) != count)
            throw new InvalidDataException("Contagem de importação incorreta.");

        var results = new List<(double Search, double Details, double Total, double Back)>(Samples);
        for (int i = -1; i < Samples; i++)
        {
            // Somente blocos completos: o último título pode ter só parte dos episódios.
            var ordinal = Math.Max(i, 0) * (count / 100 - 1) / (Samples - 1);
            var query = $"Programa {ordinal:D5}";
            const string group = "Séries 8";
            var start = Stopwatch.GetTimestamp();
            var selected = store.ReadSeries(query, group).Titles.Single();
            var found = Stopwatch.GetTimestamp();

            await using var it = store.ReadSeriesDetailsAsync(selected).GetAsyncEnumerator();
            if (!await it.MoveNextAsync() || it.Current.Seasons.Count == 0)
                throw new InvalidDataException("Primeiro detalhe local indisponível.");
            var snapshot = it.Current;
            var episodes = store.ReadEpisodes(selected, snapshot.Seasons[0]);
            var first = episodes.Episodes.Count == 0 ? null : store.ReadDetails(episodes.Episodes[0].Channel);
            var ready = Stopwatch.GetTimestamp();

            // É uma nova consulta com os mesmos filtros, não o botão Voltar do WPF.
            var back = store.ReadSeries(query, group);
            var returned = Stopwatch.GetTimestamp();

            if (selected.Title != query || selected.Group != group || selected.Episodes != 10 ||
                snapshot.Status != SeriesDetailStatus.Ready || !snapshot.Seasons.SequenceEqual([1]) ||
                first?.Metadata.Synopsis != $"Sinopse sintética {ordinal}" ||
                episodes.HasMore || episodes.Episodes.Count != 10 ||
                episodes.Episodes.Where((row, n) => row.Channel.Id != ordinal * 100 + n * 10 + 9 ||
                    row.Channel.Group != group || row.Season != 1 || row.Episode != n * 2 + 1).Any() ||
                back.Titles.Count != 1 || back.Titles[0] != selected)
                throw new InvalidDataException("Jornada retornou título, sinopse, temporada ou episódios incorretos.");

            if (i >= 0)
                results.Add((Ms(start, found), Ms(found, ready), Ms(start, ready), Ms(ready, returned)));
        }

        Print("Busca → título", results.Select(r => r.Search));
        Print("Título → primeiro episódio", results.Select(r => r.Details));
        Print("Busca → primeiro episódio", results.Select(r => r.Total));
        Print("Reconsulta da busca", results.Select(r => r.Back));
        using var process = Process.GetCurrentProcess();
        const double mib = 1024d * 1024;
        var peak = process.PeakWorkingSet64;
        Console.WriteLine($"RAM residente final: {process.WorkingSet64 / mib:F1} MiB | " +
            (peak > 0 ? $"pico do processo desde o início: {peak / mib:F1} MiB" : "pico do processo indisponível"));
        Console.WriteLine("O pico inclui importação, runtime e consultas; não mede alocação nem pico exclusivo da busca.");
    }

    static double Ms(long start, long end) => Stopwatch.GetElapsedTime(start, end).TotalMilliseconds;

    static void Print(string name, IEnumerable<double> times)
    {
        var sorted = times.Order().ToArray();
        Console.WriteLine($"{name,-31} p50 {sorted[9]:F2} ms | p95 {sorted[18]:F2} ms");
    }
}
