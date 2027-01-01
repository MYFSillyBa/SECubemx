using System.Reflection;
using System.Text.Json;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using ESP32CubeMX.Core;
using ESP32CubeMX.Desktop;

internal static class Program
{
    [STAThread]
    private static int Main(string[] canshu)
    {
        if(canshu.Length!=1){Console.Error.WriteLine("Usage: AiWorkspaceActionChecks <scratch directory>");return 2;}
        var mulu=Path.Combine(Path.GetFullPath(canshu[0]),"ai-actions-"+Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(mulu);
        Environment.SetEnvironmentVariable("SECUBEMX_RECENT_PROJECTS_FILE",Path.Combine(mulu,"recent-projects.json"));
        var gongchengMulu=Path.Combine(mulu,"offline-project");
        var gongchengWenjian=Path.Combine(gongchengMulu,"project.espmx");
        var peizhiWenjian=Path.Combine(gongchengMulu,"sdkconfig.defaults");
        var jianduJieguo=new List<bool>();
        void jc(bool shifouTongguo,string shuoming)
        {Console.WriteLine((shifouTongguo?"PASS ":"FAIL ")+shuoming);jianduJieguo.Add(shifouTongguo);}
        var gongjuMulu=Path.Combine(mulu,"fake-sdk","tools");
        Directory.CreateDirectory(Path.Combine(gongjuMulu,"cmake"));
        File.WriteAllText(Path.Combine(gongjuMulu,"idf.py"),"# Offline fixture; never executed.\n");
        File.WriteAllText(Path.Combine(gongjuMulu,"cmake","version.cmake"),"set(IDF_VERSION_MAJOR 5)\nset(IDF_VERSION_MINOR 5)\nset(IDF_VERSION_PATCH 4)\n");
        var gongcheng=new ProjectConfig{SdkPath=Path.GetDirectoryName(gongjuMulu)!,Name="LocalToolCheck",Target="esp32s3",PackageId=PackageCatalog.ForTarget("esp32s3")[0].Id,CpuFrequencyMHz=240};
        ProjectGenerator.Generate(gongcheng,gongchengMulu);
        AppBuilder.Configure<App>().UseSkia().UseHeadless(new AvaloniaHeadlessPlatformOptions{UseHeadlessDrawing=false}).SetupWithoutStarting();
        var chuangkou=new MainWindow();
        chuangkou.Show();
        chuangkou.OpenProject(gongchengWenjian);
        void sx(){Dispatcher.UIThread.RunJobs();AvaloniaHeadlessPlatform.ForceRenderTimerTick();Dispatcher.UIThread.RunJobs();}
        sx();
        var gongjuFangfa=typeof(MainWindow).GetMethod("ExecuteAiToolAsync",BindingFlags.NonPublic|BindingFlags.Instance)!;
        AiProjectResult zx(string dongzuo,string? yemian=null,bool? tongyi=null)
        {
            var json=yemian is null?JsonSerializer.Serialize(new{action=dongzuo}):JsonSerializer.Serialize(new{action=dongzuo,page=yemian});
            var diaoyong=new AiToolCall("offline-test","workspace_action",json);
            var renwu=(Task<AiProjectResult>)gongjuFangfa.Invoke(chuangkou,new object[]{diaoyong,CancellationToken.None})!;
            var daoqi=DateTime.UtcNow.AddSeconds(10);
            bool clicked=false;
            while(!renwu.IsCompleted&&DateTime.UtcNow<daoqi)
            {
                sx();
                if(!clicked&&chuangkou.OwnedWindows.FirstOrDefault(w=>w.IsVisible&&w.Title=="生成预检") is Window yujian)
                {
                    if(tongyi is null)throw new Exception("Unexpected generation preflight");
                    var button=yujian.GetVisualDescendants().OfType<Button>().Single(b=>AutomationProperties.GetAutomationId(b)==(tongyi.Value?"GenerationPlanApply":"GenerationPlanCancel"));
                    if(!button.IsEnabled)throw new Exception("Expected available approval button");
                    var center=button.TranslatePoint(new Point(button.Bounds.Width/2,button.Bounds.Height/2),yujian)!.Value;
                    yujian.MouseMove(center);yujian.MouseDown(center,MouseButton.Left);yujian.MouseUp(center,MouseButton.Left);clicked=true;sx();
                }
                using var dengdai=new CancellationTokenSource(20);Dispatcher.UIThread.MainLoop(dengdai.Token);
            }
            if(tongyi.HasValue&&!clicked)throw new Exception("Generate did not present required preview");
            if(!renwu.IsCompleted)throw new TimeoutException("Tool did not finish: "+dongzuo);
            sx();return renwu.GetAwaiter().GetResult();
        }
        void ts(string shuru)
        {
            var shurukuang=chuangkou.GetVisualDescendants().OfType<TextBox>().Single(x=>x.IsEffectivelyVisible&&AutomationProperties.GetAutomationId(x)=="EspClockCpuMHz");
            shurukuang.Text=shuru;sx();
        }
        bool sl(AiProjectResult jieguo,string shuxing,string qiwang)
        {
            var shuju=JsonSerializer.SerializeToElement(jieguo.Data);
            return jieguo.Ok&&shuju.ValueKind==JsonValueKind.Object&&shuju.TryGetProperty(shuxing,out var zhi)&&zhi.GetString()==qiwang;
        }
        jc(zx("navigate","clock").Ok,"open actual clock editor through local tool");
        var yuanGongcheng=File.ReadAllBytes(gongchengWenjian);
        var yuanPeizhi=File.ReadAllBytes(peizhiWenjian);
        ts("not-a-clock");
        jc(chuangkou.IsDirty,"invalid clock text is an outstanding draft");
        var caogaoJiancha=zx("validate");var caogaoYulan=zx("preview");
        jc(caogaoJiancha.Ok&&caogaoJiancha.Message.Contains("未应用"),"validation names outstanding clock draft rather than validating it");
        jc(caogaoYulan.Ok&&caogaoYulan.Message.Contains("未应用")&&chuangkou.IsDirty,"preview names outstanding clock draft without accepting it");
        var baocun=zx("save");
        jc(!baocun.Ok&&baocun.Data is null,"invalid draft: save fails without advertising previous path");
        var shengcheng=zx("generate");
        jc(!shengcheng.Ok&&shengcheng.Data is null,"invalid draft: generate fails despite an earlier successful output");
        jc(chuangkou.IsDirty&&yuanGongcheng.SequenceEqual(File.ReadAllBytes(gongchengWenjian))&&yuanPeizhi.SequenceEqual(File.ReadAllBytes(peizhiWenjian)),"blocked actions preserve existing project, generated config and pending input");
        ts("160 MHz");baocun=zx("save");
        jc(sl(baocun,"path",gongchengWenjian)&&ProjectStore.Load(gongchengWenjian).CpuFrequencyMHz==160,"successful save identifies file actually containing 160 MHz");
        jc(yuanPeizhi.SequenceEqual(File.ReadAllBytes(peizhiWenjian)),"save does not claim to regenerate SDK config");
        var yishengxiaoJiancha=zx("validate");var yishengxiaoYulan=zx("preview");
        jc(yishengxiaoJiancha.Ok&&yishengxiaoYulan.Ok&&!yishengxiaoJiancha.Message.Contains("未应用")&&!yishengxiaoYulan.Message.Contains("未应用"),"clean project shows no stale draft warning");
        zx("navigate","clock");
        ts("80 MHz");shengcheng=zx("generate",tongyi:false);
        jc(!shengcheng.Ok&&shengcheng.Data is null&&ProjectStore.Load(gongchengWenjian).CpuFrequencyMHz==160&&chuangkou.IsDirty,"AI generation respects cancellation and retains clock draft");
        shengcheng=zx("generate",tongyi:true);
        jc(sl(shengcheng,"directory",gongchengMulu)&&ProjectStore.Load(gongchengWenjian).CpuFrequencyMHz==80
            &&!yuanPeizhi.SequenceEqual(File.ReadAllBytes(peizhiWenjian)),"successful generation identifies output containing changed SDK config and 80 MHz project");
        chuangkou.Close();sx();
        var tongguo=jianduJieguo.Count(x=>x);
        Console.WriteLine($"{tongguo}/{jianduJieguo.Count} offline AI workspace checks passed");
        return tongguo==jianduJieguo.Count?0:1;
    }
}
