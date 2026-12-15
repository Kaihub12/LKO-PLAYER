namespace Core.Domain;

public enum PlaybackTrackKind { Audio, Subtitle }
public sealed record PlaybackTrack(int Id, string Label, bool Selected);

public static class PlaybackTracks
{
    // Os IDs do VLC não são índices de uma lista. -1 desativa legendas;
    // nenhum idioma ou faixa inexistente deve ser inventado.
    public static IReadOnlyList<PlaybackTrack> Options(
        IEnumerable<(int Id, string? Name)> descriptions, int selectedId, PlaybackTrackKind kind)
    {
        List<PlaybackTrack> result = [];
        HashSet<int> seen = [];
        var actual = descriptions.Where(x => x.Id >= 0).ToList();
        if (actual.Count == 0) return result.AsReadOnly();
        if (kind == PlaybackTrackKind.Subtitle)
            result.Add(new(-1, "Desativar legendas", selectedId == -1));
        foreach (var item in actual)
        {
            if (!seen.Add(item.Id)) continue;
            var label = string.IsNullOrWhiteSpace(item.Name)
                ? (kind == PlaybackTrackKind.Audio ? $"Áudio {item.Id}" : $"Legenda {item.Id}")
                : item.Name.Trim();
            // Limita a apresentação de metadados remotos; não altera o ID.
            label = new string(label.Where(c => !char.IsControl(c)).Take(180).ToArray());
            if (string.IsNullOrWhiteSpace(label)) label = $"Faixa {item.Id}";
            result.Add(new(item.Id, label, selectedId == item.Id));
        }
        return result.AsReadOnly();
    }
}
