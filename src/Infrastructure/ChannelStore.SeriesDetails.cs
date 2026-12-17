using System.Runtime.CompilerServices;
using System.Text.Json;
using Core.Domain;

namespace Infrastructure;

public enum SeriesDetailStatus { Ready, Updating, Incomplete }

public sealed record SeriesDetailSnapshot(ContentMetadata? Metadata, IReadOnlyList<int> Seasons, SeriesDetailStatus Status);

public partial class ChannelStore
{
    // Entrega primeiro o que já está no SQLite; consultas do provedor são
    // incrementais e não invalidam temporadas que já podem ser reproduzidas.
    public async IAsyncEnumerable<SeriesDetailSnapshot> ReadSeriesDetailsAsync(SeriesTitle title,
        [EnumeratorCancellation] CancellationToken ct = default, HttpClient? client = null)
    {
        var local = await Task.Run(() =>
        {
            var jobs = FindSeriesJobs(title,Priority.Selected,ct);
            var status = jobs.Count > 0 ? SeriesDetailStatus.Updating : SeriesDetailStatus.Ready;
            return (Jobs: jobs, Snapshot: new SeriesDetailSnapshot(ReadSeriesMetadata(title),ReadSeasons(title),status));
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

        var refreshed = await Task.Run(() => new SeriesDetailSnapshot(ReadSeriesMetadata(title),ReadSeasons(title),
            incomplete ? SeriesDetailStatus.Incomplete : SeriesDetailStatus.Ready),ct).ConfigureAwait(false);
        ct.ThrowIfCancellationRequested();
        yield return refreshed;
    }
}
