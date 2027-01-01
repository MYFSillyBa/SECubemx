using System.Globalization;
using System.Text.RegularExpressions;
namespace ESP32CubeMX.Core;

public static class ProjectNames
{
    // ESP project names and generated C names have distinct historical length/character rules.
    // Absolute anchors reject a trailing newline, which $ otherwise permits.
    public static bool IsEspProjectName(string? name) =>
        name is not null && Regex.IsMatch(name, @"\A[A-Za-z][A-Za-z0-9_\-]{0,63}\z");

    public static bool IsShortIdentifier(string? name) =>
        name is not null && Regex.IsMatch(name, @"\A[A-Za-z_][A-Za-z0-9_]{0,30}\z");

    /// <summary>Allocate a stable, unoccupied display/code name even after deleting or renaming rows.</summary>
    public static string FirstUnused(string prefix,IEnumerable<string> used)
    {
        var mingchengJi=used.ToHashSet(StringComparer.Ordinal);
        for(int xunhuanSuoyin=0;;xunhuanSuoyin++)
        {
            string houxuanXiang=prefix+xunhuanSuoyin.ToString(CultureInfo.InvariantCulture);
            if(!mingchengJi.Contains(houxuanXiang))return houxuanXiang;
        }
    }
}
