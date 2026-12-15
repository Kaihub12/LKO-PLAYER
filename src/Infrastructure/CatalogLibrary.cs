using Core.Domain;

namespace Infrastructure;

public sealed class CatalogLibrary(string folder, ISecretProtector protector)
{
    // A primeira lista mantém o banco das instalações anteriores.
    public ChannelStore Open(int number)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(number);
        var file = number == 1 ? "catalogo.db" : $"catalogo-{number}.db";
        return new ChannelStore(Path.Combine(folder, file), protector);
    }

    string LabelPath(int number) => Path.Combine(folder, $"lista-{number}.nome");

    public string Label(int number)
    {
        var path = LabelPath(number);
        try
        {
            if (File.Exists(path)) return $"{number} · {File.ReadAllText(path)}";
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
        return $"Lista {number}";
    }

    public void Rename(int number, string name)
    {
        name = name.Trim();
        if (name.Length is 0 or > 40 || name.Any(char.IsControl) || name.Contains("://"))
            throw new ArgumentException("Nome inválido.");
        File.WriteAllText(LabelPath(number), name);
    }

    public List<int> Numbers()
    {
        var result = new SortedSet<int> { 1 };
        foreach (var path in Directory.EnumerateFiles(folder, "catalogo-*.db"))
        {
            var name = Path.GetFileNameWithoutExtension(path);
            if (int.TryParse(name.AsSpan("catalogo-".Length), out var n) && n > 1 && name == $"catalogo-{n}")
                result.Add(n);
        }
        return result.ToList();
    }
}
