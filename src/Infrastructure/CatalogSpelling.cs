using Core.Domain;
using Microsoft.Data.Sqlite;

namespace Infrastructure;

// Correção local e limitada a uma palavra ausente do índice inteiro. Uma página
// vazia no fim dos resultados exatos nunca passa para outra grafia.
internal static class CatalogSpelling
{
    public static bool TryCorrect(SqliteConnection db, string[] words, string[] expressions, CancellationToken token)
    {
        if (words.Length is 0 or > 8) return false;
        bool opened = false;
        for (int i = 0; i < words.Length; i++)
        {
            token.ThrowIfCancellationRequested();
            if (words[i].Length is < 4 or > 32 || !words[i].All(char.IsLetter)) continue;
            var word = EpgGuide.NormalizeName(words[i]).ToLowerInvariant();
            if (word.Length < 4 || !word.All(char.IsAsciiLetter)) continue;
            if (!opened)
            {
                using var create = db.CreateCommand();
                create.CommandText = "CREATE VIRTUAL TABLE temp.terms USING fts5vocab(main,search,row)";
                create.ExecuteNonQuery();
                opened = true;
            }
            // A faixa lexicográfica evita percorrer o catálogo ou manter um
            // segundo índice. Preservar prefixos, números, anos e siglas.
            if (HasPrefix(db, word)) continue;
            using var cmd = db.CreateCommand();
            cmd.CommandText = "SELECT term FROM terms WHERE term >= $start AND term < $end LIMIT 512";
            cmd.Parameters.AddWithValue("$start", word[..2]);
            cmd.Parameters.AddWithValue("$end", AfterPrefix(word[..2]));
            using var reader = cmd.ExecuteReader();
            List<string> matches = [];
            while (reader.Read())
            {
                token.ThrowIfCancellationRequested();
                var term = reader.GetString(0);
                if (term.Length < 4 || !term.All(char.IsAsciiLetter) || !OneEdit(word, term)) continue;
                matches.Add($"\"{term}\"");
                if (matches.Count == 8) break;
            }
            if (matches.Count == 0) return false;
            expressions[i] = "(" + string.Join(" OR ", matches) + ")";
            return true;
        }
        return false;
    }

    static bool HasPrefix(SqliteConnection db, string word)
    {
        using var cmd = db.CreateCommand();
        cmd.CommandText = "SELECT 1 FROM terms WHERE term >= $start AND term < $end LIMIT 1";
        cmd.Parameters.AddWithValue("$start", word);
        cmd.Parameters.AddWithValue("$end", AfterPrefix(word));
        return cmd.ExecuteScalar() is not null;
    }

    static string AfterPrefix(string prefix) => prefix[..^1] + (char)(prefix[^1] + 1);

    // Substituição, omissão, inserção ou inversão de duas letras vizinhas.
    static bool OneEdit(ReadOnlySpan<char> a, ReadOnlySpan<char> b)
    {
        if (Math.Abs(a.Length - b.Length) > 1) return false;
        int i = a.CommonPrefixLength(b);
        if (a.Length > b.Length) return a[(i + 1)..].SequenceEqual(b[i..]);
        if (a.Length < b.Length) return a[i..].SequenceEqual(b[(i + 1)..]);
        if (i == a.Length) return false;
        return a[(i + 1)..].SequenceEqual(b[(i + 1)..]) ||
            (i + 1 < a.Length && a[i] == b[i + 1] && a[i + 1] == b[i] && a[(i + 2)..].SequenceEqual(b[(i + 2)..]));
    }
}
