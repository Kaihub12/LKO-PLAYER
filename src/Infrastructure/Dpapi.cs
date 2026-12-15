using System.Runtime.Versioning;
using System.Security.Cryptography;
using System.Text;
using Core.Domain;

namespace Infrastructure;

[SupportedOSPlatform("windows")]
public sealed class Dpapi : ISecretProtector
{
    public byte[] Protect(string text) =>
        ProtectedData.Protect(Encoding.UTF8.GetBytes(text), null, DataProtectionScope.CurrentUser);

    public string Unprotect(byte[] data) =>
        Encoding.UTF8.GetString(ProtectedData.Unprotect(data, null, DataProtectionScope.CurrentUser));
}
