namespace Core.Domain;

public enum MediaKind { Unknown = 0, Live = 1, Movie = 2, Series = 3 }

public static class MediaClassifier
{
    public static MediaKind Classify(string? group, string? source = null, string? explicitType = null)
    {
        var declared = FromTokens(explicitType);
        if (declared != MediaKind.Unknown) return declared;
        if (Uri.TryCreate(source, UriKind.Absolute, out var uri) && uri.Scheme is "http" or "https")
        {
            // Usar somente segmentos do caminho, nunca query ou credenciais.
            var segments = uri.AbsolutePath.Split('/', StringSplitOptions.RemoveEmptyEntries);
            // As convenções de IPTV usam o primeiro segmento; não interpretar nomes de arquivos.
            if (segments.Length >= 2)
            {
                var route = segments[0].ToLowerInvariant();
                if (route == "live") return MediaKind.Live;
                if (route == "movie") return MediaKind.Movie;
                if (route == "series") return MediaKind.Series;
            }
        }
        return FromTokens(group);
    }

    static MediaKind FromTokens(string? value)
    {
        var words = EpgGuide.NormalizeName(value ?? "").Split(
            [' ', '|', '/', '-', '_', ':', '(', ')', '[', ']'], StringSplitOptions.RemoveEmptyEntries);
        bool movie = words.Any(w => w is "FILME" or "FILMES" or "MOVIE" or "MOVIES" or "CINEMA");
        bool series = words.Any(w => w is "SERIE" or "SERIES" or "EPISODIO" or "EPISODIOS");
        bool live = words.Any(w => w is "TV" or "LIVE" or "CANAIS" or "CHANNELS");
        if ((movie ? 1 : 0) + (series ? 1 : 0) + (live ? 1 : 0) != 1) return MediaKind.Unknown;
        return movie ? MediaKind.Movie : series ? MediaKind.Series : MediaKind.Live;
    }
}
