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

// Uma instância por vídeo. O ponto salvo sobrevive enquanto o salto está em trânsito.
public sealed class VideoSession(PlaybackProgress? saved, TimeProvider? timeProvider = null)
{
    bool _restore = saved is not null;
    long? _seekTarget;
    long _seekTolerance;
    readonly TimeProvider _clock = timeProvider ?? TimeProvider.System;
    (long Since, long First, long Last)? _missedSeek;
    public PlaybackProgress? Checkpoint { get; private set; } = saved;
    public long? PendingSeekTarget => _seekTarget;

    public void Reconnect()
    {
        _restore = Checkpoint is not null;
        _seekTarget = null;
        _missedSeek = null;
    }

    public void SeekRequested(long target, long? previousPosition = null)
    {
        _restore = false;
        _seekTarget = target;
        // A margem não pode incluir o quadro de origem de um salto curto.
        _seekTolerance = previousPosition is long origin && origin >= 0
            ? Math.Min(3000, Math.Abs(origin - target) / 2) : 3000;
        _missedSeek = null;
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
                SeekRequested(point.PositionMs, position);
                return point.PositionMs;
            }
        }

        if (_seekTarget is long target && Math.Abs(position - target) > _seekTolerance)
        {
            // Alguns demuxers ignoram o salto ou param num quadro-chave fora da margem.
            // Aceitar a posição real só se o vídeo avançou, não por tempo em pausa/buffer.
            var now = _clock.GetTimestamp();
            if (_missedSeek is not { } sample || position < sample.Last)
            {
                _missedSeek = (now, position, position);
                return null;
            }
            _missedSeek = (sample.Since, sample.First, position);
            if (position == sample.Last || position - sample.First < 3000 ||
                _clock.GetElapsedTime(sample.Since, now) < TimeSpan.FromSeconds(10) ||
                !WorthSaving(position, duration)) return null;
        }
        _missedSeek = null;
        _seekTarget = null;
        Checkpoint = WorthSaving(position, duration) ? new(position, duration) : null;
        return null;
    }

    static bool WorthSaving(long position, long duration) =>
        position >= 5000 && position < duration - Math.Min(5000, duration / 20);
}
