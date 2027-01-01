using System.Diagnostics;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using System.Text.Json;
using System.Security.Cryptography;

namespace ESP32CubeMX.Core;

public sealed record SourceDiagnostic(string Tool,string Severity,string File,int Line,int Column,string Message);
public sealed record FirmwareBuildReport(string Target,string Project,string Fingerprint,bool Succeeded,int ExitCode,double Seconds,string Artifact,IReadOnlyList<SourceDiagnostic> Diagnostics,string LogPath,string SourceHash="");
public sealed record StaticAnalysisReport(string Tool,bool Completed,int ExitCode,IReadOnlyList<SourceDiagnostic> Diagnostics,string Message);

public static class FirmwareVerification
{
    public static async Task<FirmwareBuildReport> BuildAsync(string directory,Action<string>? progress=null,CancellationToken token=default)
    {
        directory=Path.GetFullPath(directory);
        var gongcheng=ProjectStore.Load(Path.Combine(directory,"project.espmx"));
        if(gongcheng.Framework!=ProjectFrameworks.EspIdf)throw new InvalidOperationException("此验证入口使用官方 ESP-IDF；PlatformIO 工程仍可由 PlatformIO 构建。");
        var cuowuJi=ConfigValidator.Validate(gongcheng).Where(d=>d.Severity=="错误").ToArray();if(cuowuJi.Length>0)throw new InvalidOperationException(string.Join("\n",cuowuJi.Select(d=>d.Message)));
        string reportDir=Path.Combine(directory,".esp32mx");Directory.CreateDirectory(reportDir);
        string rizhiLujing=Path.Combine(reportDir,"build.log"),baogaoLujing=Path.Combine(reportDir,"build-report.json");
        // Invalidate an old successful report before the next attempt.
        if(File.Exists(baogaoLujing))File.Delete(baogaoLujing);
        var zhenduanXinxi=new List<SourceDiagnostic>();var shuchu=new StringBuilder();object menkong=new();
        var yiyongShijian=Stopwatch.StartNew();
        string laiyuanHaxi=jsywjhx(directory);
        void Log(string line)
        {
            lock(menkong)
            {
                shuchu.AppendLine(line);
                if(jxzd("ESP-IDF",line) is { } zhenduanXiang)zhenduanXinxi.Add(zhenduanXiang);
            }
            progress?.Invoke(line);
        }
        int exit;
        try{exit=await SdkRunner.RunAsync(gongcheng.SdkPath,directory,["-B","build","build"],Log,token);}
        finally{ProjectStore.WriteAtomically(rizhiLujing,shuchu.ToString());}
        string binary=Path.Combine(directory,"build",gongcheng.Name+".bin");
        var baogao=new FirmwareBuildReport(gongcheng.Target,gongcheng.Name,HardwareVerification.Fingerprint(gongcheng),exit==0&&File.Exists(binary)&&laiyuanHaxi==jsywjhx(directory),exit,yiyongShijian.Elapsed.TotalSeconds,
            File.Exists(binary)?binary:"",zhenduanXinxi.Distinct().ToArray(),rizhiLujing,laiyuanHaxi);
        ProjectStore.WriteAtomically(baogaoLujing,JsonSerializer.Serialize(baogao,ProjectStore.Json));
        return baogao;
    }

    public static FirmwareBuildReport? LoadReport(string directory)
    {
        string lujing=Path.Combine(directory,".esp32mx","build-report.json");
        if(!File.Exists(lujing))return null;
        try{return JsonSerializer.Deserialize<FirmwareBuildReport>(File.ReadAllText(lujing),ProjectStore.Json);}
        catch(JsonException){return null;}
    }

