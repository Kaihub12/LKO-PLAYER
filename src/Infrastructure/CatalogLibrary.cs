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
