using ESP32CubeMX.Shared;

namespace ESP32CubeMX.Core;

// Preserve the installed stable product identity across all ordinary releases.
// The engine implementation and the product/update identity are independent.
public static class ProductIdentity
{
    public static bool IsNativePreview => false;
    public const string DisplayName="SECubemx";
    public const string DataDirectoryName=ApplicationDataPaths.LegacyDirectoryName;
    public static string DataHome=>ApplicationDataPaths.DataHome;
    public static string UpdatesHome=>ApplicationDataPaths.UpdatesHome;
    internal static string RecentProjectsFile=>ApplicationDataPaths.RecentProjectsFile;
    internal static string SettingsFile=>ApplicationDataPaths.SettingsFile;
    internal static string AiSettingsFile=>ApplicationDataPaths.AiSettingsFile;
    internal static string DatasheetCache=>ApplicationDataPaths.DatasheetCache;
    internal static string ToolsHome=>ApplicationDataPaths.ToolsHome;
    internal static string SupportPackagesHome=>ApplicationDataPaths.SupportPackagesHome;
}
