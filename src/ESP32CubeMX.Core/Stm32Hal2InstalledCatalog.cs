using System.Text.Json;
using System.Xml;

namespace ESP32CubeMX.Core;

public sealed partial class Stm32Hal2Catalog
{
    private readonly Dictionary<string,Stm32Hal2Catalog> owners=new(Eq);

    // New projects display the active version of each family only; existing
    // projects resolve their exact pack-version ID without silent migration.
    public Stm32Hal2DeviceEntry? ResolveEntry(string id) => byId.GetValueOrDefault(id);
    private static bool IsUnreadableSource(Exception ex) => ex is IOException or UnauthorizedAccessException
        or InvalidDataException or JsonException or XmlException or FormatException;
    public static Stm32Hal2Catalog? OpenInstalled(string bundledRoot,IEnumerable<string> installedRoots,IEnumerable<string>? verifiedExternalRoots=null)
    {
        List<Stm32Hal2Catalog> laiyuanJi=[]; List<string> cuowuJi=[];
        foreach(var lujing in installedRoots.Concat(verifiedExternalRoots??[]).Append(bundledRoot).Where(Directory.Exists).Distinct(Eq))
        {
            try{laiyuanJi.Add(Open(lujing));}
            catch(Exception yichang) when(IsUnreadableSource(yichang))
            {cuowuJi.Add($"器件包未加载：{Path.GetFileName(lujing)} ({yichang.GetType().Name})");}
        }
        if(laiyuanJi.Count==0)return null;
        if(laiyuanJi.Count==1 && cuowuJi.Count==0 && laiyuanJi[0].Entries.All(e=>e.Complete && Version.TryParse(e.PackVersion,out _)))return laiyuanJi[0];
        Dictionary<string,(Stm32Hal2Catalog Source,Stm32Hal2DeviceEntry[] Models,Version Version)> editions=new(Eq);
        foreach(var source in laiyuanJi)
        foreach(var series in source.Entries.GroupBy(x=>x.PackName,Eq))
        {
            var models=series.ToArray();string v=models[0].PackVersion;
            if(!Version.TryParse(v,out var version)||models.Any(x=>!x.Complete||x.PackVersion!=v))
            {cuowuJi.Add($"器件包版本或描述数据不完整：{series.Key} {v}");continue;}
            // Explicitly managed copy, then verified read-only external copy, then bundled fallback for identical versions.
            editions.TryAdd(series.Key+"@"+v,(source,models,version));
        }
        if(editions.Count==0)return null;
        var huodongXiang=editions.Values.GroupBy(x=>x.Models[0].PackName,Eq)
            .SelectMany(g=>g.OrderByDescending(s=>s.Version).First().Models)
            .OrderBy(x=>x.Family,Eq).ThenBy(x=>x.ReferenceName,Eq).ToArray();
        var combined=new Stm32Hal2Catalog(laiyuanJi[0].Root,huodongXiang,new(Eq),
            laiyuanJi.SelectMany(s=>s.Diagnostics).Concat(cuowuJi).Distinct().ToArray());
        foreach(var edition in editions.Values)
        foreach(var moxing in edition.Models)
        {
            combined.byId.TryAdd(moxing.Id,moxing);
            combined.owners.TryAdd(moxing.Id,edition.Source);
        }
        return combined;
    }
}
