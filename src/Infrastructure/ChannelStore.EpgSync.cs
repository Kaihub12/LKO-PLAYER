using System.Text.Json;
using Microsoft.Data.Sqlite;

namespace Infrastructure;

public sealed class EpgSubscription(string source, EpgValidators validators)
{
    public string Source { get; } = source;
    public EpgValidators Validators { get; } = validators;
}
public sealed class EpgSavedSource(string revision, EpgSubscription subscription, DateTimeOffset checkedAt)
{
    public string Revision { get; } = revision;
    public EpgSubscription Subscription { get; } = subscription;
    public DateTimeOffset CheckedAt { get; } = checkedAt;
    public bool IsDue(DateTimeOffset now) => now - CheckedAt >= TimeSpan.FromHours(8);
}

public partial class ChannelStore
{
    public bool HasSavedEpgSource()
    {
        using var db = Open();
        return Convert.ToInt64(Scalar(db, "SELECT EXISTS(SELECT 1 FROM epg_source WHERE id=1)")) != 0;
    }

    public EpgSavedSource? ReadEpgSource()
    {
        using var db = Open();
        using var readerCommand = Cmd(db, "SELECT revision,payload,checked_at FROM epg_source WHERE id=1");
        using var reader = readerCommand.ExecuteReader();
        if (!reader.Read()) return null;
        var subscription = JsonSerializer.Deserialize<EpgSubscription>(_secret.Unprotect((byte[])reader[1]));
        if (subscription is null || !EpgSourceLoader.IsRemote(subscription.Source) || subscription.Validators is null)
            throw new FormatException("Configuração de guia inválida.");
        return new(reader.GetString(0), subscription, DateTimeOffset.FromUnixTimeSeconds(reader.GetInt64(2)));
    }

    static void EnsureEpgRevision(SqliteConnection db, string? expected)
    {
        if (expected is null) return;
        using var cmd = Cmd(db, "SELECT revision FROM epg_source WHERE id=1");
        if (!string.Equals(cmd.ExecuteScalar() as string, expected, StringComparison.Ordinal))
            throw new InvalidOperationException("Fonte EPG alterada durante a sincronização.");
    }

    void SaveEpgSource(SqliteConnection db, EpgSubscription? source, DateTimeOffset now)
    {
        using var delete = Cmd(db, "DELETE FROM epg_source");
        delete.ExecuteNonQuery();
        if (source is null) return;
        if (!EpgSourceLoader.IsRemote(source.Source)) throw new FormatException("Fonte EPG inválida.");
        var payload = _secret.Protect(JsonSerializer.Serialize(source));
        using var insert = Cmd(db, "INSERT INTO epg_source(id,revision,payload,checked_at) VALUES(1,$p0,$p1,$p2)",
            Guid.NewGuid().ToString("N"), payload, now.ToUnixTimeSeconds());
        insert.ExecuteNonQuery();
    }

    public EpgImportResult ReplaceRemoteEpg(EpgFetch fetch, string source, bool remember,
        DateTimeOffset now, CancellationToken token = default, string? expectedRevision = null)
    {
        if (fetch.Guide is null) throw new FormatException("Guia ausente.");
        return ReplaceEpgCore(fetch.Guide, now, remember ? new(source, fetch.Validators) : null,
            expectedRevision, token);
    }

    public void ConfirmEpgUnchanged(EpgSavedSource saved, EpgValidators validators, DateTimeOffset now,
        CancellationToken token = default)
    {
        token.ThrowIfCancellationRequested();
        using var db = Open();
        using var tx = db.BeginTransaction();
        EnsureEpgRevision(db, saved.Revision);
        PruneEpgCore(db, now);
        SaveEpgSource(db, new(saved.Subscription.Source, validators), now);
        token.ThrowIfCancellationRequested();
        tx.Commit();
    }

    public void ForgetEpgSource()
    {
        using var db = Open();
        using var cmd = Cmd(db, "DELETE FROM epg_source");
        cmd.ExecuteNonQuery();
    }

    static int PruneEpgCore(SqliteConnection db, DateTimeOffset now)
    {
        using var cmd = Cmd(db, "DELETE FROM epg_programmes WHERE ends<=$p0 OR starts>=$p1",
            now.AddDays(-1).ToUnixTimeSeconds(), now.AddDays(7).ToUnixTimeSeconds());
        return cmd.ExecuteNonQuery();
    }

    public int PruneEpg(DateTimeOffset now)
    {
        using var db = Open();
        return PruneEpgCore(db, now);
    }
}
