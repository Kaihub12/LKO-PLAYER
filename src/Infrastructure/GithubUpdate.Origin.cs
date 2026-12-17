using System.Security.Cryptography;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Infrastructure;

public sealed record PreparedUpdate(string Key, string ManifestHash, string Executable)
{
    internal string? RollbackFrom { get; init; }
}

public static partial class GithubUpdate
{
    const string Api = "https://api.github.com/repos/" + Repo + "/";
    static string InstallRoot => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "LKO Player");

    static async Task<JsonElement> Metadata(string path, CancellationToken ct)
    {
        using var response = await Get(new Uri(Api + path), ct);
        using var json = JsonDocument.Parse(await ReadSmall(response, 2 * 1024 * 1024, ct));
        return json.RootElement.Clone();
    }

    // Um checksum trocado junto com o ZIP não basta. Consultar o artefato original
    // e o workflow pelo SHA da tag em uma API independente dos assets da release.
    static async Task<string> VerifyOriginAsync(Version version, string hash, CancellationToken ct)
    {
        var tag = await Metadata("git/ref/tags/v" + version, ct);
        var target = tag.GetProperty("object");
        var sha = target.GetProperty("sha").GetString() ?? "";
        if (target.GetProperty("type").GetString() != "commit" || !Regex.IsMatch(sha, @"\A[0-9a-f]{40}\z") ||
            hash.Length != 64 || !hash.All(Uri.IsHexDigit)) throw new InvalidDataException();
        var runs = await Metadata($"actions/workflows/build.yml/runs?event=push&head_sha={sha}&per_page=5", ct);
        var run = runs.GetProperty("workflow_runs").EnumerateArray().First(r => TrustedBuild(r, sha));
        var artifacts = await Metadata($"actions/runs/{run.GetProperty("id").GetInt64()}/artifacts", ct);
        VerifyArtifact(artifacts, sha, hash);
        return sha;
    }

    internal static bool TrustedBuild(JsonElement run, string sha) =>
        run.GetProperty("event").GetString() == "push" && run.GetProperty("head_branch").GetString() == "main" &&
        run.GetProperty("head_sha").GetString() == sha && run.GetProperty("path").GetString() == ".github/workflows/build.yml" &&
        run.GetProperty("head_repository").GetProperty("full_name").GetString() == Repo &&
        run.GetProperty("status").GetString() == "completed" && run.GetProperty("conclusion").GetString() == "success";

    internal static void VerifyArtifact(JsonElement artifacts, string commit, string hash)
    {
        var artifact = artifacts.GetProperty("artifacts").EnumerateArray()
            .Single(a => a.GetProperty("name").GetString() == "iptv-" + commit);
        if (!string.Equals(artifact.GetProperty("digest").GetString(), "sha256:" + hash, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("O ZIP não corresponde ao build aprovado.");
    }

    static void RejectLink(string path)
    {
        if ((File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0) throw new InvalidDataException();
    }

    internal static IEnumerable<string> EnumerateUnlinkedFiles(string folder,CancellationToken ct)
    {
        var directories=new Stack<string>();
        directories.Push(folder);
        while(directories.TryPop(out var directory))
        {
            ct.ThrowIfCancellationRequested();
            RejectLink(directory);
            foreach(var path in Directory.EnumerateFileSystemEntries(directory))
            {
                ct.ThrowIfCancellationRequested();
                var attributes=File.GetAttributes(path);
                if((attributes&FileAttributes.ReparsePoint)!=0) throw new InvalidDataException();
                if((attributes&FileAttributes.Directory)!=0) directories.Push(path);
                else yield return path;
            }
        }
    }

    static string ManifestDigest(string folder) =>
        Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(Path.Combine(folder, "package-manifest.json"))));

    const string KeyPattern = @"\A[0-9]+\.[0-9]+\.[0-9]+-[a-fA-F0-9]{40}\z";

    // O retorno é local e explícito. Estados antigos sem hash fixado ficam a cargo
    // do instalador manual. Uma cópia portátil não pode trocar a instalação ativa.
    public static PreparedUpdate? PreviousInstallation()
    {
        try { return PreviousInstallation(InstallRoot, Environment.ProcessPath ?? ""); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or
            InvalidDataException or InvalidOperationException or KeyNotFoundException) { return null; }
    }

    internal static PreparedUpdate? PreviousInstallation(string root, string running)
    {
        var state = Path.Combine(root, "install-state.json");
        var versions = Path.Combine(root, "versions");
        if (!File.Exists(state)) return null;
        RejectLink(root);
        RejectLink(versions);
        RejectLink(state);
        if (new FileInfo(state).Length > 16384) return null;
        using var json = JsonDocument.Parse(File.ReadAllText(state));
        var current = json.RootElement.GetProperty("current").GetString() ?? "";
        var previous = json.RootElement.GetProperty("previous").GetString() ?? "";
        if (previous == current || !Regex.IsMatch(current,KeyPattern) || !Regex.IsMatch(previous,KeyPattern) ||
            !string.Equals(running,Path.Combine(versions,current,"Desktop.App.exe"),StringComparison.OrdinalIgnoreCase) ||
            !json.RootElement.TryGetProperty("previousManifestSha256",out var pin)) return null;
        var digest = pin.GetString() ?? "";
        var target = Path.Combine(versions,previous);
        if (digest.Length != 64 || !digest.All(Uri.IsHexDigit) || !File.Exists(Path.Combine(target,"Desktop.App.exe"))) return null;
        RejectLink(target);
        return new(previous,digest,Path.Combine(target,"Desktop.App.exe")) { RollbackFrom = current };
    }

    // Mantém somente a versão em uso e a anterior. Só age quando executado pela instalação ativa.
    public static void PruneOldVersions()
    {
        try { PruneOldVersions(InstallRoot, Environment.ProcessPath ?? ""); }
        catch (Exception) { /* limpeza não é essencial */ }
    }

    internal static void PruneOldVersions(string root, string running)
    {
        var state = Path.Combine(root, "install-state.json");
        var versions = Path.Combine(root, "versions");
        if (!File.Exists(state)) return;
        RejectLink(root);
        RejectLink(versions);
        RejectLink(state);
        if (new FileInfo(state).Length > 16384) return;
        using var json = JsonDocument.Parse(File.ReadAllText(state));
        var current = json.RootElement.GetProperty("current").GetString() ?? "";
        var previous = json.RootElement.GetProperty("previous").GetString() ?? "";
        if (!Regex.IsMatch(current,KeyPattern) ||
            !string.Equals(running,Path.Combine(versions,current,"Desktop.App.exe"),StringComparison.OrdinalIgnoreCase)) return;
        foreach (var folder in Directory.GetDirectories(versions))
        {
            var key = Path.GetFileName(folder);
            if (!Regex.IsMatch(key,KeyPattern) || key.Equals(current,StringComparison.OrdinalIgnoreCase) ||
                key.Equals(previous,StringComparison.OrdinalIgnoreCase)) continue;
            try
            {
                foreach (var _ in EnumerateUnlinkedFiles(folder, CancellationToken.None)) { }
                Directory.Delete(folder, true);
            }
            catch (Exception) { /* pasta em uso ou redirecionada permanece */ }
        }
    }

    public static PreparedUpdate PrepareRollback(PreparedUpdate update, CancellationToken ct)
    {
        if (update != PreviousInstallation()) throw new InvalidDataException();
        VerifyRollbackPackage(update,ct);
        return update;
    }

    internal static void VerifyRollbackPackage(PreparedUpdate update, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var folder = Path.GetDirectoryName(update.Executable)!;
        var version = Version.Parse(update.Key.Split('-')[0]);
        if (VerifyPackage(folder,version,ct) != update.Key ||
            !ManifestDigest(folder).Equals(update.ManifestHash,StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Pacote anterior alterado.");
    }

    // Chamado apenas após a nova janela responder. Se ela falhar, o estado e o atalho ficam intactos.
    public static bool Activate(PreparedUpdate update)
    {
        var folder = Path.GetDirectoryName(update.Executable)!;
        RejectLink(InstallRoot);
        RejectLink(Path.Combine(InstallRoot,"versions"));
        RejectLink(folder);
        if (update.Executable != Path.Combine(InstallRoot, "versions", update.Key, "Desktop.App.exe") ||
            !ManifestDigest(folder).Equals(update.ManifestHash,StringComparison.OrdinalIgnoreCase)) throw new InvalidDataException();
        SaveActivation(InstallRoot, update.Key, update.ManifestHash, update.RollbackFrom);
        if (!OperatingSystem.IsWindows()) return false;
        try
        {
            dynamic shell = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell")!)!;
            dynamic shortcut = shell.CreateShortcut(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory),"LKO PLAYER.lnk"));
            shortcut.TargetPath = update.Executable;
            shortcut.WorkingDirectory = folder;
            shortcut.Save();
            return true;
        }
        catch (Exception) { return false; }
    }

    internal static void SaveActivation(string root, string key, string digest, string? rollbackFrom = null)
    {
        if (!Regex.IsMatch(key,KeyPattern) || digest.Length != 64 || !digest.All(Uri.IsHexDigit)) throw new InvalidDataException();
        var state = Path.Combine(root, "install-state.json");
        string previous = "", previousManifestSha256 = "";
        if (rollbackFrom is not null && !File.Exists(state)) throw new InvalidDataException();
        if (File.Exists(state))
        {
            RejectLink(state);
            if (new FileInfo(state).Length > 16384) throw new InvalidDataException();
            using var old = JsonDocument.Parse(File.ReadAllText(state));
            previous = old.RootElement.GetProperty("current").GetString() ?? "";
            if (!Regex.IsMatch(previous,KeyPattern)) throw new InvalidDataException();
            if (old.RootElement.TryGetProperty("currentManifestSha256", out var pin))
                previousManifestSha256 = pin.GetString() ?? "";
            if (previousManifestSha256.Length != 0 && (previousManifestSha256.Length != 64 || !previousManifestSha256.All(Uri.IsHexDigit)))
                throw new InvalidDataException();
            if (rollbackFrom is not null && (previous != rollbackFrom || old.RootElement.GetProperty("previous").GetString() != key ||
                !digest.Equals(old.RootElement.GetProperty("previousManifestSha256").GetString(),StringComparison.OrdinalIgnoreCase)))
                throw new InvalidDataException("Instalação modificada durante o retorno.");
            if (previous == key)
            {
                if (previousManifestSha256.Length != 0 && !digest.Equals(previousManifestSha256,StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException();
                return;
            }
            if (rollbackFrom is null && Version.Parse(previous.Split('-')[0]) >= Version.Parse(key.Split('-')[0])) throw new InvalidDataException();
        }
        var temp = state + "." + Guid.NewGuid().ToString("N");
        try
        {
            File.WriteAllText(temp, JsonSerializer.Serialize(new { current = key, previous, currentManifestSha256 = digest, previousManifestSha256 }));
            File.Move(temp, state, true);
        }
        finally { try { File.Delete(temp); } catch (IOException) { } }
    }
}
