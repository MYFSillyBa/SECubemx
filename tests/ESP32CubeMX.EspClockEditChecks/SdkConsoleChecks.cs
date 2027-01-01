using System.Collections.Concurrent;
using System.Text;
using ESP32CubeMX.Core;

internal static class SdkConsoleChecks
{
    public static async Task Run(string dir,Action<bool,string> check)
    {
        if(!OperatingSystem.IsWindows())return;
        string sdk=Path.Combine(dir,"SDK's 中文 空格");
        Directory.CreateDirectory(Path.Combine(sdk,"tools"));
        // Windows PowerShell 5 reads UTF-8 scripts with a BOM.
        File.WriteAllText(Path.Combine(sdk,"export.ps1"),
            "$env:IDF_PATH=$PSScriptRoot\nWrite-Progress -Activity '配置' -Status '准备中'\nWrite-Warning '示例日志'\n",new UTF8Encoding(true));
        File.WriteAllText(Path.Combine(sdk,"tools","idf.py"),"import sys\nprint(sys.argv[1])\nprint('raw stderr 27', file=sys.stderr)\nsys.exit(7)\n",new UTF8Encoding(false));
        var lines=new ConcurrentQueue<string>();
        string arg="参数 A's sample · 引号 ’";
        int code=await SdkRunner.RunAsync(sdk,dir,[arg],lines.Enqueue);
        check(code==7,"Windows SDK preserves child exit 7");
        check(lines.Contains(arg)&&lines.Contains("raw stderr 27"),"UTF-8 argument with spaces/quote and raw stderr survive");
        check(!lines.Any(line=>line.Contains("CLIXML")||line.Contains("<Objs Version="))&&lines.Any(l=>l.Contains("示例日志")),
            "SDK warnings readable without CLIXML leaking into CLI output");
    }
}
