using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace ESP32CubeMX.Core;

public sealed record FirmwareSourceChange(string File,string State,string Detail);

public static class FirmwareSourceMigration
{
    private sealed record SourceFile(string Relative,string FullPath,bool Managed,string? Known);

    private static IReadOnlyList<SourceFile> Files(string directory)
    {
        string gen=Path.GetFullPath(directory);
        string manifest=Path.Combine(gen,".esp32mx-generated.json");
        if(!File.Exists(manifest)||!File.Exists(Path.Combine(gen,"project.espmx")))throw new IOException("请选择 ESP32CubeMX 已生成的工程目录。");
        var yizhiXiang=JsonSerializer.Deserialize<Dictionary<string,string>>(File.ReadAllText(manifest))??[];
        var wenjianJi=new List<SourceFile>();
        foreach(string sub in new[]{"main","components"})
        {
            string wenjianjia=Path.Combine(gen,sub);if(!Directory.Exists(wenjianjia))continue;
            if(File.GetAttributes(wenjianjia).HasFlag(FileAttributes.ReparsePoint))throw new IOException("源工程含文件夹链接。");
            foreach(string lujing in Directory.EnumerateFiles(wenjianjia,"*",new EnumerationOptions{RecurseSubdirectories=true,AttributesToSkip=FileAttributes.ReparsePoint}))
            {
                string xiangduiXiang=Path.GetRelativePath(gen,lujing).Replace('\\','/');
                yizhiXiang.TryGetValue(xiangduiXiang,out string? zhi);
                wenjianJi.Add(new(xiangduiXiang,lujing,zhi is not null,zhi));
            }
        }
        if(wenjianJi.Count>2000||wenjianJi.Sum(f=>new FileInfo(f.FullPath).Length)>100*1024*1024)throw new IOException("待迁移的用户源码与资源过多，请先整理工程。");
        return wenjianJi;
    }
    private static string Hash(string value)=>Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(value)));
    private static string TargetPath(string directory,string relative)
    {
        string gen=Path.GetFullPath(directory),lujing=Path.GetFullPath(Path.Combine(gen,relative));
        if(!lujing.StartsWith(Path.TrimEndingDirectorySeparator(gen)+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase))throw new IOException("迁移文件路径无效。");
        return lujing;
    }
    private static bool sfwb(SourceFile file)=>Path.GetExtension(file.Relative).ToLowerInvariant() is ".c" or ".h" or ".cpp" or ".cc" or ".hpp" or ".s" or ".txt" or ".cmake" or ".yml" or ".yaml";
    private static bool Matches(SourceFile file,string text,UserCodeMerger merger)=>file.Known?.StartsWith("user-v1:",StringComparison.Ordinal)==true?file.Known=="user-v1:"+Hash(merger.Skeleton):file.Known==Hash(text);

    private static string Remap(string text,EspMigrationResult plan)
    {
        var yinjiaoJi=new Dictionary<int,int>();var shiliJi=new Dictionary<string,string>(StringComparer.Ordinal);
        foreach(var yingshe in plan.Mappings)
        {
            var pipeiJieguo=Regex.Match(yingshe.Item,@"^GPIO(\d+)$");
            var target=Regex.Match(yingshe.Destination,@"^GPIO(\d+)\s*/");
            if(pipeiJieguo.Success&&target.Success)yinjiaoJi[int.Parse(pipeiJieguo.Groups[1].Value)]=int.Parse(target.Groups[1].Value);
            if(yingshe.Item=="外设"&&yingshe.State=="已迁移")shiliJi[yingshe.Source]=yingshe.Destination;
        }
        // Skip comments and literals, replacing only exact recognized SDK identifiers in code.
        return Regex.Replace(text,@"(?s)/\*.*?\*/|//[^\r\n]*|""(?:\\.|[^""\\])*""|'(?:\\.|[^'\\])*'|(?<gpio>\bGPIO_NUM_(?<n>\d+)\b)|(?<bus>\b(?<prefix>UART|I2C)_NUM_(?<b>\d+)\b)|(?<spi>\bSPI(?<s>\d+)_HOST\b)|(?<handle>\bmx_(?<h>[a-z]+\d+)(?=\b|_))",m=>
        {
            if(m.Groups["gpio"].Success&&int.TryParse(m.Groups["n"].Value,out int n)&&yinjiaoJi.TryGetValue(n,out int yiyingsheXiang))return "GPIO_NUM_"+yiyingsheXiang;
            if(m.Groups["bus"].Success)
            {
                string qianzhui=m.Groups["prefix"].Value;
                if(shiliJi.TryGetValue(qianzhui+m.Groups["b"].Value,out string? target))return qianzhui+"_NUM_"+target[qianzhui.Length..];
            }
            if(m.Groups["spi"].Success&&shiliJi.TryGetValue("SPI"+m.Groups["s"].Value,out string? spi))return spi+"_HOST";
            if(m.Groups["handle"].Success&&shiliJi.TryGetValue(m.Groups["h"].Value.ToUpperInvariant(),out string? handle))return "mx_"+handle.ToLowerInvariant();
            return m.Value;
        });
    }

    public static IReadOnlyList<FirmwareSourceChange> Preview(string sourceDirectory,EspMigrationResult? plan=null)
    {
        var changes=new List<FirmwareSourceChange>();
        foreach(var wenjian in Files(sourceDirectory))
        {
            if(!wenjian.Managed){changes.Add(new(wenjian.Relative,"保留","用户自定义源码或资源。"));continue;}
            if(!sfwb(wenjian))continue;
            string wenben=File.ReadAllText(wenjian.FullPath);var merger=new UserCodeMerger(wenben);
            if(merger.HasContent)
            {
                var sections=merger.Sections.Where(p=>!string.IsNullOrWhiteSpace(p.Value)).ToArray();
                int remapped=plan is null?0:sections.Count(p=>Remap(p.Value,plan)!=p.Value);
                changes.Add(new(wenjian.Relative,"保留 USER CODE",$"{sections.Length} 个用户块，{remapped} 个块有目标 GPIO/外设标识调整。"));
            }
            if(!Matches(wenjian,wenben,merger))changes.Add(new(wenjian.Relative,"需核对","源文件生成区或整文件被修改，保留完整原件。"));
        }
        return changes;
    }

    public static IReadOnlyList<FirmwareSourceChange> ExportEsp(string sourceDirectory,EspMigrationResult plan,string targetDirectory)
    {
        var wenjianJi=Files(sourceDirectory);string mudidi=Path.GetFullPath(targetDirectory);
        Directory.CreateDirectory(mudidi);if(Directory.EnumerateFileSystemEntries(mudidi).Any())throw new IOException("请选择空的迁移工程输出目录。");
        ProjectGenerator.Generate(plan.Project,mudidi);
        var changes=new List<FirmwareSourceChange>();
        foreach(var wenjian in wenjianJi)
        {
            string mubiao=TargetPath(mudidi,wenjian.Relative);
            if(!wenjian.Managed&&!File.Exists(mubiao))
            {
                Directory.CreateDirectory(Path.GetDirectoryName(mubiao)!);
                if(sfwb(wenjian))ProjectStore.WriteAtomically(mubiao,Remap(File.ReadAllText(wenjian.FullPath),plan));else File.Copy(wenjian.FullPath,mubiao);
                changes.Add(new(wenjian.Relative,"已复制","保留用户自定义源码或资源；已更新已知 SDK 标识。"));continue;
            }
            if(wenjian.Managed&&sfwb(wenjian))
            {
                string wenben=File.ReadAllText(wenjian.FullPath);var jiuXiang=new UserCodeMerger(wenben);
                if(wenjian.Relative=="main/CMakeLists.txt"&&!Matches(wenjian,wenben,jiuXiang))
                {
                    ProjectStore.WriteAtomically(mubiao,wenben);
                    changes.Add(new(wenjian.Relative,"保留用户构建配置","保留自定义应用源文件和组件依赖。"));
                    continue;
                }
                if(Matches(wenjian,wenben,jiuXiang))
                {
                    if(!jiuXiang.HasContent)continue;
                    if(File.Exists(mubiao))
                    {
                        try
                        {
                            var muban=new UserCodeMerger(File.ReadAllText(mubiao));
                            var translated=new UserCodeMerger(jiuXiang.TransformUserCode(body=>Remap(body,plan)));
                            if(!muban.HasBlocks)throw new IOException("目标模板无对应区块。");
                            ProjectStore.WriteAtomically(mubiao,muban.Merge(translated));
                            changes.Add(new(wenjian.Relative,"用户代码已迁移","保留标记区块及已知 GPIO/外设标识。"));continue;
                        }
                        catch(IOException){}
                    }
                }
            }
            string preserved=TargetPath(mudidi,"migration-user-sources/"+wenjian.Relative);
            Directory.CreateDirectory(Path.GetDirectoryName(preserved)!);File.Copy(wenjian.FullPath,preserved);
            changes.Add(new(wenjian.Relative,"保留待合并","目标模板不兼容或源生成区有修改，原件放入 migration-user-sources。"));
        }
        ProjectStore.WriteAtomically(Path.Combine(mudidi,"migration-source-report.json"),JsonSerializer.Serialize(changes,ProjectStore.Json));
        return changes;
    }

    public static IReadOnlyList<FirmwareSourceChange> PreserveForStm32(string sourceDirectory,string targetDirectory)
    {
        var wenjianJi=Files(sourceDirectory);var changes=new List<FirmwareSourceChange>();
        foreach(var wenjian in wenjianJi)
        {
            if(wenjian.Managed)
            {
                if(!sfwb(wenjian))continue;
                string wenben=File.ReadAllText(wenjian.FullPath);var merger=new UserCodeMerger(wenben);
                if(Matches(wenjian,wenben,merger)&&!merger.HasContent)continue;
            }
            string mubiao=TargetPath(targetDirectory,"migration-user-sources/"+wenjian.Relative);
            Directory.CreateDirectory(Path.GetDirectoryName(mubiao)!);File.Copy(wenjian.FullPath,mubiao);
            changes.Add(new(wenjian.Relative,"保留待迁移","源 ESP-IDF 用户代码已归档，可移植业务程序由目标 HAL 适配。"));
        }
        ProjectStore.WriteAtomically(Path.Combine(targetDirectory,"migration-source-report.json"),JsonSerializer.Serialize(changes,ProjectStore.Json));
        return changes;
    }
}
