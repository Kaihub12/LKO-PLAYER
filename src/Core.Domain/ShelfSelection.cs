namespace Core.Domain;

public static class ShelfSelection
{
    // Alterna as duas origens, completando vagas com a origem não vazia.
    public static IReadOnlyList<T> Merge<T>(IEnumerable<T> first,IEnumerable<T> second,int limit)
    {
        if (limit < 0) throw new ArgumentOutOfRangeException(nameof(limit));
        using var a = first.GetEnumerator();
        using var b = second.GetEnumerator();
        List<T> result = [];
        bool hasA = true, hasB = true;
        while (result.Count < limit && (hasA || hasB))
        {
            if (hasA) { hasA = a.MoveNext(); if (hasA) result.Add(a.Current); }
            if (result.Count == limit) break;
            if (hasB) { hasB = b.MoveNext(); if (hasB) result.Add(b.Current); }
        }
        return result;
    }
}
