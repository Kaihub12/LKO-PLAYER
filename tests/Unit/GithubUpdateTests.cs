using Infrastructure;
using Xunit;
public sealed class GithubUpdateTests
{
    [Fact]
    public void Seleciona_maior_release_completa_inclusive_pre_release()
    {
        var json="""
        [{"draft":false,"tag_name":"v0.25.0","assets":[]},
         {"draft":true,"tag_name":"v0.24.0","assets":[]},
         {"draft":false,"tag_name":"v0.23.0","assets":[
         {"browser_download_url":"https://github.com/Kaihub12/LKO-PLAYER/releases/download/v0.23.0/LKO-PLAYER-0.23.0-win-x64.zip"},
         {"browser_download_url":"https://github.com/Kaihub12/LKO-PLAYER/releases/download/v0.23.0/LKO-PLAYER-0.23.0-win-x64.zip.sha256"}]}]
        """;
        Assert.Equal(new Version(0,23,0),GithubUpdate.SelectRelease(json,new(0,22,0))?.Version);
        Assert.Null(GithubUpdate.SelectRelease(json,new(0,23,0)));
    }
    [Fact]
    public void Hash_respeita_cancelamento_durante_um_arquivo_sem_ler_o_restante()
    {
        using var cts = new CancellationTokenSource();
        using var input = new CancelAfterReadStream(new byte[150000], cts);
        Assert.Throws<OperationCanceledException>(() => GithubUpdate.PackageHash(input, cts.Token));
        Assert.True(input.Position > 0 && input.Position < input.Length);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(201001)]
    public void Hash_do_pacote_continua_sendo_o_sha256_integral(int tamanho)
    {
        byte[] data = new byte[tamanho];
        new Random(42).NextBytes(data);
        using var input = new MemoryStream(data);
        Assert.Equal(Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(data)),
            GithubUpdate.PackageHash(input, CancellationToken.None));
    }

    sealed class CancelAfterReadStream(byte[] bytes, CancellationTokenSource cts) : MemoryStream(bytes)
    {
        public override int Read(byte[] buffer, int offset, int count)
        {
            int n = base.Read(buffer, offset, count);
            cts.Cancel();
            return n;
        }
    }

    [Theory]
    [InlineData("../escape")]
    [InlineData("x/../../escape")]
    [InlineData("C:/escape")]
    [InlineData("x:stream")]
    [InlineData("x/../file")]
    public void Rejeita_caminhos_perigosos(string path) =>
        Assert.Throws<InvalidDataException>(()=>GithubUpdate.SafePath(Path.GetTempPath(),path));
}

public sealed class UpdateOriginTests
{
    [Fact]
    public void Exige_push_aprovado_e_digest_da_ci()
    {
        var sha = new string('a',40);
        var hash = new string('b',64);
        var run = new { head_sha=sha, head_branch="main", head_repository=new { full_name="Kaihub12/LKO-PLAYER" },
            path=".github/workflows/build.yml", status="completed", conclusion="success", @event="push" };
        bool Trusted(object value) => GithubUpdate.TrustedBuild(System.Text.Json.JsonSerializer.SerializeToElement(value),sha);
        Assert.True(Trusted(run));
        Assert.False(Trusted(run with { conclusion="failure" }));
        Assert.False(Trusted(run with { head_branch="other" }));
        Assert.False(Trusted(run with { @event="pull_request" }));
        var data = System.Text.Json.JsonSerializer.SerializeToElement(new { artifacts = new[]{new { name="iptv-"+sha, digest="sha256:"+hash }} });
        GithubUpdate.VerifyArtifact(data,sha,hash);
        Assert.Throws<InvalidDataException>(()=>GithubUpdate.VerifyArtifact(data,sha,new string('c',64)));
    }

    [Fact]
    public void Ativacao_preserva_rollback_e_impede_downgrade_silencioso()
    {
        var dir = Directory.CreateTempSubdirectory();
        try
        {
            var a = "0.23.0-"+new string('a',40);
            var b = "0.24.0-"+new string('b',40);
            var first = new string('1',64);
            var second = new string('2',64);
            var state = Path.Combine(dir.FullName,"install-state.json");
            GithubUpdate.SaveActivation(dir.FullName,a,first);
            GithubUpdate.SaveActivation(dir.FullName,b,second);
            GithubUpdate.SaveActivation(dir.FullName,b,second);
            Assert.Throws<InvalidDataException>(()=>GithubUpdate.SaveActivation(dir.FullName,a,first));
            Assert.Throws<InvalidDataException>(()=>GithubUpdate.SaveActivation(dir.FullName,b,first));
            using var json = System.Text.Json.JsonDocument.Parse(File.ReadAllText(state));
            Assert.Equal(b,json.RootElement.GetProperty("current").GetString());
            Assert.Equal(a,json.RootElement.GetProperty("previous").GetString());
            Assert.Equal(first,json.RootElement.GetProperty("previousManifestSha256").GetString());
            Assert.False(PerformanceSettings.Load(dir.FullName).CheckForUpdates);
            PerformanceSettings.Save(dir.FullName,new(false,CheckForUpdates:true));
            Assert.True(PerformanceSettings.Load(dir.FullName).CheckForUpdates);
        }
        finally { dir.Delete(true); }
    }
}
