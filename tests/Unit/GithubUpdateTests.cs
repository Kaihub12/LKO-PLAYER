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
    [Theory]
    [InlineData("../escape")]
    [InlineData("x/../../escape")]
    [InlineData("C:/escape")]
    [InlineData("x:stream")]
    [InlineData("x/../file")]
    public void Rejeita_caminhos_perigosos(string path) =>
        Assert.Throws<InvalidDataException>(()=>GithubUpdate.SafePath(Path.GetTempPath(),path));
}
