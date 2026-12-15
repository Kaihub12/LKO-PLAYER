using System.Net;
using System.Net.Http.Headers;
using System.Text;
using Core.Domain;
using Infrastructure;
using Microsoft.Data.Sqlite;
using Xunit;

public sealed class EpgSyncTests : IDisposable
{
    sealed class Protector : ISecretProtector
    {
        public byte[] Protect(string text) => Encoding.UTF8.GetBytes(text).Select(b => (byte)(b ^ 0xA5)).ToArray();
        public string Unprotect(byte[] bytes) => Encoding.UTF8.GetString(bytes.Select(b => (byte)(b ^ 0xA5)).ToArray());
    }
    sealed class Transport(Func<HttpRequestMessage, HttpResponseMessage> send) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token) =>
            Task.FromResult(send(request));
    }
    readonly DirectoryInfo _folder = Directory.CreateTempSubdirectory();
    CatalogLibrary Library => new(_folder.FullName, new Protector());
    const string Source = "https://example.test/guide?token=example-only";
    static readonly DateTimeOffset Now = new(2026,12,15,15,30,0,TimeSpan.Zero);
    static EpgGuide Guide()
    {
        using var bytes = new MemoryStream(Encoding.UTF8.GetBytes("""
            <tv><channel id="a"/><programme channel="a" start="20261215150000" stop="20261215160000"><title>Programa</title></programme></tv>
            """));
        return XmlTvParser.Parse(bytes);
    }
    static EpgValidators Validators => new(Source, "\"v1\"", Now.AddHours(-1));
    public void Dispose() => _folder.Delete(true);

    [Fact]
    public async Task Envia_validadores_e_aceita_304_apenas_para_recurso_exato()
    {
        using var http = new HttpClient(new Transport(request =>
        {
            Assert.Equal("\"v1\"", Assert.Single(request.Headers.IfNoneMatch).ToString());
            Assert.Equal(Validators.LastModified, request.Headers.IfModifiedSince);
            return new(HttpStatusCode.NotModified);
        }));
        Assert.Null((await EpgSourceLoader.FetchAsync(Source, Validators, http)).Guide);
        using var noConditional = new HttpClient(new Transport(request =>
        {
            Assert.Empty(request.Headers.IfNoneMatch);
            Assert.Null(request.Headers.IfModifiedSince);
            return new(HttpStatusCode.NotModified);
        }));
        await Assert.ThrowsAsync<FormatException>(() =>
            EpgSourceLoader.FetchAsync("https://example.test/other", Validators, noConditional));
    }

    [Fact]
    public async Task Redirecionamento_nao_envia_validadores_de_outro_recurso()
    {
        using var http = new HttpClient(new Transport(request =>
        {
            if (request.RequestUri!.AbsoluteUri == Source)
            {
                Assert.Single(request.Headers.IfNoneMatch);
                return new(HttpStatusCode.Redirect) { Headers = { Location = new Uri("https://other.example.test/guide") } };
            }
            Assert.Empty(request.Headers.IfNoneMatch);
            Assert.Null(request.Headers.IfModifiedSince);
            return new(HttpStatusCode.NotModified);
        }));
        await Assert.ThrowsAsync<FormatException>(() => EpgSourceLoader.FetchAsync(Source, Validators, http));
    }

    [Fact]
    public void Fonte_protegida_reabre_isolada_e_respeita_intervalo()
    {
        var store = Library.Open(1);
        store.ReplaceRemoteEpg(new(Guide(), Validators), Source, true, Now);
        var saved = Assert.IsType<EpgSavedSource>(Library.Open(1).ReadEpgSource());
        Assert.Equal(Source, saved.Subscription.Source);
        Assert.Equal("\"v1\"", saved.Subscription.Validators.ETag);
        Assert.False(saved.IsDue(Now.AddHours(7)));
        Assert.True(saved.IsDue(Now.AddHours(8)));
        Assert.Null(Library.Open(2).ReadEpgSource());
        using var db = new SqliteConnection(new SqliteConnectionStringBuilder
            { DataSource = Path.Combine(_folder.FullName, "catalogo.db"), Pooling = false }.ToString());
        db.Open();
        using var command = db.CreateCommand();
        command.CommandText = "SELECT payload FROM epg_source";
        var payload = Assert.IsType<byte[]>(command.ExecuteScalar());
        Assert.DoesNotContain("example-only", Encoding.UTF8.GetString(payload));
        store.ForgetEpgSource();
        Assert.Null(store.ReadEpgSource());
        Assert.Single(store.LookupEpg("a", "", Now).Schedule.Current);
    }

    [Fact]
    public void Resposta_304_preserva_programas_e_atualiza_prazo_e_expurgo()
    {
        var store = Library.Open(1);
        store.ReplaceRemoteEpg(new(Guide(), Validators), Source, true, Now);
        var saved = store.ReadEpgSource()!;
        store.ConfirmEpgUnchanged(saved, Validators, Now.AddHours(8));
        Assert.Equal(Now.AddHours(8), store.ReadEpgSource()!.CheckedAt);
        Assert.Single(store.LookupEpg("a", "", Now).Schedule.Current);
        Assert.Equal(1, store.PruneEpg(Now.AddDays(2)));
        Assert.Empty(store.LookupEpg("a", "", Now).Schedule.Current);
    }

    [Fact]
    public void Importacao_manual_remove_fonte_e_rejeita_resposta_atrasada()
    {
        var store = Library.Open(1);
        store.ReplaceRemoteEpg(new(Guide(), Validators), Source, true, Now);
        var old = store.ReadEpgSource()!;
        store.ReplaceEpg(Guide(), Now);
        Assert.Null(store.ReadEpgSource());
        Assert.Throws<InvalidOperationException>(() => store.ConfirmEpgUnchanged(old, Validators, Now));
        Assert.Throws<InvalidOperationException>(() =>
            store.ReplaceRemoteEpg(new(Guide(), Validators), Source, true, Now, expectedRevision: old.Revision));
        Assert.Single(store.LookupEpg("a", "", Now).Schedule.Current);
    }
}
