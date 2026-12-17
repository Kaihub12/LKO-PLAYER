using System.Runtime.CompilerServices;
using System.Text.Json;
using Core.Domain;

namespace Infrastructure;

public enum SeriesDetailStatus { Ready, Updating, Incomplete, Partial, Ambiguous }

public sealed record SeriesDetailSnapshot(ContentMetadata? Metadata, IReadOnlyList<int> Seasons, SeriesDetailStatus Status);

public partial class ChannelStore
{
    SeriesDetailStatus SavedSeriesStatus(SeriesTitle title)
    {
        using var db = Open();
        // A chave de navegação atual é título+grupo. Quando dois IDs da mesma
        // fonte têm essa chave, não combinar temporadas vindas de consultas distintas.
        using var command=Cmd(db,"SELECT done FROM deferred_series WHERE title=$p0 AND grp=$p1 LIMIT 2",
            title.Title,title.Group);
        using var rows=command.ExecuteReader();
        if (!rows.Read()) return SeriesDetailStatus.Ready;
        bool partial=rows.GetInt32(0)==2;
        return rows.Read() ? SeriesDetailStatus.Ambiguous : partial ? SeriesDetailStatus.Partial : SeriesDetailStatus.Ready;
    }

    SeriesDetailSnapshot ReadSeriesSnapshot(SeriesTitle title,SeriesDetailStatus status) =>
        // O legado pode ter armazenado episódios de ambos os IDs antes da
        // validação. Não expor essa mistura nem apagar os registros salvos.
        status == SeriesDetailStatus.Ambiguous
            ? new(null,Array.Empty<int>(),status)
            : new(ReadSeriesMetadata(title),ReadSeasons(title),status);

    // Entrega primeiro o que já está no SQLite; consultas do provedor são
    // incrementais e não invalidam temporadas que já podem ser reproduzidas.
    public async IAsyncEnumerable<SeriesDetailSnapshot> ReadSeriesDetailsAsync(SeriesTitle title,
        [EnumeratorCancellation] CancellationToken ct = default, HttpClient? client = null)
    {
        var local = await Task.Run(() =>
        {
            var jobs = FindSeriesJobs(title,Priority.Selected,ct);
            var status = SavedSeriesStatus(title);
            if (status == SeriesDetailStatus.Ambiguous) jobs.Clear();
            else if (jobs.Count > 0) status = SeriesDetailStatus.Updating;
            return (Jobs: jobs, Snapshot: ReadSeriesSnapshot(title,status));
        },ct).ConfigureAwait(false);
        ct.ThrowIfCancellationRequested();
        yield return local.Snapshot;
        if (local.Jobs.Count == 0) yield break;

        bool incomplete = false;
        foreach (var job in local.Jobs)
        {
            try { await QueueSeries(job,Priority.Selected,ct,client).ConfigureAwait(false); }
            catch (Exception e) when (!ct.IsCancellationRequested &&
                e is (HttpRequestException or FormatException or JsonException or OperationCanceledException))
            {
                incomplete = true;
            }
        }

        var refreshed = await Task.Run(() =>
        {
            var status = SavedSeriesStatus(title);
            if (incomplete && status != SeriesDetailStatus.Ambiguous) status = SeriesDetailStatus.Incomplete;
            return ReadSeriesSnapshot(title,status);
        },ct).ConfigureAwait(false);
        ct.ThrowIfCancellationRequested();
        yield return refreshed;
    }
}
