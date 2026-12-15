namespace Core.Domain;

public sealed record ContentMetadata(string Synopsis = "", int? Year = null)
{
    public static ContentMetadata FromSource(string? synopsis, string? year)
    {
        // Metadados de exibição, sem interpretar HTML ou endereços como links.
        var clean = new string((synopsis ?? "").Take(8192)
            .Select(c => char.IsControl(c) ? ' ' : c).ToArray()).Trim();
        if (clean.Length > 2000) clean = clean[..2000];
        int? release = int.TryParse(year, System.Globalization.NumberStyles.None,
            System.Globalization.CultureInfo.InvariantCulture, out var parsed)
            && parsed is >= 1870 and <= 2100 ? parsed : null;
        return new(clean, release);
    }
}
