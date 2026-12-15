using Core.Domain;

namespace Infrastructure;

// Exclusivo de uma importação. Não guarda URLs de reprodução nem persiste texto
// adicional. Reaproveita a mesma proteção de metadados repetidos, com cota em RAM.
sealed class ImportMetadataCache(ISecretProtector protector)
{
    readonly BoundedLruCache<byte[]> _cache = new(4 * 1024 * 1024);

    public byte[] Protect(string value)
    {
        if (_cache.TryGet(value, out var hit) && hit is not null) return hit;
        var encrypted = protector.Protect(value);
        _cache.Put(value, encrypted, 256L + 2L * value.Length + encrypted.Length);
        return encrypted;
    }
}
