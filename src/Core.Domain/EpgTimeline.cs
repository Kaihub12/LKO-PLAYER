namespace Core.Domain;

public sealed record EpgTimelineBlock(EpgProgramme Programme, double Left, double Width, int Lane);

public static class EpgTimeline
{
    // Coordenadas proporcionais entre 0 e 1; sobreposições ficam em linhas diferentes.
    public static IReadOnlyList<EpgTimelineBlock> Layout(IEnumerable<EpgProgramme> programmes,
        DateTimeOffset start, DateTimeOffset end)
    {
        if (end <= start) throw new ArgumentOutOfRangeException(nameof(end));
        List<DateTimeOffset> lanes = [];
        List<EpgTimelineBlock> blocks = [];
        var duration = (end - start).TotalSeconds;
        foreach (var p in programmes.Where(p => p.EndsUtc > start && p.StartsUtc < end && p.EndsUtc > p.StartsUtc)
                     .OrderBy(p => p.StartsUtc).ThenBy(p => p.EndsUtc))
        {
            var a = p.StartsUtc < start ? start : p.StartsUtc;
            var b = p.EndsUtc > end ? end : p.EndsUtc;
            int lane = lanes.FindIndex(t => t <= a);
            if (lane < 0) { lane = lanes.Count; lanes.Add(b); }
            else lanes[lane] = b;
            blocks.Add(new(p, (a - start).TotalSeconds / duration, (b - a).TotalSeconds / duration, lane));
        }
        return blocks.AsReadOnly();
    }
}
