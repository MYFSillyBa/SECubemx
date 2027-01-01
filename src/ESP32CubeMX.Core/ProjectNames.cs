using System.Globalization;
namespace ESP32CubeMX.Core;

public static class ProjectNames
{
    /// <summary>Allocate a stable, unoccupied display/code name even after deleting or renaming rows.</summary>
    public static string FirstUnused(string prefix,IEnumerable<string> used)
    {
        var names=used.ToHashSet(StringComparer.Ordinal);
        for(int i=0;;i++)
        {
            string candidate=prefix+i.ToString(CultureInfo.InvariantCulture);
            if(!names.Contains(candidate))return candidate;
        }
    }
}
