namespace Core.Domain;

public static class PlaybackSeek
{
    public static long? Target(double fraction,long duration)
    {
        if (!double.IsFinite(fraction) || duration <= 0) return null;
        if (fraction <= 0) return 0;
        if (fraction >= 1) return duration-1;
        return (long)Math.Clamp(fraction*duration,0d,(double)(duration-1));
    }
}
