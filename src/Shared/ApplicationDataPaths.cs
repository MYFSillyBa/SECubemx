namespace ESP32CubeMX.Shared;

// The application and independent updater compile this source into their own assemblies.
// The legacy data roots are compatibility contracts, not product-display names.
internal static class ApplicationDataPaths
{
    internal const string LegacyDirectoryName = "ESP32CubeMX";
    private static string LocalData => Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
    internal static string DataHome => Path.Combine(LocalData, LegacyDirectoryName);
    internal static string UpdatesHome => Path.Combine(DataHome, "Updates");

    internal static string RecentProjectsFile => Path.Combine(DataHome, "recent-projects.json");
    internal static string SettingsFile => Path.Combine(DataHome, "settings.json");
    internal static string AiSettingsFile => Path.Combine(DataHome, "ai-settings.json");
    internal static string DatasheetCache => Path.Combine(DataHome, "datasheets");
    internal static string ToolsHome => Path.Combine(DataHome, "tools");

    // Managed STM32 packages have always used the newer, separate directory.
    internal static string SupportPackagesHome => Path.Combine(LocalData, "SECubemx", "SupportPackages");
}