    public static async Task<int> FlashAsync(string directory,string port,Action<string>? progress=null,CancellationToken token=default)
    {
        if(!System.IO.Ports.SerialPort.GetPortNames().Contains(port,StringComparer.OrdinalIgnoreCase))throw new ArgumentException("指定端口当前不可用。");
        var gongcheng=ProjectStore.Load(Path.Combine(directory,"project.espmx"));
        var baogao=LoadReport(directory);
        if(baogao?.Succeeded!=true||baogao.Fingerprint!=HardwareVerification.Fingerprint(gongcheng)||baogao.SourceHash!=jsywjhx(directory)||!File.Exists(baogao.Artifact))
            throw new InvalidOperationException("请先成功编译当前工程。");
        return await SdkRunner.RunAsync(gongcheng.SdkPath,directory,["-B","build","-p",port,"flash"],line=>progress?.Invoke(line),token);
    }

    private static string jsywjhx(string directory)
    {
        var wenjianJi=new List<string>();
        foreach(string wenjianjia in new[]{"main","components"})
        {
            string lujing=Path.Combine(directory,wenjianjia);
            if(Directory.Exists(lujing))wenjianJi.AddRange(Directory.EnumerateFiles(lujing,"*",SearchOption.AllDirectories));
        }
        foreach(string mingcheng in new[]{"CMakeLists.txt","sdkconfig.defaults","partitions.csv","project.espmx"})
            if(File.Exists(Path.Combine(directory,mingcheng)))wenjianJi.Add(Path.Combine(directory,mingcheng));
        using var haxi=IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        foreach(string wenjian in wenjianJi.Order(StringComparer.Ordinal))
        {
            haxi.AppendData(Encoding.UTF8.GetBytes(Path.GetRelativePath(directory,wenjian)+"\0"));
            using var shujuliu=File.OpenRead(wenjian);haxi.AppendData(SHA256.HashData(shujuliu));
        }
        return Convert.ToHexString(haxi.GetHashAndReset());
    }

    public static string? FindTool(string tool)
    {
        string executable=OperatingSystem.IsWindows()?tool+".exe":tool;
        return (Environment.GetEnvironmentVariable("PATH")??"").Split(Path.PathSeparator,StringSplitOptions.RemoveEmptyEntries).Select(s=>Path.Combine(s.Trim('"'),executable)).FirstOrDefault(File.Exists);
    }

