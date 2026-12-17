using System.Net;
using System.Net.Http.Headers;
using Infrastructure;
using Xunit;

public sealed class GithubUpdateDownloadRetryTests
{
    static readonly Uri Official=new("https://github.com/Kaihub12/LKO-PLAYER/releases/download/v1.0.0/test.zip");
    static HttpResponseMessage Reply(HttpStatusCode status,int? seconds=null)
    {
        var result=new HttpResponseMessage(status);
        if(seconds.HasValue) result.Headers.RetryAfter=new RetryConditionHeaderValue(TimeSpan.FromSeconds(seconds.Value));
        return result;
    }

    sealed class Handler(params Func<HttpRequestMessage,HttpResponseMessage>[] steps) : HttpMessageHandler
    {
        public int Calls { get; private set; }
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,CancellationToken ct)
        {
            ct.ThrowIfCancellationRequested();
            Assert.True(Calls<steps.Length,"Requisição inesperada.");
            return Task.FromResult(steps[Calls++](request));
        }
    }

    [Theory]
    [InlineData(502,null,1)]
    [InlineData(503,3,3)]
    [InlineData(504,null,1)]
    [InlineData(429,4,4)]
    public async Task Recupera_falha_transitoria_com_uma_espera_limitada(int status,int? hint,int delay)
    {
        var handler=new Handler(_=>Reply((HttpStatusCode)status,hint),req=>
        {
            Assert.Equal(Official,req.RequestUri);
            return Reply(HttpStatusCode.OK);
        });
        using var client=new HttpClient(handler);
        var waits=new List<TimeSpan>();
        using var result=await GithubUpdate.GetOfficialResponseAsync(Official,client,
            (value,ct)=> { waits.Add(value); return Task.CompletedTask; },CancellationToken.None);
        Assert.Equal(HttpStatusCode.OK,result.StatusCode);
        Assert.Equal(TimeSpan.FromSeconds(delay),Assert.Single(waits));
        Assert.Equal(2,handler.Calls);
    }

    [Theory]
    [InlineData(403,null)]
    [InlineData(404,null)]
    [InlineData(429,null)]
    [InlineData(429,60)]
    [InlineData(503,60)]
    public async Task Nao_repete_resposta_definitiva_ou_antes_do_prazo_do_servidor(int status,int? hint)
    {
        var handler=new Handler(_=>Reply((HttpStatusCode)status,hint));
        using var client=new HttpClient(handler);
        await Assert.ThrowsAsync<HttpRequestException>(()=>GithubUpdate.GetOfficialResponseAsync(Official,client,
            (_,_)=>throw new InvalidOperationException(),CancellationToken.None));
        Assert.Equal(1,handler.Calls);
    }

    [Theory]
    [InlineData("invalido")]
    [InlineData("Sat, 01 Jan 2101 00:00:00 GMT")]
    public async Task Nao_ignora_data_distante_ou_prazo_invalido(string prazo)
    {
        var handler=new Handler(_=>
        {
            var response=Reply(HttpStatusCode.ServiceUnavailable);
            response.Headers.TryAddWithoutValidation("Retry-After",prazo);
            return response;
        });
        using var client=new HttpClient(handler);
        await Assert.ThrowsAsync<HttpRequestException>(()=>GithubUpdate.GetOfficialResponseAsync(Official,client,
            (_,_)=>throw new InvalidOperationException(),CancellationToken.None));
        Assert.Equal(1,handler.Calls);
    }

    [Fact]
    public async Task Cancelamento_durante_a_espera_impede_segunda_requisicao()
    {
        var handler=new Handler(_=>Reply(HttpStatusCode.BadGateway));
        using var client=new HttpClient(handler);
        using var cts=new CancellationTokenSource();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(()=>GithubUpdate.GetOfficialResponseAsync(Official,client,
            (_,ct)=> { cts.Cancel(); return Task.FromCanceled(ct); },cts.Token));
        Assert.Equal(1,handler.Calls);
    }

    [Fact]
    public async Task Redirecionamento_nao_renova_a_tentativa()
    {
        var handler=new Handler(_=>Reply(HttpStatusCode.ServiceUnavailable),_=>
        {
            var redirected=Reply(HttpStatusCode.Found);
            redirected.Headers.Location=new Uri("https://release-assets.githubusercontent.com/package.zip");
            return redirected;
        },_=>Reply(HttpStatusCode.ServiceUnavailable));
        using var client=new HttpClient(handler);
        int waits=0;
        await Assert.ThrowsAsync<HttpRequestException>(()=>GithubUpdate.GetOfficialResponseAsync(Official,client,
            (_,_)=> { waits++; return Task.CompletedTask; },CancellationToken.None));
        Assert.Equal(1,waits);
        Assert.Equal(3,handler.Calls);
    }
}
