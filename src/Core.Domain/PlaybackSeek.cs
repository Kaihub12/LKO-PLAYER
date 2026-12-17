namespace Core.Domain;

public static class PlaybackSeek
{
    public static long Relative(long position, int offset, long duration, long? pendingTarget = null)
    {
        if (duration <= 0) return 0;
        // Entradas seguidas não devem esperar o relógio nativo confirmar o primeiro salto.
        position = Math.Clamp(pendingTarget ?? position, 0, duration - 1);
        if (offset >= duration - position) return duration - 1;
        return Math.Max(0, position + offset);
    }

    public static long? Target(double fraction,long duration)
    {
        if (!double.IsFinite(fraction) || duration <= 0) return null;
        if (fraction <= 0) return 0;
        if (fraction >= 1) return duration-1;
        return Math.Min((long)(fraction * duration), duration - 1);
    }
}
