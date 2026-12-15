namespace Infrastructure;

// Cache descartável: nunca contém a URL original ou dados do catálogo.
public sealed class ArtworkDiskCache
{
    public const int MaxEntryBytes = 1024 * 1024;
    readonly string _folder;
    readonly object _gate = new();
    readonly Dictionary<string, Entry> _entries = new(StringComparer.Ordinal);
    sealed record Entry(string Key, long Size, DateTime Access);
    long _budget, _used;
    bool _initialized;

    public ArtworkDiskCache(string folder, long budget)
    {
        _folder = Path.GetFullPath(folder);
        _budget = budget >= 0 ? budget : throw new ArgumentOutOfRangeException(nameof(budget));
    }

    static bool IsKey(string key) => key.Length == 64 && key.All(c => c is >= '0' and <= '9' or >= 'A' and <= 'F');
    string PathFor(string key) => Path.Combine(_folder, key + ".thumb");
    static bool SafeFile(FileInfo file) => (file.Attributes & FileAttributes.ReparsePoint) == 0;
    bool Ready()
    {
        Directory.CreateDirectory(_folder);
        if ((File.GetAttributes(_folder) & FileAttributes.ReparsePoint) != 0)
            throw new IOException("Diretório de cache inválido.");
        if (_initialized) return true;
        _entries.Clear();
        _used = 0;
        foreach (var file in new DirectoryInfo(_folder).EnumerateFiles("*.thumb"))
        {
            string key = Path.GetFileNameWithoutExtension(file.Name);
            if (!IsKey(key) || !SafeFile(file)) continue;
            if (file.Length is <= 0 or > MaxEntryBytes) { file.Delete(); continue; }
            _entries[key] = new(key, file.Length, file.LastWriteTimeUtc);
            _used += file.Length;
        }
        _initialized = true;
        Trim(_budget);
        return true;
    }
    public long Used
    {
        get { lock (_gate) { Ready(); return _used; } }
    }
    public void Resize(long budget)
    {
        if (budget < 0) throw new ArgumentOutOfRangeException(nameof(budget));
        lock (_gate)
        {
            _budget = budget;
            if (_initialized) { Ready(); Trim(budget); }
        }
    }
    public byte[]? Read(string key)
    {
        if (!IsKey(key)) return null;
        lock (_gate)
        {
            Ready();
            if (!_entries.TryGetValue(key, out var entry)) return null;
            var file = new FileInfo(PathFor(key));
            if (!file.Exists) { Forget(key); return null; }
            if (!SafeFile(file)) { Forget(key); return null; }
            using var stream = new FileStream(file.FullName, FileMode.Open, FileAccess.Read, FileShare.Read);
            if (stream.Length is <= 0 or > MaxEntryBytes) return null;
            var data = new byte[(int)stream.Length];
            stream.ReadExactly(data);
            var now = DateTime.UtcNow;
            File.SetLastWriteTimeUtc(file.FullName, now);
            _entries[key] = entry with { Access = now };
            return data;
        }
    }
    public void Put(string key, byte[] data)
    {
        if (!IsKey(key)) throw new ArgumentException("Chave de cache inválida.", nameof(key));
        if (data.Length is <= 0 or > MaxEntryBytes) return;
        lock (_gate)
        {
            Ready();
            if (data.LongLength > _budget) return;
            Remove(key);
            Trim(_budget - data.LongLength);
            var path = PathFor(key);
            var temp = Path.Combine(_folder, Guid.NewGuid().ToString("N") + ".tmp");
            try
            {
                using (var stream = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                    stream.Write(data);
                // Não substituir um link ou arquivo desconhecido.
                File.Move(temp, path);
                var now = DateTime.UtcNow;
                _entries.Add(key, new(key, data.LongLength, now));
                _used += data.LongLength;
            }
            finally { File.Delete(temp); }
        }
    }
    public void Delete(string key)
    {
        if (!IsKey(key)) return;
        lock (_gate) { Ready(); Remove(key); }
    }
    public void Clear()
    {
        lock (_gate)
        {
            // Reexaminar o diretório também encontra arquivos criados em outra execução.
            _initialized = false;
            Ready();
            foreach (var key in _entries.Keys.ToArray()) Remove(key);
        }
    }
    void Trim(long target)
    {
        if (_used <= target) return;
        foreach (var entry in _entries.Values.OrderBy(e => e.Access).ThenBy(e => e.Key).ToArray())
        {
            if (_used <= target) break;
            Remove(entry.Key);
        }
    }
    void Remove(string key)
    {
        if (!_entries.ContainsKey(key)) return;
        var file = new FileInfo(PathFor(key));
        if (file.Exists && SafeFile(file)) file.Delete();
        Forget(key);
    }
    void Forget(string key)
    {
        if (_entries.Remove(key, out var entry)) _used -= entry.Size;
    }
}
