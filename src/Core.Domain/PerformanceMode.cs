namespace Core.Domain;

public sealed record PerformanceMode(bool Economy)
{
    public int ArtworkConcurrency => Economy ? 1 : 3;
    public int ArtworkMaxDimension => Economy ? 160 : 340;
    public long ArtworkCacheBytes => (Economy ? 6L : 24L) * 1024 * 1024;
    public long ArtworkDiskBytes => (Economy ? 60L : 300L) * 1000 * 1000;
    public bool Animate => !Economy;
}
