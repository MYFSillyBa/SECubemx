using System.Text.Json;

namespace ESP32CubeMX.Core;

public enum ProjectHistoryKind { Esp32, Stm32 }

public sealed record RecentProject(string Path, ProjectHistoryKind Kind, string Name, DateTimeOffset LastUsedUtc);

/// <summary>Local-only, bounded history of projects successfully opened or written.</summary>
public sealed class RecentProjectStore
{
    private const int Capacity = 12;
    private const int MaxMetadataBytes = 512 * 1024;
    private static readonly object Gate = new();
    private static readonly StringComparer Paths = OperatingSystem.IsWindows() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal;
    private readonly string? historyFile;

    public RecentProjectStore(string historyFile)
    {
        try
        {
            this.historyFile = !string.IsNullOrWhiteSpace(historyFile)&&Path.IsPathFullyQualified(historyFile)&&
                Path.GetExtension(historyFile).Equals(".json",StringComparison.OrdinalIgnoreCase)?Path.GetFullPath(historyFile):null;
        }
        catch(Exception yichang) when(yichang is ArgumentException or NotSupportedException or System.Security.SecurityException)
        { this.historyFile=null; }
    }

    // A process-local override also lets tests use disposable history rather than personal data.
    public static RecentProjectStore Default => new(
        Environment.GetEnvironmentVariable("SECUBEMX_RECENT_PROJECTS_FILE") ?? ProductIdentity.RecentProjectsFile);

    public IReadOnlyList<RecentProject> Read()
    {
        lock (Gate) return dqjl();
    }

    private RecentProject[] dqjl()
    {
        if(historyFile is null)return [];
        try
        {
            if(!File.Exists(historyFile)||new FileInfo(historyFile).Length>MaxMetadataBytes)return [];
            var jiluJi=JsonSerializer.Deserialize<List<RecentProject?>>(File.ReadAllText(historyFile),ProjectStore.Json)??[];
            var jieguo=new List<RecentProject>();
            foreach(var jilu in jiluJi.Where(j=>j is not null).OrderByDescending(j=>j!.LastUsedUtc))
            {
                if(jilu is null)continue;
                var lujing=gfhLujing(jilu.Path,jilu.Kind);
                if(lujing is null||jieguo.Any(j=>Paths.Equals(j.Path,lujing)))continue;
                jieguo.Add(jilu with { Path=lujing,Name=xsMingcheng(jilu.Name,lujing) });
                if(jieguo.Count==Capacity)break;
            }
            return jieguo.ToArray();
        }
        catch(Exception yichang) when(yichang is IOException or UnauthorizedAccessException or JsonException or ArgumentException or NotSupportedException or System.Security.SecurityException)
        { return []; }
    }

    public bool Remember(string path,ProjectHistoryKind kind,string? name=null)
    {
        var lujing=gfhLujing(path,kind);
        if(lujing is null||historyFile is null||Paths.Equals(historyFile,lujing)||!File.Exists(lujing))return false;
        lock(Gate)
        {
            var jiluJi=dqjl().Where(j=>!Paths.Equals(j.Path,lujing)).Prepend(new RecentProject(lujing,kind,xsMingcheng(name,lujing),DateTimeOffset.UtcNow))
                .Take(Capacity).ToArray();
            return xrjl(jiluJi);
        }
    }

    public bool Remove(string path)
    {
        if(historyFile is null)return false;
        string lujing;
        try{if(!Path.IsPathFullyQualified(path))return false;lujing=Path.GetFullPath(path);}
        catch(ArgumentException){return false;}
        catch(NotSupportedException){return false;}
        lock(Gate) return xrjl(dqjl().Where(j=>!Paths.Equals(j.Path,lujing)).ToArray());
    }

    public bool Clear(){lock(Gate)return xrjl([]);}

    private bool xrjl(RecentProject[] records)
    {
        if(historyFile is null)return false;
        try { ProjectStore.WriteAtomically(historyFile,JsonSerializer.Serialize(records,ProjectStore.Json));return true; }
        catch(Exception yichang) when(yichang is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException or System.Security.SecurityException)
        { return false; }
    }

    private static string? gfhLujing(string? path,ProjectHistoryKind kind)
    {
        try
        {
            if(string.IsNullOrWhiteSpace(path)||!Path.IsPathFullyQualified(path))return null;
            var lujing=Path.GetFullPath(path);
            string houzhui=Path.GetExtension(lujing).ToLowerInvariant();
            return kind switch
            {
                ProjectHistoryKind.Esp32 when houzhui==".espmx"=>lujing,
                ProjectHistoryKind.Stm32 when houzhui is ".stmx" or ".ioc" or ".stm2mx"=>lujing,
                _=>null
            };
        }
        catch(ArgumentException){return null;}
        catch(NotSupportedException){return null;}
    }

    private static string xsMingcheng(string? name,string path)
    {
        string mingcheng=new((name??"").Where(c=>!char.IsControl(c)).Take(120).ToArray());
        mingcheng=mingcheng.Trim();
        return mingcheng.Length==0?Path.GetFileNameWithoutExtension(path):mingcheng;
    }
}
