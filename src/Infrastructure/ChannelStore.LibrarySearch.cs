using Core.Domain;
using Microsoft.Data.Sqlite;

namespace Infrastructure;

public partial class ChannelStore
{
    // As duas seções usam a mesma transação. Uma série sincronizada durante a
    // pesquisa aparece como título ou como episódios, sem uma lacuna entre eles.
    public (List<ChannelRow> Rows, IReadOnlyList<SeriesTitle> Pending) SearchLibrary(
        string text, string group, bool favorites, int limit, bool alphabetical = false,
        CancellationToken token = default)
    {
        List<SeriesTitle> pending = [];
        var rows = SearchPage(text, group, favorites, limit, false, alphabetical, null, 0, token, pending);
        return (rows, pending);
    }

    static void ReadPendingMatches(SqliteConnection db, string text, string group,
        bool favorites, bool alphabetical, List<SeriesTitle> pending, CancellationToken token)
    {
        // Só ler o índice básico, sem agregar episódios, abrir outro banco ou
        // consultar a rede. A página de detalhes identifica por título + grupo,
        // então não oferecemos homônimos indistinguíveis nesse mesmo grupo.
        var order = alphabetical ? "d.title COLLATE PTBR" : "d.normalized=$p0 DESC,d.normalized";
        using var cmd = Cmd(db, $"""
            SELECT d.title,d.grp,f.series_title IS NOT NULL
            FROM deferred_series d
            LEFT JOIN series_favorites f ON f.series_title=d.title AND f.grp=d.grp
            WHERE d.done=0 AND instr(d.normalized,$p0)>0
              AND ($p1='' OR d.grp=$p1)
              AND ($p2=0 OR f.series_title IS NOT NULL)
              AND EXISTS(SELECT 1 FROM catalog_source WHERE id=1)
              AND NOT EXISTS(SELECT 1 FROM deferred_series other
                WHERE other.title=d.title AND other.grp=d.grp AND other.series_id<>d.series_id)
            ORDER BY {order},d.title,d.grp LIMIT 12
            """, EpgGuide.NormalizeName(text), group, favorites);
        using var reader = cmd.ExecuteReader();
        while (reader.Read())
        {
            token.ThrowIfCancellationRequested();
            pending.Add(new(reader.GetString(0), reader.GetString(1), 0, 0, reader.GetBoolean(2)));
        }
    }
}
