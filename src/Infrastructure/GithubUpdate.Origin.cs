using System.Security.Cryptography;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Infrastructure;

public sealed record PreparedUpdate(string Key, string ManifestHash, string Executable);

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

    static void RejectLinkedEntries(string folder)
    {
        foreach (var path in Directory.EnumerateFileSystemEntries(folder, "*", SearchOption.AllDirectories))
            RejectLink(path);
    }

    static string ManifestDigest(string folder) =>
        Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(Path.Combine(folder, "package-manifest.json"))));

    // Chamado apenas após a nova janela responder. Se ela falhar, o estado e o atalho ficam intactos.
    public static bool Activate(PreparedUpdate update)
    {
        var folder = Path.GetDirectoryName(update.Executable)!;
        RejectLink(InstallRoot);
        RejectLink(Path.Combine(InstallRoot,"versions"));
        RejectLink(folder);
        if (update.Executable != Path.Combine(InstallRoot, "versions", update.Key, "Desktop.App.exe") ||
            ManifestDigest(folder) != update.ManifestHash) throw new InvalidDataException();
        SaveActivation(InstallRoot, update.Key, update.ManifestHash);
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

    internal static void SaveActivation(string root, string key, string digest)
    {
        const string pattern = @"\A[0-9]+\.[0-9]+\.[0-9]+-[a-fA-F0-9]{40}\z";
        if (!Regex.IsMatch(key,pattern) || digest.Length != 64 || !digest.All(Uri.IsHexDigit)) throw new InvalidDataException();
        var state = Path.Combine(root, "install-state.json");
        string previous = "", previousManifestSha256 = "";
        if (File.Exists(state))
        {
            RejectLink(state);
            if (new FileInfo(state).Length > 16384) throw new InvalidDataException();
            using var old = JsonDocument.Parse(File.ReadAllText(state));
            previous = old.RootElement.GetProperty("current").GetString() ?? "";
            if (!Regex.IsMatch(previous,pattern)) throw new InvalidDataException();
            if (old.RootElement.TryGetProperty("currentManifestSha256", out var pin))
                previousManifestSha256 = pin.GetString() ?? "";
            if (previousManifestSha256.Length != 0 && (previousManifestSha256.Length != 64 || !previousManifestSha256.All(Uri.IsHexDigit)))
                throw new InvalidDataException();
            if (previous == key)
            {
                if (previousManifestSha256.Length != 0 && !digest.Equals(previousManifestSha256,StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException();
                return;
            }
            if (Version.Parse(previous.Split('-')[0]) >= Version.Parse(key.Split('-')[0])) throw new InvalidDataException();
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
