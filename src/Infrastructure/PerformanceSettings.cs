using System.Text.Json;
using Core.Domain;

namespace Infrastructure;

// Preferência local sem URLs, contas ou histórico. A substituição ocorre no mesmo diretório.
public static class PerformanceSettings
{
    public static PerformanceMode Load(string folder)
    {
        try
        {
            var path = Path.Combine(folder, "performance.json");
            if (!File.Exists(path) || new FileInfo(path).Length > 4096) return new(false);
            return (JsonSerializer.Deserialize<PerformanceMode>(File.ReadAllText(path)) ?? new(false)).Normalized();
        }
        catch (IOException) { return new(false); }
        catch (UnauthorizedAccessException) { return new(false); }
        catch (JsonException) { return new(false); }
    }
    public static void Save(string folder, PerformanceMode mode)
    {
        Directory.CreateDirectory(folder);
        var path = Path.Combine(folder, "performance.json");
        var temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            // Apenas a escolha persistente; valores derivados são calculados novamente.
            File.WriteAllText(temp, JsonSerializer.Serialize(new { mode.Economy, NetworkBufferMs = mode.Playback.NetworkBufferMs, mode.SoftwareDecoding, mode.AutomaticArtwork, mode.AllowHttpArtwork, mode.AutoNextEpisode, mode.CheckForUpdates }));
            File.Move(temp, path, overwrite: true);
        }
        finally
        {
            try { File.Delete(temp); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
    }
}
