namespace Core.Domain;

public static class ArtworkAddress
{
    // Preservar apenas endereços HTTPS absolutos, sem autenticação no host.
    public static string? Accept(string? value)
    {
        if (string.IsNullOrWhiteSpace(value) || value.Length > 4096 ||
            !Uri.TryCreate(value.Trim(), UriKind.Absolute, out var uri) ||
            uri.Scheme != Uri.UriSchemeHttps || uri.Host.Length == 0 ||
            uri.UserInfo.Length != 0 || uri.Fragment.Length != 0 || uri.IsLoopback)
            return null;
        return uri.AbsoluteUri;
    }
}
