namespace Infrastructure;

public static partial class XtreamApiSource
{
    // Reconhece somente a rota de exportação Xtream explícita, na mesma origem.
    // Não seguir redirects, adivinhar credenciais ou transformar M3U genérico.
    public static string? TryPlaylistLocation(string? location)
    {
        if (!Uri.TryCreate(location,UriKind.Absolute,out var uri) ||
            uri.Scheme is not ("http" or "https") || uri.UserInfo.Length != 0 ||
            uri.Fragment.Length != 0 || !uri.AbsolutePath.EndsWith("/get.php",StringComparison.OrdinalIgnoreCase))
            return null;
        try
        {
            var fields = new Dictionary<string,string>(StringComparer.Ordinal);
            foreach (var field in uri.Query.TrimStart('?').Split('&'))
            {
                var pair = field.Split('=',2);
                if (pair.Length != 2 || !fields.TryAdd(pair[0],Uri.UnescapeDataString(pair[1]))) return null;
            }
            if (!fields.TryGetValue("username",out var user) || !fields.TryGetValue("password",out var pass)) return null;
            // Não mudar o significado de filtros ou parâmetros desconhecidos.
            if (fields.Keys.Any(k => k is not ("username" or "password" or "type" or "output"))) return null;
            if (fields.TryGetValue("type",out var type) && type is not ("m3u" or "m3u_plus")) return null;
            if (fields.TryGetValue("output",out var output) && output is not ("ts" or "m3u8")) return null;
            var server = uri.GetLeftPart(UriPartial.Authority)+uri.AbsolutePath[..^"get.php".Length];
            var result = CreateLocation(server,user,pass,allowHttp:uri.Scheme=="http");
            _ = new Access(result);
            return result;
        }
        catch (Exception e) when (e is FormatException or ArgumentException or InvalidOperationException) { return null; }
    }
}
