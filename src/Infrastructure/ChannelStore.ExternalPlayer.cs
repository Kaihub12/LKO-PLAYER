using System.Diagnostics;

namespace Infrastructure;

public partial class ChannelStore
{
    // Revalidar a associação após os diálogos modais, antes de decifrar a mídia.
    public ProcessStartInfo ExternalPlayerStart(string executable, ChannelRow row)
        => ExternalPlayerCommand(executable, Url(row));

    internal static ProcessStartInfo ExternalPlayerCommand(string executable, string address)
    {
        if (string.IsNullOrWhiteSpace(address) || address.Any(char.IsControl) ||
            address != address.Trim() || address.Contains('"') || address.Contains('\\') ||
            !Uri.TryCreate(address, UriKind.Absolute, out var uri) ||
            uri.Scheme is not ("http" or "https") || uri.Host.Length == 0)
            throw new InvalidDataException("Endereço incompatível com o player externo.");

        if (!Path.IsPathFullyQualified(executable) ||
            !Path.GetExtension(executable).Equals(".exe", StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Selecione um executável local.");

        var path = Path.GetFullPath(executable);
        if (Path.GetFileName(path).ToLowerInvariant() is "cmd.exe" or "powershell.exe" or "pwsh.exe" or "wscript.exe" or "cscript.exe")
            throw new InvalidDataException("Selecione um reprodutor, não um interpretador de comandos.");
        if (OperatingSystem.IsWindows() &&
            (path.StartsWith(@"\\") || path.AsSpan(2).Contains(':') ||
             new DriveInfo(Path.GetPathRoot(path)!).DriveType is not (DriveType.Fixed or DriveType.Removable)))
            throw new InvalidDataException("Selecione um executável em unidade local.");

        // Verificar da raiz até o arquivo, sem seguir atalhos, links ou junções.
        var parents = new Stack<string>();
        for (var directory = Path.GetDirectoryName(path); directory != null; directory = Path.GetDirectoryName(directory))
            parents.Push(directory);
        foreach (var component in parents.Append(path))
            if (File.GetAttributes(component).HasFlag(FileAttributes.ReparsePoint))
                throw new InvalidDataException("O caminho contém um link ou junção.");
        if (!File.Exists(path)) throw new FileNotFoundException();

        var command = new ProcessStartInfo(path)
        {
            UseShellExecute = false,
            WorkingDirectory = Path.GetDirectoryName(path)!
        };
        command.Environment.Remove("LKO_TMDB_READ_TOKEN");
        command.ArgumentList.Add(address);
        return command;
    }
}
