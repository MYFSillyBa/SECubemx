namespace ESP32CubeMX.Core;

/// <summary>In-memory evidence from the existing clock model, not a second clock solver.</summary>
public sealed record EspClockComparisonIdentity(string Target,string Package,string Framework,string SdkPath,string SdkVersion);

public sealed record EspClockComparisonValue(
    string Key,string Node,string Kind,double? Hertz,string Rate,string Source,double? SourceHertz,
    string Relation,string Evidence,bool Approximate,bool SourceApproximate);

public sealed record EspClockComparisonSnapshot(EspClockComparisonIdentity Identity,IReadOnlyList<EspClockComparisonValue> Values);

public sealed record EspClockComparisonRow(string Key,string Node,EspClockComparisonValue? Reference,EspClockComparisonValue? Current)
{
    public bool Changed=>Reference!=Current;
    // A driver target is not a known output frequency. Only compare numeric values
    // explicitly supplied by the production model; never parse a rounded display string.
    public double? FrequencyDelta=>Reference?.Hertz is double a&&Current?.Hertz is double b?b-a:null;
    public double? SourceFrequencyDelta=>Reference?.SourceHertz is double a&&Current?.SourceHertz is double b?b-a:null;
}

public static class EspClockComparison
{
    public static EspClockComparisonIdentity Identity(ProjectConfig project)
    {
        string path=project.SdkPath??"";
        if(!string.IsNullOrWhiteSpace(path))
        {
            try{path=Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));}
            catch(ArgumentException){}catch(NotSupportedException){}
        }
        if(OperatingSystem.IsWindows())path=path.ToUpperInvariant();
        string version=project.Framework==ProjectFrameworks.PlatformIO?ProjectFrameworks.PlatformIoIdfVersion:
            string.IsNullOrWhiteSpace(project.SdkPath)?"内置模型":SdkRunner.ReadVersion(project.SdkPath)??"未识别 SDK 版本";
        return new(project.Target,PackageCatalog.ForProject(project).Id,project.Framework,path,version);
    }

    public static bool IsCompatible(EspClockComparisonSnapshot reference,ProjectConfig project) => reference.Identity==Identity(project);

    public static EspClockComparisonSnapshot Capture(ProjectConfig project)
    {
        var model=ClockTreeCatalog.Describe(project);
        var values=new List<EspClockComparisonValue>();
        foreach(var node in model.Sources.Values)
        {
            string evidence=node.Hertz==null?"待 SDK / 硬件确定":
                node.Approximate?"标称估算":
                node.Relation.Contains("目标",StringComparison.Ordinal)?"配置目标":"配置推导";
            values.Add(new("node:"+node.Name,node.Name,"时钟节点",node.Hertz,node.Rate,
                node.Parent,model.Sources.GetValueOrDefault(node.Parent)?.Hertz,node.Relation,evidence,node.Approximate,
                model.Sources.GetValueOrDefault(node.Parent)?.Approximate==true));
        }
        foreach(var branch in model.Branches.Where(b=>b.Enabled))
        {
            bool approximate=model.Sources.GetValueOrDefault(branch.Source)?.Approximate==true;
            string evidence=branch.SourceHz is null?"来源频率待确定 / 驱动请求":"驱动请求 / 已知来源与配置推导";
            values.Add(new("branch:"+branch.Peripheral.Instance,branch.Peripheral.Instance+" · 外设时钟",
                "外设时钟",null,branch.Rate,branch.Source,branch.SourceHz,
                branch.Selected+"；"+branch.Divider,evidence,false,approximate));
        }
        return new(Identity(project),Array.AsReadOnly(values.ToArray()));
    }

    public static IReadOnlyList<EspClockComparisonRow> Compare(EspClockComparisonSnapshot reference,EspClockComparisonSnapshot current)
    {
        if(reference.Identity!=current.Identity)
            throw new InvalidOperationException("A 与 B 的芯片、封装、开发框架或 SDK 不一致，请重新捕获 A。");
        var a=reference.Values.ToDictionary(v=>v.Key,StringComparer.Ordinal);
        var b=current.Values.ToDictionary(v=>v.Key,StringComparer.Ordinal);
        return Array.AsReadOnly(a.Keys.Union(b.Keys,StringComparer.Ordinal)
            .Select(key=>new EspClockComparisonRow(key,(b.GetValueOrDefault(key)??a[key]).Node,a.GetValueOrDefault(key),b.GetValueOrDefault(key)))
            .OrderBy(row=>Priority(row.Key)).ThenBy(row=>row.Node,StringComparer.Ordinal).ToArray());
    }

    private static int Priority(string key)=>key switch
    {
        "node:CPU"=>0,"node:APB"=>1,"node:AHB"=>2,"node:MEM"=>3,"node:SYS"=>4,
        "node:XTAL"=>5,"node:RTC_SLOW"=>6,"node:RTC_FAST"=>7,
        "node:FlashCLK"=>8,"node:PSRAMCLK"=>9,
        _=>key.StartsWith("branch:",StringComparison.Ordinal)?11:10
    };
}
