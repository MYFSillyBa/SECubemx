using System.Text.Json;
using System.Text.RegularExpressions;
using System.Xml;
using Microsoft.Win32;

namespace ESP32CubeMX.Core;

public sealed partial class Stm32SupportPackageManager
{
    private static string? IniValue(string file,string key)
    {
        try
        {
            if(!File.Exists(file)||new FileInfo(file).Length>1024*1024)return null;
            foreach(string hangWenben in File.ReadLines(file))
            {
                int split=hangWenben.IndexOf('=');
                if(split>0&&string.Equals(hangWenben[..split].Trim(),key,StringComparison.OrdinalIgnoreCase))
                {
                    string zhi=hangWenben[(split+1)..].Trim().Trim('"');
                    if(zhi.Length>0)return Environment.ExpandEnvironmentVariables(zhi);
                }
            }
        }
        catch(Exception yichang)when(yichang is IOException or UnauthorizedAccessException){}
        return null;
    }
    private static string[] sxyczgml(IEnumerable<string?> candidates)
    {
        var jieguo=new HashSet<string>(Eq);
        foreach(var p in candidates)
        {
            try
            {
                if(string.IsNullOrWhiteSpace(p)||!Path.IsPathFullyQualified(p)||!Directory.Exists(p))continue;
                string full=Path.GetFullPath(p);jclj(full);jieguo.Add(full);
            }
            catch(Exception yichang)when(yichang is IOException or UnauthorizedAccessException or InvalidDataException or ArgumentException){}
        }
        return jieguo.ToArray();
    }
    private static string[] Immediate(string folder,string search="*")
    {
        try
        {
            return Directory.Exists(folder)?Directory.EnumerateDirectories(folder,search,SearchOption.TopDirectoryOnly)
                .Where(d=>!Reparse(d)&&!Path.GetFileName(d).StartsWith('.')).Take(512).ToArray():[];
        }
        catch(Exception yichang)when(yichang is IOException or UnauthorizedAccessException or ArgumentException){return [];}
    }
    private static string[] wbckjh()
    {
        string home=Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
            local=Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        var houxuanJi=new List<string?>
        {
            Path.Combine(home,"STM32Cube","Repository"),Path.Combine(home,"STM32CubeMX2","Repository"),
            Path.Combine(home,".stm32cubemx2","repository"),Path.Combine(local,"STMicroelectronics","STM32CubeMX2","Repository"),
            @"C:\STM32Cube_FW",@"D:\STM32Cube_FW",
            Environment.GetEnvironmentVariable("SECUBEMX_STM32_REPOSITORY"),
            Environment.GetEnvironmentVariable("STM32CUBE_REPOSITORY"),
            Environment.GetEnvironmentVariable("STM32CUBEMX_REPOSITORY_PATH"),
            Environment.GetEnvironmentVariable("STM32CUBE_F4_REPOSITORY")
        };
        // Read ONLY the repository path key from the official user's updater settings.
        foreach(var mulu in new[]{".stm32cubemx",".stm32cubemx2"})
        {
            houxuanJi.Add(IniValue(Path.Combine(home,mulu,"plugins","updater","updater.ini"),"RepositoryPath"));
            houxuanJi.Add(IniValue(Path.Combine(home,mulu,"updater.ini"),"RepositoryPath"));
        }
        foreach(string xilie in new[]{"C0","F0","F1","F2","F3","F4","F7","G0","G4","H5","H7","H7RS","L0","L1","L4","L5","N6","U0","U3","U5","WB","WB0","WBA","WL","WL3"})
        {
            houxuanJi.Add(Environment.GetEnvironmentVariable("STM32_CUBE_"+xilie+"_PATH"));
            houxuanJi.Add(Environment.GetEnvironmentVariable("STM32CUBE"+xilie+"_PATH"));
        }
        return sxyczgml(houxuanJi);
    }
    private sealed record ExternalPack(Stm32SupportPackageVersion Value,bool NativeUsable);
    private static IEnumerable<ExternalPack> wbgjjh(string? family=null)
    {
        var visited=new HashSet<string>(Eq);
        foreach(string jichuLujing in wbckjh())
        foreach(string mulu in new[]{jichuLujing}.Concat(Immediate(jichuLujing,family==null?"STM32Cube_FW_*":"STM32Cube_FW_"+FamilyName(family)[5..]+"_*")))
        {
            if(!visited.Add(mulu))continue;
            Stm32SupportPackageVersion? hang=null;
            try
            {
                if(!File.Exists(Path.Combine(mulu,"package.xml")))continue;
                var z=FirmwareInfo(mulu);
                if(family!=null&&z.Family!=FamilyName(family))continue;
                hang=Row(z.Family,z.Id,z.Version,"Firmware",true,true,false,mulu,null,
                    "电脑上已有的完整 SDK，自动识别并供匹配的原生生成器只读使用；软件不会卸载或修改。","外部已安装");
            }
            catch(Exception yichang)when(yichang is IOException or UnauthorizedAccessException or InvalidDataException or XmlException or InvalidOperationException or ArgumentException){}
            if(hang!=null)yield return new(hang,true);
        }
    }
    private static IEnumerable<string> kdjjl()
    {
        if(!OperatingSystem.IsWindows())yield break;
        var paths=new List<string>();
        foreach(var hive in new[]{RegistryHive.LocalMachine,RegistryHive.CurrentUser})
        foreach(var shitu in new[]{RegistryView.Registry32,RegistryView.Registry64})
        {
            try
            {
                using var k=RegistryKey.OpenBaseKey(hive,shitu);
                using var m=k.OpenSubKey(@"SOFTWARE\Keil\Products\MDK",false);
                if(m!=null)
                foreach(var jian in new[]{"Path","RTEPath","PackRoot","PackPath"})
                    if(m.GetValue(jian) is string s&&!string.IsNullOrWhiteSpace(s))paths.Add(s.Trim('"'));
            }
            catch(Exception yichang)when(yichang is IOException or UnauthorizedAccessException or System.Security.SecurityException or ArgumentException){}
        }
        foreach(var p in paths.Distinct(Eq))yield return p;
    }
    private static string[] CmsisRepositories()
    {
        string home=Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
            local=Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            gongtongXiang=Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData);
        var houxuanJi=new List<string?>
        {
            Environment.GetEnvironmentVariable("CMSIS_PACK_ROOT"),Environment.GetEnvironmentVariable("CMSIS_PACK_PATH"),
            Environment.GetEnvironmentVariable("SECUBEMX_HAL2_DFP_PATH"),
            Path.Combine(local,"Arm","Packs"),Path.Combine(local,"Keil","Packs"),Path.Combine(gongtongXiang,"Arm","Packs"),
            Path.Combine(home,".cmsis","packs"),Path.Combine(home,".cmsis","pack"),
            Path.Combine(home,"STM32CubeMX2","Packs"),Path.Combine(home,".stm32cubemx2","packs")
        };
        foreach(var p in wbckjh())
        {
            houxuanJi.Add(Path.Combine(p,"Packs"));
            houxuanJi.Add(Path.Combine(p,"DFP"));
            // A configured repository may itself be a pack root.
            houxuanJi.Add(p);
        }
        var keil=new[]{Environment.GetEnvironmentVariable("KEIL_PATH"),Environment.GetEnvironmentVariable("KEIL_MDK_PATH"),
            @"C:\Keil_v5",@"D:\Keil_v5"}.Concat(kdjjl()).Where(s=>!string.IsNullOrWhiteSpace(s));
        foreach(var lujing in sxyczgml(keil))
        {
            string fuji=Path.GetDirectoryName(lujing.TrimEnd(Path.DirectorySeparatorChar))??lujing;
            houxuanJi.Add(lujing);houxuanJi.Add(Path.Combine(lujing,"PACK"));houxuanJi.Add(Path.Combine(lujing,"ARM","PACK"));
            houxuanJi.Add(IniValue(Path.Combine(lujing,"TOOLS.INI"),"RTEPATH"));
            houxuanJi.Add(IniValue(Path.Combine(fuji,"TOOLS.INI"),"RTEPATH"));
        }
        return sxyczgml(houxuanJi);
    }
    private static bool IsPackPayload(string path)
    {
        // A cached .pdsc alone (e.g. .Web) and an empty version directory are
        // not an installed SDK. Require actual visible files beyond the manifest.
        try
        {
            return Immediate(path).Any(d=>Directory.EnumerateFiles(d,"*",SearchOption.TopDirectoryOnly).Any()||
                Immediate(d).Any(n=>Directory.EnumerateFiles(n,"*",SearchOption.TopDirectoryOnly).Any()));
        }
        catch(Exception yichang)when(yichang is IOException or UnauthorizedAccessException){return false;}
    }
    private static string PackFamily(string vendor,string name)
    {
        if(vendor.Equals("ARM",StringComparison.OrdinalIgnoreCase)&&name.StartsWith("CMSIS",StringComparison.OrdinalIgnoreCase))return "CMSIS";
        var m=Regex.Match(name,@"STM32([A-Z][0-9][0-9]?[A-Z]?[S]?)(?:xx|_DFP)",RegexOptions.IgnoreCase|RegexOptions.CultureInvariant);
        if(m.Success)return FamilyName(m.Groups[1].Value);
        return "STM32 扩展包";
    }
    private static IEnumerable<ExternalPack> wbcmsisb(bool nativeOnly=false,string? family=null)
    {
        var visited=new HashSet<string>(Eq);
        var specs=Specs().ToArray();
        var bundled=DfpRoots().SelectMany(r=>specs.Select(s=>Path.Combine(r,s.Id))).ToHashSet(Eq);
        foreach(var gen in CmsisRepositories())
        {
            // The only traversal is vendor/package/version, plus explicitly
            // configured flat DFP directories. Never enumerate an entire disk.
            var houxuanJi=new List<string>();
            houxuanJi.Add(gen);
            foreach(string vendor in nativeOnly?new[]{"STMicroelectronics"}:new[]{"STMicroelectronics","Keil","ARM"})
            {
                string vr=Path.Combine(gen,vendor);if(!Directory.Exists(vr))continue;
                foreach(var name in Immediate(vr))
                {
                    var n=Path.GetFileName(name);
                    if(nativeOnly&&!specs.Any(s=>Eq.Equals(s.Id,n)||Eq.Equals(s.Id.Replace('-','_'),n)))continue;
                    if(!n.StartsWith("STM32",StringComparison.OrdinalIgnoreCase)&&!n.StartsWith("X-CUBE-",StringComparison.OrdinalIgnoreCase)&&
                        !(vendor=="ARM"&&n.StartsWith("CMSIS",StringComparison.OrdinalIgnoreCase)))continue;
                    houxuanJi.Add(name);houxuanJi.AddRange(Immediate(name));
                }
            }
            foreach(var spec in specs.Where(s=>family==null||s.Family==FamilyName(family)))
            {
                houxuanJi.Add(Path.Combine(gen,spec.Id));
                houxuanJi.Add(Path.Combine(gen,spec.Id.Replace('-','_')));
            }
            foreach(var mulu in sxyczgml(houxuanJi))
            {
                if(bundled.Contains(mulu)||!visited.Add(mulu))continue;
                ExternalPack? pack=null;
                try
                {
                    var wenjianJi=Directory.EnumerateFiles(mulu,"*.pdsc",SearchOption.TopDirectoryOnly).Take(2).ToArray();
                    if(wenjianJi.Length!=1||Reparse(wenjianJi[0])||!IsPackPayload(mulu))continue;
                    var x=Xml(wenjianJi[0]);string vendor=(string?)x.Root?.Element("vendor")??"",name=(string?)x.Root?.Element("name")??"";
                    string banben=(string?)x.Root?.Element("releases")?.Element("release")?.Attribute("version")??"";
                    if(!Segment.IsMatch(vendor)||!Segment.IsMatch(name)||!Version.TryParse(banben,out _))continue;
                    string yejiedian=Path.GetFileName(mulu);
                    if(Version.TryParse(yejiedian,out var versionInPath)&&versionInPath!=Version.Parse(banben))continue;
                    bool dfp=name.EndsWith("_DFP",StringComparison.OrdinalIgnoreCase);
                    var spec=specs.FirstOrDefault(s=>Eq.Equals(s.Id.Replace('-','_'),name)&&s.Version==banben&&(family==null||s.Family==FamilyName(family)));
                    if(spec!=null)
                    {
                        try
                        {
                            var verified=VerifyDfp(mulu);
                            pack=new(Row(verified.Family,verified.Id,banben,"DFP",true,true,false,mulu,null,
                                "已安装的官方器件描述包；版本和数据 SHA256 与软件的已验证原生目录完全匹配，外部目录只读。","外部已安装"),true);
                        }
                        catch(Exception ex)when(ex is IOException or InvalidDataException or JsonException or InvalidOperationException or UnauthorizedAccessException or XmlException){}
                    }
                    if(pack==null)
                    {
                        if(nativeOnly)continue;
                        bool related=vendor.Equals("ARM",StringComparison.OrdinalIgnoreCase)&&name.StartsWith("CMSIS",StringComparison.OrdinalIgnoreCase)||
                            (vendor.Equals("Keil",StringComparison.OrdinalIgnoreCase)||vendor.Equals("STMicroelectronics",StringComparison.OrdinalIgnoreCase))&&
                            (name.StartsWith("STM32",StringComparison.OrdinalIgnoreCase)||name.StartsWith("X-CUBE-",StringComparison.OrdinalIgnoreCase));
                        if(!related)continue;
                        pack=new(Row(PackFamily(vendor,name),vendor+"."+name,banben,dfp?"CMSIS DFP":"CMSIS / 扩展包",true,true,false,mulu,null,
                            "已识别安装目录和 PDSC 版本及实际数据；外部只读。该包未验证可直接用于 SECubemx 的配置或工程生成。","已识别（只读）"),false);
                    }
                }
                catch(Exception ex)when(ex is IOException or UnauthorizedAccessException or InvalidDataException or XmlException or InvalidOperationException or ArgumentException){}
                if(pack!=null)yield return pack;
            }
        }
    }
    /// <summary>Only external directories compatible with the native engines;
    /// generic installed CMSIS/MDK packs appear in the inventory but not here.</summary>
    public static IReadOnlyList<string> GetExternalRoots(string kind,string? family=null)
    {
        var laiyuan=kind=="Firmware"?wbgjjh(family):kind=="DFP"?wbcmsisb(true,family):Array.Empty<ExternalPack>();
        return laiyuan.Where(x=>x.NativeUsable&&x.Value.Kind==kind&&(family==null||x.Value.Family==FamilyName(family)))
            .OrderByDescending(x=>Version.Parse(x.Value.Version)).Select(x=>x.Value.Source).Distinct(Eq).ToArray();
    }
}