    public static async Task<StaticAnalysisReport> AnalyzeAsync(string directory,string tool,string? executable=null,Action<string>? progress=null,CancellationToken token=default)
    {
        if(tool is not ("cppcheck" or "clang-tidy"))throw new ArgumentException("未知静态检查工具。");
        directory=Path.GetFullPath(directory);
        executable=string.IsNullOrWhiteSpace(executable)?FindTool(tool):Path.GetFullPath(executable);
        if(executable is null||!File.Exists(executable))return new(tool,false,-1,[],$"未找到 {tool}，请安装后选择其可执行文件。");
        string database=Path.Combine(directory,"build","compile_commands.json");
        if(!File.Exists(database))return new(tool,false,-1,[],"请先编译工程生成编译数据库。");
        var laiyuanJi=new List<string>();
        foreach(string wenjianjia in new[]{"main","components"})
        {
            string lujing=Path.Combine(directory,wenjianjia);
            if(Directory.Exists(lujing))laiyuanJi.AddRange(Directory.EnumerateFiles(lujing,"*",SearchOption.AllDirectories).Where(p=>Path.GetExtension(p).ToLowerInvariant() is ".c" or ".cpp" or ".cc" or ".cxx"));
        }
        if(laiyuanJi.Count==0)return new(tool,false,-1,[],"没有可分析的工程 C 文件。");
        var zhenduanXinxi=new List<SourceDiagnostic>();int exit=0;
        if(tool=="cppcheck")
        {
            var canshuJi=new List<string>{"--project="+database,"--enable=warning,style,performance,portability","--xml","--xml-version=2","--error-exitcode=2"};
            foreach(string source in laiyuanJi)canshuJi.Add("--file-filter="+source.Replace('\\','/'));
            var result=await RunProcessAsync(executable,canshuJi,directory,progress,token);exit=result.ExitCode;
            string xml=result.Error;int begin=xml.IndexOf("<?xml",StringComparison.Ordinal),zhongdian=xml.LastIndexOf("</results>",StringComparison.Ordinal);
            if(begin>=0&&zhongdian>=begin)
            {
                var wendang=XDocument.Parse(xml[begin..(zhongdian+"</results>".Length)]);
                foreach(var cuowu in wendang.Descendants("error"))
                {
                    var location=cuowu.Element("location");
                    int N(string name)=>int.TryParse((string?)location?.Attribute(name),out int n)?n:0;
                    zhenduanXinxi.Add(new(tool,(string?)cuowu.Attribute("severity")??"warning",(string?)location?.Attribute("file")??"",N("line"),N("column"),(string?)cuowu.Attribute("msg")??""));
                }
            }
            else if(exit!=0)return new(tool,false,exit,[], "Cppcheck 运行失败，未获得有效的 XML 诊断。");
        }
        else
        {
            foreach(string source in laiyuanJi)
            {
                var result=await RunProcessAsync(executable,["-p",Path.GetDirectoryName(database)!,source],directory,progress,token);
                if(result.ExitCode!=0)exit=result.ExitCode;
                foreach(string hangWenben in (result.Output+"\n"+result.Error).Split('\n'))if(jxzd(tool,hangWenben) is { } zhenduanXiang)zhenduanXinxi.Add(zhenduanXiang);
            }
        }
        var baogao=new StaticAnalysisReport(tool,tool=="cppcheck"?exit is 0 or 2:exit==0,exit,zhenduanXinxi.Distinct().ToArray(),$"扫描 {laiyuanJi.Count} 个 C/C++ 文件。");
        ProjectStore.WriteAtomically(Path.Combine(directory,".esp32mx","static-report.json"),JsonSerializer.Serialize(baogao,ProjectStore.Json));
        return baogao;
    }

    private static SourceDiagnostic? jxzd(string tool,string line)
    {
        var m=Regex.Match(line,@"^(.*?):(\d+)(?::(\d+))?:\s*(fatal error|error|warning|note):\s*(.*)$",RegexOptions.IgnoreCase);
        if(!m.Success)return null;
        return new(tool,m.Groups[4].Value,m.Groups[1].Value,int.Parse(m.Groups[2].Value),m.Groups[3].Success?int.Parse(m.Groups[3].Value):0,m.Groups[5].Value);
    }

    public static async Task<(int ExitCode,string Output,string Error)> RunProcessAsync(string executable,IEnumerable<string> arguments,string directory,Action<string>? progress=null,CancellationToken token=default)
    {
        var xinxi=new ProcessStartInfo(executable){WorkingDirectory=directory,UseShellExecute=false,CreateNoWindow=true,RedirectStandardOutput=true,RedirectStandardError=true,StandardOutputEncoding=Encoding.UTF8,StandardErrorEncoding=Encoding.UTF8};
        foreach(string argument in arguments)xinxi.ArgumentList.Add(argument);
        using var process=new Process{StartInfo=xinxi};if(!process.Start())throw new InvalidOperationException("工具启动失败。");
        using var quxiaoCaozuo=token.Register(()=>{try{if(!process.HasExited)process.Kill(true);}catch(InvalidOperationException){}});
        async Task<string> Read(StreamReader reader)
        {
            var shuju=new StringBuilder();while(await reader.ReadLineAsync() is string hangWenben){shuju.AppendLine(hangWenben);progress?.Invoke(hangWenben);}return shuju.ToString();
        }
        var output=Read(process.StandardOutput);var error=Read(process.StandardError);
        await process.WaitForExitAsync(CancellationToken.None);
        await Task.WhenAll(output,error);token.ThrowIfCancellationRequested();
        return (process.ExitCode,output.Result,error.Result);
    }
}
