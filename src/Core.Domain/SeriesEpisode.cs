using System.Text.RegularExpressions;

namespace Core.Domain;

public sealed record EpisodeIdentity(string Title, int Season, int Episode);

public static partial class SeriesEpisode
{
    [GeneratedRegex(@"^(?<title>.+?)[\s._-]+(?:S(?<season>[0-9]{1,3})\s*E(?<episode>[0-9]{1,4})|(?<season>[0-9]{1,3})x(?<episode>[0-9]{1,4}))(?=$|[\s._:()\[\]-])",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Pattern();

    public static EpisodeIdentity? Parse(string name)
    {
        if (string.IsNullOrWhiteSpace(name) || name.Length > 4096) return null;
        var match = Pattern().Match(name.Trim());
        if (!match.Success || !int.TryParse(match.Groups["season"].Value, out var season)
            || !int.TryParse(match.Groups["episode"].Value, out var episode) || episode < 1)
            return null;
        var title = match.Groups["title"].Value.Trim(' ', '.', '_', '-');
        return title.Length == 0 ? null : new(title, season, episode);
    }
}
