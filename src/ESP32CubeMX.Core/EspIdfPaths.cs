namespace ESP32CubeMX.Core;

/// <summary>Shared, bounded directory layout used by EIM and existing-SDK discovery.</summary>
internal static class EspIdfPaths
{
    public static string DefaultBasePath => Path.Combine(AppContext.BaseDirectory,"sdks","esp-idf");
    public static string ToolsDirectory(string basePath) => Path.Combine(basePath,"tools");
    public static string VersionPath(string basePath,string version) => Path.Combine(basePath,version,"esp-idf");
    public static bool IsSdkDirectory(string path) => File.Exists(Path.Combine(path,"tools","idf.py"));

    public static IEnumerable<string> Candidates(string root)
    {
        // A selected root may itself be the SDK, or a historical EIM installation root.
        yield return root;
        foreach(string container in new[]{Path.Combine(root,"frameworks"),root})
        foreach(string directory in SafeDirectories(container))
        {
            yield return directory;
            yield return Path.Combine(directory,"esp-idf");
        }
        yield return Path.Combine(root,"esp-idf");
    }

    public static IEnumerable<string> SafeDirectories(string root)
    {
        try { return Directory.EnumerateDirectories(root).ToArray(); }
        catch (IOException) { return []; }
        catch (UnauthorizedAccessException) { return []; }
    }

    public static string? Normalize(string? path)
    {
        if(string.IsNullOrWhiteSpace(path))return null;
        try { return Path.TrimEndingDirectorySeparator(Path.GetFullPath(path)); }
        catch (ArgumentException) { return null; }
        catch (NotSupportedException) { return null; }
    }
}
