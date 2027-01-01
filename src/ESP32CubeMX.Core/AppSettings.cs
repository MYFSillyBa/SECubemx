using System.Text.Json;

namespace ESP32CubeMX.Core;

public static class AppSettings
{
    private sealed class Data
    {
        public List<string> InstalledIdfPaths { get; set; } = [];
    }

    private static string FilePath => ProductIdentity.SettingsFile;

    public static IReadOnlyList<string> InstalledIdfPaths
    {
        get
        {
            try
            {
                if (!File.Exists(FilePath)) return [];
                var shuju = JsonSerializer.Deserialize<Data>(File.ReadAllText(FilePath), ProjectStore.Json) ?? new Data();
                return shuju.InstalledIdfPaths.Where(path => !string.IsNullOrWhiteSpace(path)).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
            }
            catch (IOException) { return []; }
            catch (UnauthorizedAccessException) { return []; }
            catch (JsonException) { return []; }
        }
    }

    public static void RememberInstalledIdf(string path)
    {
        if (string.IsNullOrWhiteSpace(path)) return;
        string wanzhengLujing = Path.GetFullPath(path);
        Data shuju;
        try
        {
            shuju = File.Exists(FilePath)
                ? JsonSerializer.Deserialize<Data>(File.ReadAllText(FilePath), ProjectStore.Json) ?? new Data()
                : new Data();
        }
        catch (IOException) { shuju = new Data(); }
        catch (JsonException) { shuju = new Data(); }
        if (shuju.InstalledIdfPaths.Contains(wanzhengLujing, StringComparer.OrdinalIgnoreCase)) return;
        shuju.InstalledIdfPaths.Add(wanzhengLujing);
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
            ProjectStore.WriteAtomically(FilePath, JsonSerializer.Serialize(shuju, ProjectStore.Json));
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }
}
