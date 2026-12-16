using System.Text;
using Core.Domain;
using Infrastructure;
using Xunit;

public sealed class ExternalPlayerTests
{
    sealed class Protector : ISecretProtector
    {
        public byte[] Protect(string value) => Encoding.UTF8.GetBytes(value);
        public string Unprotect(byte[] value) => Encoding.UTF8.GetString(value);
    }

    [Fact]
    public void Gera_um_argumento_sem_shell_e_recusa_selecao_substituida()
    {
        var dir = Directory.CreateTempSubdirectory();
        try
        {
            var path = Path.Combine(dir.FullName, "Player local.EXE");
            File.WriteAllBytes(path, []);
            const string source = "https://example.test/live/A%2FB?q=um%20dois&x=1&y=%25";
            var store = new ChannelStore(Path.Combine(dir.FullName, "catalog.db"), new Protector());
            store.Replace([new Channel("a", "Canal", "TV", source)]);
            var row = Assert.Single(store.Search("", "", false, 2));
            var start = store.ExternalPlayerStart(path, row);
            Assert.False(start.UseShellExecute);
            Assert.Equal(path, start.FileName);
            Assert.Equal(dir.FullName, start.WorkingDirectory);
            Assert.Empty(start.Arguments);
            Assert.Equal(source, Assert.Single(start.ArgumentList));
            Assert.False(start.Environment.ContainsKey("LKO_TMDB_READ_TOKEN"));
            store.Replace([new Channel("a", "Substituto", "TV", "https://example.test/live/2")]);
            Assert.Throws<InvalidOperationException>(() => store.ExternalPlayerStart(path, row));
            Assert.Throws<InvalidOperationException>(() => store.Url(row));
            store.Replace([new Channel("b", "Outro", "TV", "https://example.test/live/2")]);
            Assert.Throws<InvalidOperationException>(() => store.ExternalPlayerStart(path, row));
        }
        finally { dir.Delete(true); }
    }

    [Theory]
    [InlineData("file:///local.mp4")]
    [InlineData("rtsp://example.test/1")]
    [InlineData("https://example.test/1\r\n--option")]
    [InlineData("https://example.test/1\" --option")]
    [InlineData("--option")]
    public void Recusa_protocolos_e_argumentos_invalidos(string address)
        => Assert.Throws<InvalidDataException>(() =>
            ChannelStore.ExternalPlayerCommand(Path.GetFullPath("player.exe"), address));

    [Theory]
    [InlineData("player.exe")]
    [InlineData(@"\\servidor\pasta\player.exe")]
    [InlineData(@"\\?\C:\player.exe")]
    public void Recusa_executavel_relativo_rede_e_dispositivo(string path)
        => Assert.Throws<InvalidDataException>(() =>
            ChannelStore.ExternalPlayerCommand(path, "https://example.test/live/1"));

    [Theory]
    [InlineData("player.cmd")]
    [InlineData("cmd.exe")]
    [InlineData("PowerShell.EXE")]
    public void Recusa_arquivo_ou_interpretador_de_comandos(string name)
        => Assert.Throws<InvalidDataException>(() =>
            ChannelStore.ExternalPlayerCommand(Path.GetFullPath(name), "http://example.test/live/1"));
}
