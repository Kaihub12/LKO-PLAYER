using Microsoft.Data.Sqlite;

namespace Infrastructure;

public sealed partial class CatalogLibrary
{
    const int BackupId = 0x4c4b4f42;
    const string BackupMarker = "LKO PLAYER · backup de lista · v1";
    const long MaxBackupBytes = 2L * 1024 * 1024 * 1024;

    static object? BackupScalar(SqliteConnection db,string sql)
    {
        using var cmd = db.CreateCommand(); cmd.CommandText = sql;
        return cmd.ExecuteScalar();
    }
    static void BackupExec(SqliteConnection db,string sql)
    {
        using var cmd = db.CreateCommand(); cmd.CommandText = sql;
        cmd.ExecuteNonQuery();
    }
    static void CheckIntegrity(SqliteConnection db)
    {
        if (!string.Equals(BackupScalar(db,"PRAGMA quick_check(1)") as string,"ok",StringComparison.Ordinal))
            throw new FormatException("Backup corrompido.");
    }
    static void CheckFile(string path)
    {
        var file = new FileInfo(path);
        if (!file.Exists || file.Length is <= 0 or > MaxBackupBytes ||
            (file.Attributes & FileAttributes.ReparsePoint) != 0)
            throw new FormatException("Arquivo de backup inválido ou maior que 2 GiB.");
    }
    static void CleanupStage(string stage)
    {
        foreach (var suffix in new[]{"","-wal","-shm","-journal"})
            try { File.Delete(stage+suffix); } catch (IOException) { } catch (UnauthorizedAccessException) { }
    }

    // Snapshot consistente pelo SQLite, incluindo alterações confirmadas no WAL.
    // Nunca exportar as credenciais em texto nem substituir um arquivo existente.
    public void Backup(int number,string destination)
    {
        var source = DatabasePath(number);
        if (!File.Exists(source)) throw new FileNotFoundException("Lista não encontrada.");
        destination = Path.GetFullPath(destination);
        var relative = Path.GetRelativePath(Path.GetFullPath(folder),destination);
        if (!Path.IsPathRooted(relative) && relative != ".." &&
            !relative.StartsWith(".." + Path.DirectorySeparatorChar,StringComparison.Ordinal))
            throw new ArgumentException("Escolha um destino fora da pasta de dados do aplicativo.");
        if (File.Exists(destination)) throw new IOException("Escolha um novo nome de arquivo.");
        var stage = destination + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            using (var original = ExistingDatabase(source,SqliteOpenMode.ReadOnly))
            using (var copy = ExistingDatabase(stage,SqliteOpenMode.ReadWriteCreate))
            {
                original.Open(); copy.Open();
                original.BackupDatabase(copy);
                BackupExec(copy,"PRAGMA journal_mode=DELETE");
                BackupExec(copy,$"PRAGMA application_id={BackupId}");
                BackupExec(copy,"CREATE TABLE lko_backup_marker(secret BLOB NOT NULL)");
                using (var cmd = copy.CreateCommand())
                {
                    cmd.CommandText = "INSERT INTO lko_backup_marker VALUES($secret)";
                    cmd.Parameters.AddWithValue("$secret",protector.Protect(BackupMarker));
                    cmd.ExecuteNonQuery();
                }
                CheckIntegrity(copy);
            }
            CheckFile(stage);
            File.Move(stage,destination);
        }
        finally { CleanupStage(stage); }
    }

    // Restaura somente como lista nova. O marcador é vinculado ao protetor/usuário;
    // não é uma assinatura do arquivo inteiro. Use apenas backups próprios e confiáveis.
    public int RestoreAsNew(string backup)
    {
        backup = Path.GetFullPath(backup);
        CheckFile(backup);
        int number = checked(Numbers().Max()+1);
        var target = DatabasePath(number);
        var stage = Path.Combine(folder,"restore-"+Guid.NewGuid().ToString("N")+".tmp");
        try
        {
            using (var original = ExistingDatabase(backup,SqliteOpenMode.ReadOnly))
            using (var copy = ExistingDatabase(stage,SqliteOpenMode.ReadWriteCreate))
            {
                original.Open();
                BackupExec(original,"PRAGMA trusted_schema=OFF; PRAGMA query_only=ON");
                if (Convert.ToInt64(BackupScalar(original,"PRAGMA application_id")) != BackupId ||
                    Convert.ToInt64(BackupScalar(original,"PRAGMA user_version")) is not (9 or 10))
                    throw new FormatException("Formato de backup incompatível.");
                if (Convert.ToInt64(BackupScalar(original,"SELECT COUNT(*) FROM sqlite_schema WHERE type IN ('trigger','view')")) != 0)
                    throw new FormatException("Esquema de backup inválido.");
                if (BackupScalar(original,"SELECT secret FROM lko_backup_marker LIMIT 1") is not byte[] encrypted ||
                    protector.Unprotect(encrypted) != BackupMarker)
                    throw new FormatException("Backup de outro usuário ou inválido.");
                CheckIntegrity(original);
                copy.Open();
                original.BackupDatabase(copy);
                BackupExec(copy,"PRAGMA journal_mode=DELETE; PRAGMA trusted_schema=OFF");
                // O snapshot deve conter o esquema corrente; não executar migrações de arquivo externo.
                if (Convert.ToInt64(BackupScalar(copy,"""
                    SELECT COUNT(*) FROM sqlite_schema WHERE type='table' AND name IN
                    ('channels','favorites','history','progress','search','series_episodes','series_favorites',
                    'epg_channels','epg_names','epg_programmes','epg_source','catalog_source')
                    """)) != 12)
                    throw new FormatException("Backup incompleto.");
                if (Convert.ToInt64(BackupScalar(copy,"PRAGMA user_version")) == 10 &&
                    Convert.ToInt64(BackupScalar(copy,"SELECT COUNT(*) FROM sqlite_schema WHERE type='table' AND name='deferred_series'")) != 1)
                    throw new FormatException("Backup híbrido incompleto.");
                BackupExec(copy,"DROP TABLE lko_backup_marker; PRAGMA application_id=0");
                CheckIntegrity(copy);
            }
            CheckFile(stage);
            File.Move(stage,target); // sem overwrite, inclusive se outra instância criar a lista
            return number;
        }
        finally { CleanupStage(stage); }
    }
}
