namespace Core.Domain;

public static class ArtworkAddress
{
    // Importação preserva HTTP protegido; acesso pela rede exige autorização separada.
    public static string? Accept(string? value, bool allowHttp = false)
    {
        if (string.IsNullOrWhiteSpace(value) || value.Length > 4096 ||
            !Uri.TryCreate(value.Trim(), UriKind.Absolute, out var uri) ||
            (uri.Scheme != Uri.UriSchemeHttps && !(allowHttp && uri.Scheme == Uri.UriSchemeHttp)) ||
            uri.Host.Length == 0 || uri.UserInfo.Length != 0 || uri.Fragment.Length != 0 || uri.IsLoopback)
            return null;
        return uri.AbsoluteUri;
    }

    static readonly string[] Fields = ["tvg-logo","tvg-cover","cover","cover_big","poster","stream_icon","movie_image","movie-image","logo","icon","image"];
    public static string? FromAttributes(IReadOnlyDictionary<string,string> attrs)
    {
        foreach (var key in Fields)
            if (attrs.TryGetValue(key,out var value) && Accept(value,allowHttp:true) is { } address)
                return address;
        return null;
    }

    // API pode fornecer caminho absoluto no servidor ou URL sem esquema.
    // Não carregar credenciais da query da API junto com a imagem.
    public static string? ResolveProvider(string? value,Uri endpoint)
    {
        if (Accept(value,allowHttp:true) is { } absolute) return absolute;
        if (string.IsNullOrWhiteSpace(value) || value.Length > 4096) return null;
        var relative = value.Trim();
        if (!relative.StartsWith("/",StringComparison.Ordinal) || relative.Contains('\\')) return null;
        if (!Uri.TryCreate(endpoint,relative,out var target)) return null;
        if (endpoint.Scheme == Uri.UriSchemeHttps && target.Scheme != Uri.UriSchemeHttps) return null;
        return Accept(target.AbsoluteUri,allowHttp:true);
    }

    public static Uri? Redirect(Uri current, Uri? location, bool allowHttp)
    {
        if (location is null || !Uri.TryCreate(current,location,out var target) ||
            Accept(target.AbsoluteUri,allowHttp) is null ||
            (current.Scheme == Uri.UriSchemeHttps && target.Scheme != Uri.UriSchemeHttps))
            return null;
        return target;
    }
}
