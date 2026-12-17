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
        token.ThrowIfCancellationRequested();
        // Só ler o índice básico, sem agregar episódios, abrir outro banco ou
        // consultar a rede. A página de detalhes identifica por título + grupo,
        // então não oferecemos homônimos indistinguíveis nesse mesmo grupo.
        var order = alphabetical ? "d.title COLLATE PTBR" : "d.normalized=$p0 DESC,d.normalized";
        order += ",d.title,d.grp";
        var category = group.Length == 0 ? "" : " AND d.grp=$p1";
        const string eligible = """
            WHERE source.id=1 AND d.done=0 AND instr(d.normalized,$p0)>0
              AND NOT EXISTS(SELECT 1 FROM deferred_series other
                WHERE other.title=d.title AND other.grp=d.grp AND other.series_id<>d.series_id)
            """;
        // Em Minha lista, partir das chaves salvas resolve cada título pelo
        // índice, sem varrer todas as séries que ainda aguardam sincronização.
        // Na busca geral, marcar como favorito apenas os títulos da página.
        var sql = favorites
            ? $"""
              SELECT d.title,d.grp,1
              FROM catalog_source source
              CROSS JOIN series_favorites f
              CROSS JOIN deferred_series d ON d.title=f.series_title AND d.grp=f.grp
              {eligible}{category}
              ORDER BY {order} LIMIT 12
              """
            : $"""
              WITH page AS MATERIALIZED (
                SELECT d.title,d.grp,d.normalized
                FROM catalog_source source CROSS JOIN deferred_series d
                {eligible}{category}
                ORDER BY {order} LIMIT 12
              )
              SELECT d.title,d.grp,f.series_title IS NOT NULL
              FROM page d LEFT JOIN series_favorites f ON f.series_title=d.title AND f.grp=d.grp
              ORDER BY {order}
              """;
        using var cmd = Cmd(db, sql, EpgGuide.NormalizeName(text), group);
        using var reader = cmd.ExecuteReader();
        while (reader.Read())
        {
            token.ThrowIfCancellationRequested();
            pending.Add(new(reader.GetString(0), reader.GetString(1), 0, 0, reader.GetBoolean(2)));
        }
    }
}
