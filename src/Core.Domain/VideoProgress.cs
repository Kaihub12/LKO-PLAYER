namespace Core.Domain;

public sealed record PlaybackProgress(long PositionMs, long DurationMs)
{
    public double Fraction => DurationMs > 0 ? Math.Clamp((double)PositionMs / DurationMs, 0, 1) : 0;
    public string TimeLabel => $"{Clock(PositionMs)} / {Clock(DurationMs)}";

    static string Clock(long ms)
    {
        var seconds = Math.Max(0, ms) / 1000;
        return seconds >= 3600
            ? $"{seconds / 3600}:{seconds / 60 % 60:00}:{seconds % 60:00}"
            : $"{seconds / 60:00}:{seconds % 60:00}";
    }
}

public static class VodPolicy
{
    public static bool IsVideo(Uri source) => IsVideo(source, MediaKind.Unknown);

    // A biblioteca identifica inclusive vídeos sem extensão e canais com janela de replay.
    // Só inferir pelo caminho quando o tipo for desconhecido, ignorando parâmetros de acesso.
    public static bool IsVideo(Uri source, MediaKind kind)
    {
        if (!source.IsAbsoluteUri || source.Scheme is not ("http" or "https")) return false;
        if (kind is MediaKind.Movie or MediaKind.Series) return true;
        if (kind == MediaKind.Live) return false;

        var path = source.AbsolutePath.ToLowerInvariant();
        if (path.Contains("/live/")) return false;
        return path.Contains("/movie/") || path.Contains("/series/") || path.Contains("/vod/") ||
            Path.GetExtension(path) is ".mp4" or ".mkv" or ".avi" or ".mov" or ".webm" or ".m4v" or ".mpg" or ".mpeg";
    }
}

// Uma instância por vídeo. Só substituir o ponto salvo depois de o player confirmar o salto.
public sealed class VideoSession(PlaybackProgress? saved)
{
    bool _restore = saved is not null;
    long? _seekTarget;
    public PlaybackProgress? Checkpoint { get; private set; } = saved;

    public void Reconnect()
    {
        _restore = Checkpoint is not null;
        _seekTarget = null;
    }

    public void SeekRequested(long target)
    {
        _restore = false;
        _seekTarget = target;
    }

    public long? Observe(long position, long duration, bool seekable)
    {
        if (!seekable || duration <= 0 || position < 0 || position > duration) return null;
        if (_restore && Checkpoint is { } point)
        {
            _restore = false;
            // Protege a troca de vídeo sob o mesmo nome após reimportar uma lista.
            if (point.DurationMs > 0 && Math.Abs(point.DurationMs - duration) <= 2000 &&
                WorthSaving(point.PositionMs, duration))
            {
                SeekRequested(point.PositionMs);
                return point.PositionMs;
            }
        }

        if (_seekTarget is long target && Math.Abs(position - target) > 3000) return null;
        _seekTarget = null;
        Checkpoint = WorthSaving(position, duration) ? new(position, duration) : null;
        return null;
    }

    static bool WorthSaving(long position, long duration) =>
        position >= 5000 && position < duration - Math.Min(5000, duration / 20);
}
