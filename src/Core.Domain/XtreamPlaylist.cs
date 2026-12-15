namespace Core.Domain;

// Integração pelo endpoint de exportação M3U do provedor, sem cadastro no player.
public static class XtreamPlaylist
{
    public static string Create(string server, string username, string password, bool allowHttp = false)
    {
        server = server.Trim();
        if (!Uri.TryCreate(server, UriKind.Absolute, out var uri) ||
            uri.Scheme is not ("http" or "https") || uri.Host.Length == 0 ||
            uri.UserInfo.Length != 0 || uri.Query.Length != 0 || uri.Fragment.Length != 0)
            throw new FormatException("Informe o servidor HTTP(S), sem credenciais, parâmetros ou fragmento.");
        if (uri.Scheme == "http" && !allowHttp)
            throw new FormatException("Autorize HTTP somente se confiar no provedor; prefira HTTPS.");
        if (string.IsNullOrWhiteSpace(username) || string.IsNullOrWhiteSpace(password) ||
            username.Length > 1024 || password.Length > 1024 ||
            username.Any(char.IsControl) || password.Any(char.IsControl))
            throw new FormatException("Informe usuário e senha válidos.");
        var builder = new UriBuilder(uri);
        builder.Path = uri.AbsolutePath.TrimEnd('/') + "/get.php";
        builder.Query = "username=" + Uri.EscapeDataString(username) + "&password=" +
            Uri.EscapeDataString(password) + "&type=m3u_plus&output=ts";
        var result = builder.Uri.AbsoluteUri;
        if (result.Length > 8192) throw new FormatException("Endereço da fonte longo demais.");
        return result;
    }
}
