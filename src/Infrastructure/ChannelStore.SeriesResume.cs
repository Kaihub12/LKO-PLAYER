using Core.Domain;

namespace Infrastructure;

public partial class ChannelStore
{
    // Esta consulta é local à lista e não lê endereços ou segredos. Partir da
    // série, não varrer o histórico de toda a biblioteca nem limitar à prateleira.
    public EpisodeRow? ReadSeriesResume(SeriesTitle series)
    {
        using var db = Open();
        using var cmd = Cmd(db, """
            SELECT c.id,c.key,c.name,c.grp,f.key IS NOT NULL,p.position_ms,p.duration_ms,
                   c.tvg_id,c.media_kind,s.season,s.episode
            FROM series_episodes s
            CROSS JOIN channels c ON c.id=s.channel_id
            JOIN progress p ON p.key=c.key JOIN history h ON h.key=c.key
            LEFT JOIN favorites f ON f.key=c.key
            WHERE s.series_title=$p0 AND c.grp=$p1 AND c.media_kind=$p2
              AND NOT EXISTS(SELECT 1 FROM channels other WHERE other.key=c.key AND other.id<>c.id)
              AND NOT EXISTS(SELECT 1 FROM deferred_series d WHERE d.title=$p0 AND d.grp=$p1 LIMIT 1 OFFSET 1)
            """ + RecentOrder + " LIMIT 1",series.Title,series.Group,(int)MediaKind.Series);
        using var rows=cmd.ExecuteReader();
        return rows.Read() ? new EpisodeRow(ReadRow(rows),rows.GetInt32(9),rows.GetInt32(10)) : null;
    }
}
