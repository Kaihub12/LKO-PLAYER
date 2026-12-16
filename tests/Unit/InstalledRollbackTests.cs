using System.Security.Cryptography;
using System.Text.Json;
using Infrastructure;
using Xunit;

public sealed class InstalledRollbackTests : IDisposable
{
    readonly DirectoryInfo root = Directory.CreateTempSubdirectory();
    readonly string oldKey = "0.24.0-" + new string('a', 40);
    readonly string newKey = "0.25.0-" + new string('b', 40);
    string Executable(string key) => Path.Combine(root.FullName,"versions",key,"Desktop.App.exe");
    string State => Path.Combine(root.FullName,"install-state.json");

    string Package(string key, string content)
    {
        var exe = Executable(key);
        var folder = Directory.CreateDirectory(Path.GetDirectoryName(exe)!);
        File.WriteAllText(exe,content);
        string Hash(string file) => Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(file)));
        var parts = key.Split('-');
        var manifest = Path.Combine(folder.FullName,"package-manifest.json");
        File.WriteAllText(manifest,JsonSerializer.Serialize(new {
            version=parts[0], commit=parts[1], files=new[] { new { path="Desktop.App.exe", sha256=Hash(exe) } }
        }));
        return Hash(manifest);
    }

    public InstalledRollbackTests()
    {
        GithubUpdate.SaveActivation(root.FullName,oldKey,Package(oldKey,"fixture 1"));
        GithubUpdate.SaveActivation(root.FullName,newKey,Package(newKey,"fixture 2"));
    }

    PreparedUpdate Previous() => Assert.IsType<PreparedUpdate>(GithubUpdate.PreviousInstallation(root.FullName,Executable(newKey)));

    [Fact]
    public void Retorno_validado_preserva_estado_ate_ativacao_e_rejeita_confirmacao_obsoleta()
    {
        var before = File.ReadAllText(State);
        var candidate = Previous();
        Assert.Null(GithubUpdate.PreviousInstallation(root.FullName,Executable(oldKey)));
        Assert.Throws<OperationCanceledException>(() => GithubUpdate.VerifyRollbackPackage(candidate,new(true)));
        GithubUpdate.VerifyRollbackPackage(candidate,default);
        Assert.Equal(before, File.ReadAllText(State));
        void Activate() => GithubUpdate.SaveActivation(root.FullName,candidate.Key,candidate.ManifestHash,candidate.RollbackFrom);
        Activate();
        var next = GithubUpdate.PreviousInstallation(root.FullName,Executable(oldKey));
        Assert.Equal(newKey,next?.Key);
        Assert.Throws<InvalidDataException>(Activate);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Rejeita_adulteracao_mesmo_com_manifesto_recalculado(bool recalculate)
    {
        var before = File.ReadAllText(State);
        if (recalculate) Package(oldKey,"alterado");
        else File.WriteAllText(Executable(oldKey),"alterado");
        Assert.Throws<InvalidDataException>(() => GithubUpdate.VerifyRollbackPackage(Previous(),default));
        Assert.Equal(before,File.ReadAllText(State));
    }

    [Fact]
    public void Estado_legado_sem_hash_ou_com_caminho_invalido_nao_oferece_retorno()
    {
        File.WriteAllText(State,JsonSerializer.Serialize(new { current=newKey, previous=oldKey }));
        Assert.Null(GithubUpdate.PreviousInstallation(root.FullName,Executable(newKey)));
        File.WriteAllText(State,JsonSerializer.Serialize(new { current=newKey, previous="../"+oldKey, previousManifestSha256=new string('a',64) }));
        Assert.Null(GithubUpdate.PreviousInstallation(root.FullName,Executable(newKey)));
    }

    public void Dispose() => root.Delete(true);
}
