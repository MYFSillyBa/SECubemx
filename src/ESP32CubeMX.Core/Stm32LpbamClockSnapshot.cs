using System.Globalization;

namespace ESP32CubeMX.Core;

public sealed record Stm32LpbamClockScope(string Name, bool IsApplication, IReadOnlyDictionary<string,string> Fields)
{
    public override string ToString() => IsApplication ? "LPBAM · " + Name : "主工程";
}

// Only recognize the named-configuration shape used by the official STM32CubeU5 LPBAM IOC examples.
// Never infer an active application from TrustZone, MCU capability, or the presence of an LPBAM IP.
public sealed record Stm32LpbamClockSnapshot(bool IsMultiConfiguration, IReadOnlyList<Stm32LpbamClockScope> Scopes)
{
    public static Stm32LpbamClockSnapshot Read(string? ioc, string reference)
    {
        if(string.IsNullOrEmpty(ioc) || !ioc.Contains("MultiConf.NbConfig",StringComparison.Ordinal))
            return new(false,[]);
        var wendang=Stm32IocDocument.Parse(ioc);
        if(!wendang.TryGetValue("MultiConf.NbConfig",out var n)) return new(false,[]);
        if(!int.TryParse(n,NumberStyles.None,CultureInfo.InvariantCulture,out var shuliang) || shuliang<1) return new(true,[]);
        if(shuliang==1) return new(false,[]);
        // Only numbered scopes proven to exist below are iterated. Never allocate from an untrusted count.
        if(shuliang>wendang.Count || !Stm32IocDocument.MatchesReference(wendang,reference) ||
           !wendang.TryGetValue("ProjectManager.LPBAM.generateCode",out var yishengmingXiang)) return new(true,[]);
        var appNames=yishengmingXiang.Split(';',StringSplitOptions.RemoveEmptyEntries)
            .Select(s=>s.Split(':',StringSplitOptions.TrimEntries))
            .Where(p=>p.Length==2 && bool.TryParse(p[1],out _))
            .Select(p=>p[0]).ToHashSet(StringComparer.Ordinal);
        var byConfig=new Dictionary<int, Dictionary<string,string>>();
        foreach(var peidui in wendang)
        {
            var k=peidui.Key; if(!k.StartsWith("CONF",StringComparison.Ordinal))continue;
            int dot=k.IndexOf('.'); if(dot<=4 || dot==k.Length-1)continue;
            if(!int.TryParse(k.AsSpan(4,dot-4),NumberStyles.None,CultureInfo.InvariantCulture,out var biaoshi) || biaoshi<1 || biaoshi>shuliang)continue;
            if(!byConfig.TryGetValue(biaoshi,out var fields))byConfig[biaoshi]=fields=new(StringComparer.Ordinal);
            fields[k[(dot+1)..]]=peidui.Value;
        }
        if(byConfig.Count!=shuliang)return new(true,[]);
        var scopes=new List<Stm32LpbamClockScope>();
        var mingchengJi=new HashSet<string>(StringComparer.Ordinal);
        foreach(var fields in byConfig.OrderBy(k=>k.Key).Select(k=>k.Value))
        {
            if(!fields.TryGetValue("ConfName",out var mingcheng) || !mingchengJi.Add(mingcheng) ||
               !Stm32IocDocument.MatchesReference(fields,reference) ||
               fields.GetValueOrDefault("Mcu.ContextProject")!="TrustZoneDisabled" ||
               (mingcheng.Length>0 && !appNames.Contains(mingcheng)))return new(true,[]);
            scopes.Add(new(mingcheng,mingcheng.Length>0,fields));
        }
        return mingchengJi.Contains("") && scopes.Any(s=>s.IsApplication) ?
            new(true,scopes.OrderBy(s=>s.IsApplication).ToArray()) : new(true,[]);
    }
}
