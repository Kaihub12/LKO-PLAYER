using System.Globalization;
using System.Net;
using System.Text.Json;

namespace Infrastructure;

// Apenas dados operacionais, sem nome de usuário, senha ou URL.
public sealed record XtreamAccountStatus(bool Authorized,string Status,DateTimeOffset? ExpiresAt,
    int? ActiveConnections,int? MaxConnections,bool? Trial);

public static partial class XtreamApiSource
{
    static bool AccountAuthorized(JsonElement user) =>
        Field(user,"auth")=="1" ||
        (user.ValueKind==JsonValueKind.Object && user.TryGetProperty("auth",out var auth) &&
            auth.ValueKind==JsonValueKind.True);

    static int? AccountNumber(JsonElement user,string field) =>
        int.TryParse(Field(user,field),NumberStyles.None,CultureInfo.InvariantCulture,out int number) && number>=0
            ? number : null;

    static DateTimeOffset? AccountExpiry(JsonElement user)
    {
        if(!long.TryParse(Field(user,"exp_date"),NumberStyles.None,CultureInfo.InvariantCulture,out long seconds) ||
            seconds<=0 || seconds>253402300799L) return null;
        return DateTimeOffset.FromUnixTimeSeconds(seconds);
    }

    public static async Task<XtreamAccountStatus> CheckAccountAsync(string source,bool allowHttp,
        CancellationToken token=default,HttpClient? client=null)
    {
        var access=new Access(source);
        if(access.Endpoint.Scheme=="http" && !allowHttp)
            throw new FormatException("Autorize HTTP somente se confiar no provedor.");
        using var deadline=CancellationTokenSource.CreateLinkedTokenSource(token);
        deadline.CancelAfter(TimeSpan.FromSeconds(20));
        using var doc=await Document(client ?? Http,access.Api(),DetailLimit,deadline.Token).ConfigureAwait(false);
        if(doc.RootElement.ValueKind!=JsonValueKind.Object ||
            !doc.RootElement.TryGetProperty("user_info",out var user) || user.ValueKind!=JsonValueKind.Object)
            throw new FormatException("O servidor não retornou dados de conta Xtream.");
        var authorized=AccountAuthorized(user);
        // Não mostrar strings arbitrárias vindas do servidor.
        var status=Field(user,"status").Trim().ToLowerInvariant() switch
        {
            "active"=>"Ativa", "expired"=>"Expirada", "disabled"=>"Desativada", "banned"=>"Bloqueada",
            _=>authorized ? "Autenticada" : "Acesso recusado"
        };
        bool? trial=Field(user,"is_trial") switch { "1"=>true,"0"=>false,_=>null };
        return new(authorized,status,AccountExpiry(user),AccountNumber(user,"active_cons"),
            AccountNumber(user,"max_connections"),trial);
    }
}
