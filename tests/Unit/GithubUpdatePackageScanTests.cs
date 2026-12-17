using System.Security.Cryptography;
using System.Text.Json;
using Infrastructure;
using Xunit;

public sealed class GithubUpdatePackageScanTests
{
    [Fact]
    public void Leitura_da_arvore_respeita_cancelamento_entre_arquivos()
    {
        var temp=Directory.CreateTempSubdirectory();
        try
        {
            File.WriteAllText(Path.Combine(temp.FullName,"primeiro.bin"),"A");
            File.WriteAllText(Path.Combine(temp.FullName,"segundo.bin"),"B");
            using var cts=new CancellationTokenSource();
            using var paths=GithubUpdate.EnumerateUnlinkedFiles(temp.FullName,cts.Token).GetEnumerator();
            Assert.True(paths.MoveNext());
            cts.Cancel();
            Assert.Throws<OperationCanceledException>(()=>paths.MoveNext());
        }
        finally { temp.Delete(true); }
    }

    [Fact]
    public void Verificacao_cancelada_antes_do_inicio_nao_toca_no_pacote()
    {
        string absent=Path.Combine(Path.GetTempPath(),Guid.NewGuid().ToString("N"));
        Assert.Throws<OperationCanceledException>(()=>
            GithubUpdate.VerifyPackage(absent,new Version(1,0,0),new CancellationToken(true)));
    }

    [Fact]
    public void Checa_pacote_aninhado_e_rejeita_arquivo_nao_listado()
    {
        var temp=Directory.CreateTempSubdirectory();
        try
        {
            string folder=temp.FullName;
            string commit=new('a',40);
            var files=new[]{"Desktop.App.exe","resources/capa.txt"}.Select(relative=>
            {
                string path=Path.Combine(folder,relative);
                Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                byte[] bytes=[10,20,30];
                File.WriteAllBytes(path,bytes);
                return new { path=relative,sha256=Convert.ToHexString(SHA256.HashData(bytes)) };
            }).ToArray();
            File.WriteAllText(Path.Combine(folder,"package-manifest.json"),
                JsonSerializer.Serialize(new { version="1.0.0",commit,files }));
            Assert.Equal("1.0.0-"+commit,GithubUpdate.VerifyPackage(folder,new Version(1,0,0)));
            File.WriteAllText(Path.Combine(folder,"resources","nao-listado.txt"),"extra");
            Assert.Throws<InvalidDataException>(()=>GithubUpdate.VerifyPackage(folder,new Version(1,0,0)));
        }
        finally { temp.Delete(true); }
    }
}
