namespace Core.Domain;

public sealed record PerformanceMode(bool Economy, int NetworkBufferMs = 1500, bool SoftwareDecoding = false, bool AutomaticArtwork = false, bool AllowHttpArtwork = false, bool AutoNextEpisode = false, bool CheckForUpdates = false)
{
    public int ArtworkConcurrency => Economy ? 1 : 3;
    public int ArtworkMaxDimension => Economy ? 160 : 340;
    public long ArtworkCacheBytes => (Economy ? 6L : 24L) * 1024 * 1024;
    public long ArtworkDiskBytes => (Economy ? 60L : 300L) * 1000 * 1000;
    public PerformanceMode WithLocalConsent(PerformanceMode local) => this with
    {
        AutomaticArtwork = local.AutomaticArtwork,
        AllowHttpArtwork = local.AllowHttpArtwork,
        CheckForUpdates = local.CheckForUpdates
    };
    public bool Animate => !Economy;
    public PlaybackOptions Playback => new PlaybackOptions(NetworkBufferMs, SoftwareDecoding).Normalized();
    public PerformanceMode Normalized() => this with { NetworkBufferMs = PlaybackOptions.ValidBuffer(NetworkBufferMs) };
}
