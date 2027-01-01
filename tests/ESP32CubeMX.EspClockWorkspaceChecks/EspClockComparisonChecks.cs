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

internal static class EspClockComparisonChecks
{
    static int count;
    static void Check(bool condition,string label){if(!condition)throw new Exception(label);Console.WriteLine("PASS "+(++count)+": "+label);}
    static void Pump(){Dispatcher.UIThread.RunJobs();AvaloniaHeadlessPlatform.ForceRenderTimerTick();Dispatcher.UIThread.RunJobs();}
    static void Wait(Func<bool> condition,string label)
    {
        var until=DateTime.UtcNow.AddSeconds(20);
        while(DateTime.UtcNow<until){Pump();if(condition())return;using var stop=new CancellationTokenSource(40);Dispatcher.UIThread.MainLoop(stop.Token);}
        throw new TimeoutException(label);
    }
    static T Find<T>(Window w,string id) where T:Control=>w.GetVisualDescendants().OfType<T>().Single(x=>x.IsEffectivelyVisible&&AutomationProperties.GetAutomationId(x)==id);
    static void Click(Window w,Control c)
    {
        c.BringIntoView();Pump();var p=c.TranslatePoint(new Point(c.Bounds.Width/2,c.Bounds.Height/2),w)!.Value;
        w.MouseMove(p);w.MouseDown(p,MouseButton.Left);w.MouseUp(p,MouseButton.Left);Pump();
    }
    static void Click(Window w,string id)=>Click(w,Find<Button>(w,id));
    static Button Named(Window w,string name)=>w.GetVisualDescendants().OfType<Button>().First(b=>b.IsEffectivelyVisible&&(b.Content as string==name||AutomationProperties.GetName(b)==name));
    static void Type(Window w,string id,string text)
    {
        var field=Find<TextBox>(w,id);Click(w,field);field.SelectAll();w.KeyTextInput(text);Pump();
    }
    static ProjectConfig Clone(ProjectConfig p)=>JsonSerializer.Deserialize<ProjectConfig>(JsonSerializer.Serialize(p))!;
    static ProjectConfig Active(MainWindow w)=>(ProjectConfig)typeof(MainWindow).GetField("project",BindingFlags.Instance|BindingFlags.NonPublic)!.GetValue(w)!;
    static Dictionary<string,string> Draft(MainWindow w)=>(Dictionary<string,string>)typeof(MainWindow).GetField("clockDraft",BindingFlags.Instance|BindingFlags.NonPublic)!.GetValue(w)!;
    static Window Compare(MainWindow w,string id)
    {
        Click(w,id);Wait(()=>w.OwnedWindows.Any(x=>x.IsVisible),"comparison opens");
        return w.OwnedWindows.Single(x=>x.IsVisible);
    }
    static string Row(Window dialog,string key)=>string.Join(" | ",Find<Control>(dialog,"EspClockCompare-"+key).GetVisualDescendants().OfType<TextBlock>().Select(t=>t.Text));
    static void Close(MainWindow w,Window dialog){Click(dialog,"EspClockCompareClose");Wait(()=>!w.OwnedWindows.Any(x=>x.IsVisible),"comparison closes");}
    internal static int Run(string output,string sdk)
    {
        output=Path.Combine(output,"clock-compare-"+Guid.NewGuid().ToString("N"));Directory.CreateDirectory(output);
        string timer=PeripheralCatalog.Names("esp32s3","GPTimer").First();
        var seed=new ProjectConfig{Name="ClockCompare",Target="esp32s3",PackageId=PackageCatalog.ForTarget("esp32s3")[0].Id,SdkPath=sdk,
            CpuFrequencyMHz=240,Pins=[new(){Pin=4,Function="GPIO_Output",Label="LED",Locked=true}],
            Peripherals=[new(){Kind="GPTimer",Instance=timer,ClockSource="GPTIMER_CLK_SRC_APB",Parameters={{"ResolutionHz","1000000"}}}]};
        var a=EspClockComparison.Capture(seed);
        var b=Clone(seed);b.CpuFrequencyMHz=160;b.Peripherals[0].Parameters["ResolutionHz"]="3000000";
        var rows=EspClockComparison.Compare(a,EspClockComparison.Capture(b));
        EspClockComparisonRow Get(string key)=>rows.Single(r=>r.Key==key);
        var cpu=Get("node:CPU");var apb=Get("node:APB");var xtal=Get("node:XTAL");
        Check(cpu.Changed&&cpu.Reference!.Hertz==240e6&&cpu.Current!.Hertz==160e6&&cpu.FrequencyDelta==-80e6&&cpu.Current.Relation.Contains("3"),"Core actual production CPU 240→160 MHz, integer divide and delta");
        Check(!apb.Changed&&apb.Current!.Hertz==80e6&&apb.FrequencyDelta==0,"Core fixed APB remains 80 MHz");
        Check(!xtal.Changed&&xtal.Current!.Hertz==40e6&&xtal.FrequencyDelta==0,"Core fixed XTAL remains 40 MHz");
        var branch=Get("branch:"+timer);
        Check(branch.Changed&&branch.Current!.Rate.Contains("3076923")&&branch.Current.Relation.Contains("26")&&branch.Current.SourceHertz==80e6&&branch.FrequencyDelta==null,"Core GPTimer shows production integer prescaler result, no invented output delta");
        var changedSource=Clone(seed);
        changedSource.Peripherals[0].ClockSource="GPTIMER_CLK_SRC_XTAL";
        var sourceChange=EspClockComparison.Compare(a,EspClockComparison.Capture(changedSource)).Single(r=>r.Key=="branch:"+timer);
        Check(sourceChange.Reference?.Source=="APB"&&sourceChange.Current?.Source=="XTAL"&&sourceChange.SourceFrequencyDelta==-40e6&&
            sourceChange.Current.Relation.Contains("40"),"Core actual GPTimer source APB→XTAL compares known source frequency and integer divider");
        var model=ClockTreeCatalog.Describe(b);
        Check(model.Sources.All(pair=>rows.Any(r=>r.Key=="node:"+pair.Key&&r.Current is {} actual&&actual.Hertz==pair.Value.Hertz&&actual.Relation==pair.Value.Relation)),"Core all source values directly equal production model");
        b.Peripherals.Clear();
        var missing=EspClockComparison.Compare(a,EspClockComparison.Capture(b)).Single(r=>r.Key=="branch:"+timer);
        Check(missing.Reference!=null&&missing.Current==null&&missing.FrequencyDelta==null,"Core removed peripheral has absent B, not fictitious 0 Hz");
        var ext=Clone(seed);var spi=PeripheralCatalog.Names("esp32s3","SPI").First();
        ext.Peripherals.Add(new(){Kind="SPI",Instance=spi,Parameters={{"Role","1"}}});
        var added=EspClockComparison.Compare(a,EspClockComparison.Capture(ext)).Single(r=>r.Key=="branch:"+spi);
        Check(added.Reference==null&&added.Current is {} external&&external.SourceHertz==null&&external.Hertz==null&&external.Rate.Contains("外部"),"Core new external-clock branch preserves unknown output/source");
        seed.CpuFrequencyMHz=80;
        Check(a.Values.Single(v=>v.Key=="node:CPU").Hertz==240e6,"A snapshot independent of later project mutation");
        seed.CpuFrequencyMHz=240;
        foreach(Action<ProjectConfig> mutate in new Action<ProjectConfig>[] {
            p=>{p.Target="esp32c3";p.PackageId=PackageCatalog.ForTarget("esp32c3")[0].Id;p.CpuFrequencyMHz=160;},
            p=>p.PackageId=PackageCatalog.ForTarget("esp32s3").Last(x=>x.Id!=seed.PackageId).Id,
            p=>p.SdkPath=Path.Combine(output,"different-sdk"),p=>p.Framework=ProjectFrameworks.PlatformIO})
        {
            var other=Clone(seed);mutate(other);
            Check(!EspClockComparison.IsCompatible(a,other),"Core incompatible target/package/SDK/framework refused");
            bool refused=false;try{EspClockComparison.Compare(a,EspClockComparison.Capture(other));}catch(InvalidOperationException){refused=true;}
            Check(refused,"Core direct compare independently rejects changed identity");
        }
        // Same SDK path but changed reported version is not the same capability identity.
        string sdkFixture=Path.Combine(output,"sdk-identity");Directory.CreateDirectory(sdkFixture);
        string versionPath=Path.Combine(sdkFixture,"version.txt");File.WriteAllText(versionPath,"v5.5.4");
        var sdkProject=Clone(seed);sdkProject.SdkPath=sdkFixture;var sdkA=EspClockComparison.Capture(sdkProject);
        File.WriteAllText(versionPath,"v6.1.1");Check(!EspClockComparison.IsCompatible(sdkA,sdkProject),"Core same SDK path with new version invalidates A");

        Environment.SetEnvironmentVariable("SECUBEMX_RECENT_PROJECTS_FILE",Path.Combine(output,"recent.json"));
        AppBuilder.Configure<App>().UseSkia().UseHeadless(new AvaloniaHeadlessPlatformOptions{UseHeadlessDrawing=false}).SetupWithoutStarting();
        string path=Path.Combine(output,"clock.espmx");ProjectStore.Save(seed,path);byte[] original=File.ReadAllBytes(path);
        var w=new MainWindow{Width=1440,Height=900};w.Show();Pump();w.OpenProject(path);Pump();Click(w,Named(w,"时钟配置"));
        Check(!Find<Button>(w,"EspClockCompareApplied").IsEnabled&&!Find<Button>(w,"EspClockCompareDraft").IsEnabled,"UI comparison disabled until A captured");
        // Capturing while a draft exists must still capture applied reference.
        Type(w,"EspClockCpuMHz","160");
        Click(w,"EspClockCaptureA");
        Check(Find<TextBlock>(w,"EspClockCompareStatus").Text!.Contains("未纳入")&&Draft(w).Count>0,"UI capture A expressly excludes pending B draft");
        var dialog=Compare(w,"EspClockCompareApplied");
        var cpuText=Row(dialog,"node:CPU");
        Check(Find<TextBlock>(dialog,"EspClockCompareMode").Text!.Contains("不计未应用")&&cpuText.Contains("240 MHz")&&cpuText.Contains("无变化")&&!cpuText.Contains("160 MHz"),"UI applied B comparison excludes valid draft");
        var only=Find<CheckBox>(dialog,"EspClockCompareOnlyChanges");Click(dialog,only);
        Check(Find<TextBlock>(dialog,"EspClockCompareSummary").Text!.StartsWith("0 项")&&!dialog.GetVisualDescendants().Any(x=>AutomationProperties.GetAutomationId(x)=="EspClockCompare-node:CPU"),"UI only-changes hides unchanged rows");
        Close(w,dialog);
        dialog=Compare(w,"EspClockCompareDraft");
        cpuText=Row(dialog,"node:CPU");
        Check(Find<TextBlock>(dialog,"EspClockCompareMode").Text!.Contains("尚未应用")&&cpuText.Contains("240 MHz")&&cpuText.Contains("160 MHz")&&cpuText.Contains("−80 MHz"),"UI valid draft uses real 160 MHz result and negative delta");
        Check(Row(dialog,"node:APB").Contains("无变化")&&Row(dialog,"node:APB").Contains("80 MHz")&&Row(dialog,"node:XTAL").Contains("40 MHz"),"UI fixed clock sources shown unchanged");
        using(var shot=dialog.CaptureRenderedFrame()!)shot.Save(Path.Combine(output,"draft-comparison.png"));
        Close(w,dialog);
        Check(Active(w).CpuFrequencyMHz==240&&Draft(w).ContainsKey("EspClockCpuMHz")&&Active(w).Pins.Single().Locked&&File.ReadAllBytes(path).SequenceEqual(original),"UI compare leaves memory configuration, GPIO and disk untouched");
        Type(w,"EspClockCpuMHz","123");
        Click(w,"EspClockCompareDraft");Pump();
        Check(!w.OwnedWindows.Any(x=>x.IsVisible)&&Find<TextBlock>(w,"EspClockCompareStatus").Text!.Contains("草稿无效")&&Draft(w).Values.Contains("123"),"UI invalid draft comparison refuses rather than presenting previous good preview");
        dialog=Compare(w,"EspClockCompareApplied");
        Check(Row(dialog,"node:CPU").Contains("无变化")&&!Row(dialog,"node:CPU").Contains("123"),"UI invalid draft does not affect applied B");
        Close(w,dialog);
        Type(w,"EspClockCpuMHz","160");Click(w,"EspClockApply");
        Check(Active(w).CpuFrequencyMHz==160&&Draft(w).Count==0&&File.ReadAllBytes(path).SequenceEqual(original),"explicit apply alone commits B in memory, not on disk");
        dialog=Compare(w,"EspClockCompareApplied");
        Check(Row(dialog,"node:CPU").Contains("160 MHz")&&Row(dialog,"node:CPU").Contains("−80 MHz"),"UI A survives apply and compares actual new B");
        Close(w,dialog);
        Click(w,Named(w,"保存"));
        Wait(()=>ProjectStore.Load(path).CpuFrequencyMHz==160,"save applied CPU");
        var saved=ProjectStore.Load(path);Check(saved.Pins.Single().Label=="LED"&&saved.Pins.Single().Locked,"UI normal save retains GPIO and lock");
        dialog=Compare(w,"EspClockCompareApplied");Check(Row(dialog,"node:CPU").Contains("240 MHz"),"UI A survives ordinary project save");Close(w,dialog);

        string bad=Path.Combine(output,"bad.espmx");File.WriteAllText(bad,"{");
        try{w.OpenProject(bad);}catch(InvalidDataException){}
        Check(Find<Button>(w,"EspClockCompareApplied").IsEnabled,"UI unsuccessful project open does not erase A");
        Click(w,"EspClockClearA");Check(!Find<Button>(w,"EspClockCompareApplied").IsEnabled,"UI clear disables compare until fresh A");
        Click(w,"EspClockCaptureA");
        string second=Path.Combine(output,"second.espmx");var next=Clone(seed);next.Name="SecondClock";ProjectStore.Save(next,second);
        w.OpenProject(second);Pump();Click(w,Named(w,"时钟配置"));
        Check(!Find<Button>(w,"EspClockCompareApplied").IsEnabled&&Find<TextBlock>(w,"EspClockCompareStatus").Text!.Contains("尚未捕获"),"UI opening another project with identical chip/SDK invalidates previous A");
        w.Close();Pump();
        Console.WriteLine(count+" ESP clock comparison checks passed; "+output);return 0;
    }
}
