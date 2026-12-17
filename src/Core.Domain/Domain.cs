namespace Core.Domain;

public record Channel(string Key, string Name, string Group, string Url, string TvgId = "", MediaKind Kind = MediaKind.Unknown, string Artwork = "", ContentMetadata? Metadata = null)
{
    // Imagens específicas do detalhe; nunca usar como pôster da biblioteca.
    public EpisodeVisuals? Visuals { get; init; }
}
public sealed record EpisodeVisuals(string SeriesId, string Backdrop, string Thumbnail);
public enum PlaybackState { Idle, Opening, Buffering, Playing, Paused, Reconnecting, Ended, Error }
public interface ISecretProtector { byte[] Protect(string text); string Unprotect(byte[] data); }

public interface IPlaybackEngine : IDisposable
{
    event Action<PlaybackState>? StateChanged;
    void Open(Uri source);
    void TogglePause();
    void Stop();
    int Volume { get; set; }
    bool Mute { get; set; }
}
