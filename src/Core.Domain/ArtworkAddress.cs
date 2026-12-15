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

    static readonly string[] Fields = ["tvg-logo","tvg-cover","cover","cover_big","poster","stream_icon","logo","image"];
    public static string? FromAttributes(IReadOnlyDictionary<string,string> attrs)
    {
        foreach (var key in Fields)
            if (attrs.TryGetValue(key,out var value) && Accept(value,allowHttp:true) is { } address)
                return address;
        return null;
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
