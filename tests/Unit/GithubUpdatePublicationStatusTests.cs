using System.Text.Json;
using Infrastructure;
using Xunit;

public sealed class GithubUpdatePublicationStatusTests
{
    static object Release(string version, bool draft=false, string zipState="uploaded", int zipSize=512, bool checksum=true, bool exactUrl=true)
    {
        string path=$"https://github.com/Kaihub12/LKO-PLAYER/releases/download/v{version}/LKO-PLAYER-{version}-win-x64.zip";
        var assets=new List<object>
        {
            new { browser_download_url=exactUrl ? path : path+".other", state=zipState, size=zipSize }
        };
        if(checksum) assets.Add(new { browser_download_url=path+".sha256", state="uploaded", size=64 });
        return new { draft, tag_name="v"+version, assets };
    }

    [Fact]
    public void Informa_o_ultimo_pacote_e_tambem_a_release_que_ainda_nao_tem_zip_completo()
    {
        var status=GithubUpdate.InspectReleases(JsonSerializer.Serialize(new[]
        {
            Release("0.42.0",draft:true),Release("0.39.0"),Release("0.40.0",checksum:false)
        }));
        Assert.Equal(new Version(0,39,0),status.LatestPackage?.Version);
        Assert.Equal(new Version(0,40,0),status.IncompleteRelease);
        Assert.Same(status.LatestPackage,status.UpdateFor(new Version(0,38,0)));
        Assert.Null(status.UpdateFor(new Version(0,39,0)));
        Assert.Null(status.UpdateFor(new Version(0,41,0)));
    }

    [Theory]
    [InlineData("starter",512,true)]
    [InlineData("uploaded",0,true)]
    [InlineData("uploaded",512,false)]
    public void Nao_trata_asset_pendente_vazio_ou_de_outro_endereco_como_disponivel(
        string state,int size,bool exactUrl)
    {
        var status=GithubUpdate.InspectReleases(JsonSerializer.Serialize(new[]
        {
            Release("0.42.0",zipState:state,zipSize:size,exactUrl:exactUrl)
        }));
        Assert.Null(status.LatestPackage);
        Assert.Equal(new Version(0,42,0),status.IncompleteRelease);
        Assert.Null(status.UpdateFor(new Version(0,41,0)));
    }

    [Fact]
    public void Nao_notifica_release_antiga_incompleta_quando_ha_pacote_mais_recente()
    {
        var status=GithubUpdate.InspectReleases(JsonSerializer.Serialize(new[]
        {
            Release("0.38.0",checksum:false),Release("0.40.0"),Release("0.39.0",checksum:false)
        }));
        Assert.Null(status.IncompleteRelease);
        Assert.Equal(new Version(0,40,0),status.LatestPackage?.Version);
    }

    [Fact]
    public void Sem_publicacoes_nao_faz_inferencia_sobre_o_codigo()
    {
        var status=GithubUpdate.InspectReleases("[]");
        Assert.Null(status.LatestPackage);
        Assert.Null(status.IncompleteRelease);
        Assert.Null(status.UpdateFor(new Version(0,39,0)));
    }
}
