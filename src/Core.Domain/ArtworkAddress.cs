namespace Core.Domain;

public static class ArtworkAddress
{
    static bool InvalidCharacters(string value) => value.Contains('\\') ||
        value.AsSpan().ContainsAnyInRange('\0','\u001f') || value.AsSpan().ContainsAnyInRange('\u007f','\u009f');

    // Importação preserva HTTP protegido; acesso pela rede exige autorização separada.
    public static string? Accept(string? value, bool allowHttp = false)
    {
        if (string.IsNullOrWhiteSpace(value) || value.Length > 4096 || InvalidCharacters(value) ||
            !Uri.TryCreate(value.Trim(), UriKind.Absolute, out var uri) ||
            (uri.Scheme != Uri.UriSchemeHttps && !(allowHttp && uri.Scheme == Uri.UriSchemeHttp)) ||
            uri.Host.Length == 0 || uri.UserInfo.Length != 0 || uri.Fragment.Length != 0 || uri.IsLoopback)
            return null;
        return uri.AbsoluteUri;
    }

    static readonly string[] Fields = ["tvg-logo","tvg-cover","cover","cover_big","poster","stream_icon","movie_image","movie-image","logo","icon","image","tvg_logo","tvg-art","tvg-poster","poster_url","cover_url","tvg-icon","tvg-image","logo_url","movie_cover"];
    public static string? FromAttributes(IReadOnlyDictionary<string,string> attrs,Uri? endpoint = null)
    {
        foreach (var key in Fields)
        {
            if (!attrs.TryGetValue(key,out var value)) continue;
            value = value.Trim().Replace("&amp;", "&", StringComparison.OrdinalIgnoreCase);
            if (endpoint is null && value.StartsWith("//", StringComparison.Ordinal)) value = "https:" + value;
            if ((endpoint is null ? Accept(value,allowHttp:true) : ResolveProvider(value,endpoint)) is { } address)
                return address;
        }
        return null;
    }

    // API pode fornecer caminho absoluto no servidor ou URL sem esquema.
    // Não carregar credenciais da query da API junto com a imagem.
    public static string? ResolveProvider(string? value,Uri endpoint)
    {
        if (string.IsNullOrWhiteSpace(value) || value.Length > 4096 ||
            InvalidCharacters(value)) return null;
        var relative = value.Trim();
        // Muitos painéis usam textos sentinela no primeiro campo e uma capa válida no próximo.
        if (relative is "0" or "-" or "/" || relative.Equals("null",StringComparison.OrdinalIgnoreCase) ||
            relative.Equals("false",StringComparison.OrdinalIgnoreCase) ||
            relative.Equals("N/A",StringComparison.OrdinalIgnoreCase)) return null;
        if (relative.StartsWith("//",StringComparison.Ordinal))
            return Accept(endpoint.Scheme + ":" + relative,allowHttp:true);
        if (Accept(relative,allowHttp:true) is { } absolute) return absolute;
        if (relative.StartsWith("?",StringComparison.Ordinal) ||
            relative.StartsWith("#",StringComparison.Ordinal) || relative.Contains(':')) return null;
        // Aceitar caminhos relativos à raiz e à pasta da API/lista, sem herdar a query.
        var clean = new UriBuilder(endpoint) { Query="", Fragment="", UserName="", Password="" }.Uri;
        if (!Uri.TryCreate(clean,relative,out var target)) return null;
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
