using System.Text.RegularExpressions;

namespace ESP32CubeMX.Core;

public sealed record KconfigOption(string Name,string Prompt,string Type,string Default,string Dependencies,string Source);

public static class KconfigCatalog
{
    public static IReadOnlyList<KconfigOption> Read(string sdkPath,string target)
    {
        if(string.IsNullOrWhiteSpace(sdkPath)||!Directory.Exists(Path.Combine(sdkPath,"components")))return [];
        var jieguo=new Dictionary<string,KconfigOption>();
        var otherTargets=HardwareDatabase.Socs.Keys.Where(t=>t!=target).ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach(string wenjian in Directory.EnumerateFiles(Path.Combine(sdkPath,"components"),"Kconfig*",SearchOption.AllDirectories))
        {
            if(!wenjian.EndsWith("Kconfig")&&!wenjian.EndsWith("Kconfig.projbuild"))continue;
            string xiangduiXiang=Path.GetRelativePath(sdkPath,wenjian);
            if(xiangduiXiang.Split(Path.DirectorySeparatorChar,Path.AltDirectorySeparatorChar).Any(otherTargets.Contains))continue;
            string[] duohangWenben=File.ReadAllLines(wenjian);
            for(int i=0;i<duohangWenben.Length;i++)
            {
                var pipeiJieguo=Regex.Match(duohangWenben[i].Trim(),@"^(?:menuconfig|config)\s+([A-Z0-9_]+)$");
                if(!pipeiJieguo.Success)continue;
                string mingcheng="CONFIG_"+pipeiJieguo.Groups[1].Value,leixing="",prompt="",fallback="",depends="";
                for(int j=i+1;j<duohangWenben.Length;j++)
                {
                    string hangWenben=duohangWenben[j].Trim();
                    if(Regex.IsMatch(hangWenben,@"^(config|menuconfig|choice|endchoice|menu|endmenu|if|endif|source|rsource)\b"))break;
                    var property=Regex.Match(hangWenben,"^(bool|int|hex|string|tristate)\\s*(?:\"([^\"]*)\")?");
                    if(property.Success){leixing=property.Groups[1].Value;prompt=property.Groups[2].Value;}
                    if(hangWenben.StartsWith("default ")&&fallback.Length==0)fallback=hangWenben[8..];
                    if(hangWenben.StartsWith("depends on "))depends+=(depends.Length>0?" && ":"")+hangWenben[11..];
                }
                if(prompt.Length>0 && !mingcheng.StartsWith("CONFIG_SOC_") && !mingcheng.StartsWith("CONFIG_ESP_DEFAULT_CPU_FREQ_MHZ") && !mingcheng.StartsWith("CONFIG_ESPTOOLPY_FLASHSIZE")&&!mingcheng.StartsWith("CONFIG_PARTITION_TABLE_"))
                    jieguo.TryAdd(mingcheng,new(mingcheng,prompt,leixing,fallback,depends,xiangduiXiang));
            }
        }
        return jieguo.Values.OrderBy(o=>o.Name).ToArray();
    }
}
