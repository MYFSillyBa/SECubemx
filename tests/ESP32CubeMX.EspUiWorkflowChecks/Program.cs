using System.Diagnostics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using ESP32CubeMX.Core;
using ESP32CubeMX.Desktop;

internal static class Program
{
    static void Pump(){Dispatcher.UIThread.RunJobs();AvaloniaHeadlessPlatform.ForceRenderTimerTick();Dispatcher.UIThread.RunJobs();}
    static IEnumerable<T> Visible<T>(Window w) where T:Control=>w.GetVisualDescendants().OfType<T>().Where(x=>x.IsEffectivelyVisible);
    static Button Button(Window w,string s)=>Visible<Button>(w).First(x=>x.Content as string==s);
    static void Press(Window w,Control c)
    {
        c.BringIntoView();Pump();
        var p=c.TranslatePoint(new Point(c.Bounds.Width/2,c.Bounds.Height/2),w)??throw new InvalidOperationException("Detached control.");
        w.MouseMove(p);w.MouseDown(p,MouseButton.Left);w.MouseUp(p,MouseButton.Left);Pump();
    }
    static void Tab(Window w,string name)
    {
        var header=Visible<TabItem>(w).Single(i=>i.Header is Border {Child: TextBlock b}&&b.Text==name);
        Press(w,header);
        if(!header.IsSelected)throw new Exception("Tab did not open: "+name);
    }
    static void Type(Window w,TextBox box,string value){Press(w,box);box.SelectAll();w.KeyTextInput(value);Pump();}
    static readonly List<string> failures=[];static int count;
    static void Check(bool ok,string msg){count++;Console.WriteLine((ok?"PASS: ":"FAIL: ")+msg);if(!ok)failures.Add(msg);}
    static void Wait(Func<bool> predicate,int seconds){var sw=Stopwatch.StartNew();while(!predicate()&&sw.Elapsed.TotalSeconds<seconds){Pump();Thread.Sleep(10);}if(!predicate())throw new TimeoutException("UI operation timed out.");}
    [STAThread] static int Main(string[] args)
    {
        if(args.Length!=1||!File.Exists(Path.Combine(args[0],"tools","idf.py"))){Console.Error.WriteLine("Supply a path to an installed ESP-IDF 5.5.x SDK.");return 2;}
        try
        {
            AppBuilder.Configure<App>().UseSkia().UseHeadless(new AvaloniaHeadlessPlatformOptions{UseHeadlessDrawing=false}).SetupWithoutStarting();
            var dir=Path.Combine(Path.GetTempPath(),"secubemx-espui-"+Guid.NewGuid().ToString("N"));Directory.CreateDirectory(dir);
            var path=Path.Combine(dir,"功能回归.espmx");
            ProjectStore.Save(new(){Name="ui_workflows",Target="esp32s3",SdkPath=args[0],EnableWifi=true,Wireless=new(){WifiMode="APSTA",StaPassword="short",StaSsid="STA",ApSsid="ESP-QA"}},path);
            var w=new MainWindow{Width=1600,Height=1000};w.Show();Pump();w.OpenProject(path);Pump();void Save(){Press(w,Button(w,"保存"));Pump();}
            Press(w,Button(w,"工程管理"));Tab(w,"无线通信");
            Check(Visible<TextBlock>(w).Any(x=>x.Text=="STA 网络")&&Visible<TextBlock>(w).Any(x=>x.Text=="AP 热点"),"APSTA exposes both role editors");
            var mode=Visible<ComboBox>(w).Single(c=>c.SelectedItem as string=="APSTA");mode.SelectedItem="AP";Pump();
            Check(!Visible<TextBlock>(w).Any(x=>x.Text=="STA 网络"),"AP hides STA editor");
            Type(w,Visible<TextBox>(w).Single(x=>x.Text=="ESP-QA"),"AP-NEW");
            Press(w,Button(w,"应用无线配置"));Save();
            var applied=ProjectStore.Load(path);
            Check(applied.Wireless.WifiMode=="AP"&&applied.Wireless.ApSsid=="AP-NEW"&&applied.Wireless.StaPassword=="short","AP edits survive save without discarding inactive STA settings");
            Check(!ConfigValidator.Validate(applied).Any(x=>x.Severity=="错误"),"inactive STA password cannot prevent AP configuration generation");
            var activeCode=ProjectGenerator.Render(applied)["components/esp32mx_config/esp32mx.c"];
            Check(activeCode.Contains("WIFI_IF_AP")&&!activeCode.Contains("WIFI_IF_STA"),"generated code configures AP, not STA");
            Press(w,Button(w,"引脚与配置"));Tab(w,"FreeRTOS");
            Press(w,Button(w,"新增任务"));Press(w,Button(w,"新增任务"));
            var first=Visible<TextBox>(w).Single(x=>x.Text=="worker0");
            var taskRow=first.GetVisualAncestors().OfType<WrapPanel>().First();Press(w,taskRow.GetVisualDescendants().OfType<Button>().First(x=>x.Content as string=="删除"));
            Press(w,Button(w,"新增任务"));Press(w,Button(w,"新增对象"));Save();
            var timing=ProjectStore.Load(path);Check(timing.Tasks.Count==2&&timing.Tasks.Select(t=>t.Name).Distinct().Count()==2,"delete first task then add produces two distinct task names");
            Check(timing.RtosObjects.Count==1&&timing.RtosObjects[0].Kind=="Queue","new queue persists through user save");
            // Load a valid project to keep independent Kconfig checks running even when an RTOS regression is found.
            w.OpenProject(path);Pump();Press(w,Button(w,"工程管理"));Tab(w,"SDK 配置");
            Press(w,Button(w,"载入 SDK 配置"));Wait(()=>Visible<TextBlock>(w).Any(x=>x.Text?.StartsWith("已载入 ")==true),150);
            var filter=Visible<TextBox>(w).Single(x=>x.Watermark?.Contains("搜索 CONFIG_")==true);
            Type(w,filter,"CONFIG_FREERTOS_HZ");
            var list=Visible<ListBox>(w).Single(x=>x.Items.Cast<object>().Any(k=>(k.ToString()??"").StartsWith("CONFIG_FREERTOS_HZ ")));
            list.SelectedIndex=0;Pump();var val=Visible<TextBox>(w).Single(x=>x.Watermark?.StartsWith("y / n")==true);Type(w,val,"1000");
            Press(w,Button(w,"应用参数"));Save();Check(ProjectStore.Load(path).Kconfig.GetValueOrDefault("CONFIG_FREERTOS_HZ")=="1000","SDK option search, apply and save writes 1000 Hz");
            Press(w,Button(w,"恢复 SDK 默认"));Save();Check(!ProjectStore.Load(path).Kconfig.ContainsKey("CONFIG_FREERTOS_HZ"),"restore SDK default removes saved override");
            Tab(w,"Flash 分区");
            Press(w,Button(w,"添加分区"));Press(w,Button(w,"添加分区"));Save();
            var created=ProjectStore.Load(path);Check(created.Partitions.Count==2,"Flash partition actions produce two editable rows");
            var firstPart=Visible<TextBox>(w).Single(x=>x.Text==created.Partitions[0].Name);
            var partRow=firstPart.GetVisualAncestors().OfType<WrapPanel>().First();
            Press(w,partRow.GetVisualDescendants().OfType<Button>().First(x=>x.Content as string=="删除"));Press(w,Button(w,"添加分区"));Save();
            var partNames=ProjectStore.Load(path).Partitions.Select(p=>p.Name).ToArray();
            Check(partNames.Length==2&&partNames.Distinct().Count()==2,"delete first partition then add produces distinct names");
            Press(w,Button(w,"使用 SDK 默认"));Save();Check(ProjectStore.Load(path).Partitions.Count==0,"restoring SDK partition layout clears custom rows");
            w.Close();Console.WriteLine($"{count-failures.Count}/{count} ESP UI workflow checks passed; {path}");return failures.Count==0?0:1;
        }catch(Exception e){Console.Error.WriteLine(e);return 2;}
    }
}
