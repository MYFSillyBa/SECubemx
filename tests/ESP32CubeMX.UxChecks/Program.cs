using System.Diagnostics;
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
    static int checks;
    static readonly List<string> failures=[];
    static void Check(bool ok, string name){checks++;Console.WriteLine((ok?"PASS ":"FAIL ")+name);if(!ok)failures.Add(name);}
    static void Pump(){Dispatcher.UIThread.RunJobs();AvaloniaHeadlessPlatform.ForceRenderTimerTick();Dispatcher.UIThread.RunJobs();}
    static IEnumerable<T> All<T>(Window w) where T:Control=>w.GetVisualDescendants().OfType<T>().Where(t=>t.IsEffectivelyVisible);
    static Button Btn(Window w,string name)=>All<Button>(w).First(x=>x.Content as string==name||AutomationProperties.GetName(x)==name);
    static void Click(Window w,Control c)
    {
        c.BringIntoView();Pump();
        var p=c.TranslatePoint(new Point(c.Bounds.Width/2,c.Bounds.Height/2),w)??throw new InvalidOperationException("Detached control");
        w.MouseMove(p);w.MouseDown(p,MouseButton.Left);w.MouseUp(p,MouseButton.Left);Pump();
    }
    static void Type(Window w,TextBox t,string value)
    {
        Click(w,t);t.SelectAll();w.KeyTextInput(value);Pump();
    }
    static bool InBounds(Window w,Control c)
    {
        var p=c.TranslatePoint(new Point(0,0),w);
        return p.HasValue&&c.Bounds.Width>0&&c.Bounds.Height>0&&p.Value.X>=-1&&p.Value.Y>=-1&&
               p.Value.X+c.Bounds.Width<=w.ClientSize.Width+1&&p.Value.Y+c.Bounds.Height<=w.ClientSize.Height+1;
    }
    static void QueryAndLayout()
    {
        var w=new MainWindow{Width=1080,Height=700}; w.Show();Pump();
        foreach(var (width,height) in new[]{(1080,700),(1280,720),(1920,1080)})
        {w.Width=width;w.Height=height;Pump();foreach(string t in new[]{"新建 ESP32 工程","新建 STM32 工程","打开 ESP32 工程","导入原理图快照 JSON…"})Check(InBounds(w,Btn(w,t)),$"welcome primary action reachable {width}x{height}: {t}");}
        w.Width=1080;w.Height=700;Pump();var timer=Stopwatch.StartNew();Click(w,Btn(w,"新建 ESP32 工程"));
        Console.WriteLine($"Picker construction and first render {timer.ElapsedMilliseconds} ms.");
        var query=All<TextBox>(w).Single(t=>t.Watermark?.Contains("搜索芯片")==true);
        var start=Btn(w,"开始配置");
        Check(!start.IsEffectivelyEnabled,"unselected target cannot start");
        Type(w,query,"esp32-s3");var s3=Btn(w,"选择芯片 ESP32-S3");Click(w,s3);
        var packages=PackageCatalog.ForTarget("esp32s3");var a=packages[0];
        var b=packages.Last(p=>p.Name!=a.Name && !a.Name.Contains(p.Name,StringComparison.OrdinalIgnoreCase));
        var byKeyboard=Btn(w,"选择封装 "+a.Name);
        byKeyboard.BringIntoView();Pump();byKeyboard.Focus();
        w.KeyPressQwerty(PhysicalKey.Space,RawInputModifiers.None);w.KeyReleaseQwerty(PhysicalKey.Space,RawInputModifiers.None);Pump();
        Check(ReferenceEquals(Btn(w,"选择封装 "+a.Name),byKeyboard)&&byKeyboard.IsFocused,"keyboard package selection preserves focus and tab position");
        var pio=All<RadioButton>(w).First(r=>r.Content as string=="PlatformIO");Click(w,pio);
        Check(start.IsEffectivelyEnabled,"valid package and PlatformIO can start");
        Type(w,query,b.Name.ToLowerInvariant());
        var packageButtons=All<Button>(w).Select(x=>AutomationProperties.GetName(x)??"").Where(x=>x.StartsWith("选择封装 ")).ToArray();
        Check(packageButtons.Length>0&&packageButtons[0]=="选择封装 "+b.Name,"changing query brings matching package to first row");
        var summary=All<TextBlock>(w).Select(x=>x.Text??"").FirstOrDefault(x=>x.Contains(" · PlatformIO"))??"";
        Check(!start.IsEffectivelyEnabled||summary.Contains(b.Name,StringComparison.OrdinalIgnoreCase),"old package cannot be created after exact different package search");
        Check(InBounds(w,start),"start action remains physically reachable at minimum size");
        Type(w,query,"__qa_no_model__");Check(!start.IsEffectivelyEnabled,"zero search results cannot start a stale target");
        Check(!All<Button>(w).Any(bx=>(AutomationProperties.GetName(bx)??"").StartsWith("选择封装 ")),"zero-result search clears stale package details");
        Type(w,query,"esp32-c3");Check(!start.IsEffectivelyEnabled,"different family query cannot create filtered-out S3");
        query.Focus();w.KeyPressQwerty(PhysicalKey.Enter,RawInputModifiers.None);Pump();
        Check(All<Button>(w).Any(bx=>(AutomationProperties.GetName(bx)??"").StartsWith("选择封装 ESP32-C3")),"Enter selects an unambiguous chip family without pointer");
        Type(w,query,"ESp32-S3");Click(w,Btn(w,"选择芯片 ESP32-S3"));Click(w,Btn(w,"选择封装 "+a.Name));
        Click(w,All<RadioButton>(w).First(r=>r.Content as string=="PlatformIO"));Click(w,start);
        Check(w.HasProject,"real picker starts actual ESP workspace");TestNav(w);
    }
    static void TestNav(MainWindow w)
    {
        foreach(var (wi,he) in new[]{(1080,700),(1280,720),(1920,1080)})
        {
            w.Width=wi;w.Height=he;Pump();
            foreach(var (nav,marker) in new[]{("引脚与配置",""),("时钟配置",""),("工程管理","工程设置"),("工具","配置检查"),("电源配置",""),("组件管理",""),("开发与验证","")})
            {
                var b=Btn(w,nav);Check(InBounds(w,b),$"navigation {nav} reachable {wi}x{he}");Click(w,b);
                if(marker.Length>0)Check(All<TextBlock>(w).Any(t=>t.Text==marker),$"{nav} opens actual {marker} panel");
            }
        }
        var dir=Path.Combine(Path.GetTempPath(),"SECubemx-UX-"+Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {var path=Path.Combine(dir,"中文 project.espmx");ProjectStore.Save(new ProjectConfig{Name="Test_工程_A",Target="esp32s3",PackageId=PackageCatalog.ForTarget("esp32s3")[0].Id},path);
         w.OpenProject(path);Pump();Check(w.Title?.Contains("Test_工程_A")==true&&!w.IsDirty,"opening unicode project path loads correct clean title");
         Click(w,Btn(w,"保存"));Pump();var saved=ProjectStore.Load(path);
         Check(saved.Target=="esp32s3"&&saved.Name=="Test_工程_A","save button writes correct target and mixed-language name");
         TestClockKeyboard(w,path);w.OpenProject(path);TestPower(w,path);TestClockFamilies(w,path);TestRejectedOpenKeepsSession(w,path);CheckExternalEditsDontDiscardClock(w,path);w.Close();Pump();}
        finally{if(Directory.Exists(dir))Directory.Delete(dir,true);}
    }
    static void TestRejectedOpenKeepsSession(MainWindow w,string file)
    {
        var prior=new ProjectConfig{Name="Uncommitted_原工程",Target="esp32s3",CpuFrequencyMHz=240,PackageId=PackageCatalog.ForTarget("esp32s3")[0].Id};
        ProjectStore.Save(prior,file);w.OpenProject(file);Pump();Click(w,Btn(w,"时钟配置"));
        TextBox Cpu()=>All<TextBox>(w).Single(t=>AutomationProperties.GetAutomationId(t)=="EspClockCpuMHz");
        Type(w,Cpu(),"160"); // Still an unapplied draft; opening bad data should not discard it.
        Click(w,Btn(w,"＋ 新建"));Pump();
        var cancelDialog=w.OwnedWindows.OfType<Window>().FirstOrDefault(dialog=>dialog.Title=="新建工程");
        Check(cancelDialog is not null,"New asks before discarding an unapplied edit in a previously saved project");
        if(cancelDialog is not null)
        {
            Click(cancelDialog,Btn(cancelDialog,"取消"));Pump();
            Check(w.HasProject&&Cpu().Text=="160","canceling New keeps the pending value and current workspace");
        }
        else
        {
            w.OpenProject(file);Pump();Click(w,Btn(w,"时钟配置"));Type(w,Cpu(),"160");
        }
        var temp=Path.Combine(Path.GetDirectoryName(file)!,"bad-null.espmx");
        const string invalid="""{"Name":"broken","Pins":null}""";File.WriteAllText(temp,invalid);
        try{w.OpenProject(temp);Check(false,"structurally damaged input is rejected before changing the active project");}
        catch(InvalidDataException error){Check(error.Message.Contains("Pins",StringComparison.OrdinalIgnoreCase),"bad structure reports its field path");}
        Pump();
        Check(w.Title?.Contains(prior.Name)==true && w.IsDirty,"failed open preserves current project and pending edit");
        if(All<TextBox>(w).Any(t=>AutomationProperties.GetAutomationId(t)=="EspClockCpuMHz"))Check(Cpu().Text=="160","failed open preserves pending clock text");
        Click(w,Btn(w,"保存"));Check(ProjectStore.Load(file).CpuFrequencyMHz==160&&File.ReadAllText(temp)==invalid,
            "saving after rejected open writes previous project and never overwrites rejected file");
    }

    static void CheckExternalEditsDontDiscardClock(MainWindow w,string file)
    {
        const string patch="""{"options":{"cpuFrequencyMHz":80}}""";
        var package=PackageCatalog.ForTarget("esp32s3").First(p=>p.HasVerifiedPinout);
        var model=new ProjectConfig{Name="SyntheticGuardProject",Target="esp32s3",CpuFrequencyMHz=240,
            PackageId=package.Id,Framework=ProjectFrameworks.PlatformIO,
            FlashSizeMb=package.IntegratedFlashMb>0?package.IntegratedFlashMb:4,
            EnablePsram=package.IntegratedPsramMb>0,OctalMemory=package.OctalMemoryRequired,
            SchematicSync=new(){ProjectId="qa_disposable",SchematicUuid="qa_synthetic",Target="esp32s3",PackageId=package.Id}};
        ProjectStore.Save(model,file);w.OpenProject(file);Pump();Click(w,Btn(w,"时钟配置"));
        using var cancel=new CancellationTokenSource();
        var flags=System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.Instance;
        var ai=w.GetType().GetMethod("ExecuteAiToolAsync",flags)!;
        AiProjectResult Tool(string name,string json)
        {
            var task=(Task<AiProjectResult>)ai.Invoke(w,[new AiToolCall("qa-local",name,json),cancel.Token])!;
            var deadline=Stopwatch.StartNew();
            while(!task.IsCompleted&&deadline.Elapsed.TotalSeconds<3){Pump();Thread.Sleep(5);}
            if(!task.IsCompleted)throw new TimeoutException(name);Pump();return task.GetAwaiter().GetResult();
        }
        TextBox Cpu()=>All<TextBox>(w).Single(t=>AutomationProperties.GetAutomationId(t)=="EspClockCpuMHz");
        string Feedback()=>All<TextBlock>(w).Single(t=>AutomationProperties.GetAutomationId(t)=="EspClockFeedback").Text??"";
        var expected=AiProjectTools.Execute("apply_configuration",patch,model);
        Check(expected.Ok&&expected.ChangedProject?.CpuFrequencyMHz==80,"synthetic assistant edits are valid before draft guard");
        var originalBytes=File.ReadAllBytes(file);
        Type(w,Cpu(),"160");
        var read=Tool("get_project","{}");
        Check(read.Ok&&Cpu().Text=="160"&&w.IsDirty,"read-only local assistant query leaves the pending draft intact");
        var blocked=Tool("apply_configuration",patch);
        Check(!blocked.Ok&&blocked.Message.Contains("未应用")&&Cpu().Text=="160","local assistant write is blocked and draft remains");
        // Ensure the actual guard exists and stops before any EDA service/connector I/O.
        var guard=w.GetType().GetMethod("ClockDraftAllowsReplacement",flags)!;
        bool blockedBeforeIo=!(bool)guard.Invoke(w,["同步原理图"])!;
        Check(blockedBeforeIo,"EDA update guard rejects before source I/O");
        if(!blockedBeforeIo)throw new Exception("Won't invoke EDA when draft guard did not block");
        var update=w.GetType().GetMethod("UpdateFromEasyEdaAsync",flags)!;
        var updateTask=(Task)update.Invoke(w,null)!;
        Pump();
        Console.WriteLine($"EDA guard details: completed={updateTask.IsCompletedSuccessfully}; feedback={Feedback()}; cpu={Cpu().Text}; status="+string.Join(" | ",All<TextBlock>(w).Where(t=>t.Text?.Contains("时钟树有")??false).Select(t=>t.Text)));
        Check(updateTask.IsCompletedSuccessfully&&Feedback().Contains("同步原理图")&&Cpu().Text=="160",
            "linked synthetic EDA incremental update returns before connector I/O and preserves draft");
        Check(File.ReadAllBytes(file).SequenceEqual(originalBytes),"blocked external operations leave the prior project file unchanged");
        Click(w,All<Button>(w).Single(t=>AutomationProperties.GetAutomationId(t)=="EspClockRevert"));
        Check(Cpu().Text=="240"&&(bool)guard.Invoke(w,["同步原理图"])!,"EDA write precondition clears after explicit revert (no live EDA called)");
        var applied=Tool("apply_configuration",patch);
        Check(applied.Ok&&applied.ChangedProject?.CpuFrequencyMHz==80&&Cpu().Text=="80","after revert, the same valid local assistant edit succeeds");
        // At least one committed change now exists, so undo/redo genuinely have work to do.
        Type(w,Cpu(),"160");
        Click(w,Btn(w,"撤销"));
        Check(Cpu().Text=="160"&&w.IsDirty,"toolbar Undo refuses to discard a pending clock input");
        var refusedUndo=Tool("workspace_action", """{"action":"undo"}""");
        Check(!refusedUndo.Ok&&Cpu().Text=="160","assistant Undo reports refusal and preserves draft");
        Click(w,All<Button>(w).Single(t=>AutomationProperties.GetAutomationId(t)=="EspClockRevert"));
        Check(Tool("workspace_action", """{"action":"undo"}""").Ok&&Cpu().Text=="240","assistant Undo succeeds only after explicit draft dismissal");
        Type(w,Cpu(),"160");
        Click(w,Btn(w,"重做"));
        Check(Cpu().Text=="160"&&w.IsDirty,"toolbar Redo refuses to discard pending clock input");
        var refusedRedo=Tool("workspace_action", """{"action":"redo"}""");
        Check(!refusedRedo.Ok&&Cpu().Text=="160","assistant Redo reports refusal and preserves draft");
        Click(w,All<Button>(w).Single(t=>AutomationProperties.GetAutomationId(t)=="EspClockRevert"));
        Check(Tool("workspace_action", """{"action":"redo"}""").Ok&&Cpu().Text=="80","assistant Redo succeeds only after explicit draft dismissal");
        Click(w,Btn(w,"保存"));
        Check(ProjectStore.Load(file).CpuFrequencyMHz==80&&ProjectStore.Load(file).SchematicSync?.ProjectId=="qa_disposable",
            "saved successful synthetic update retains schematic association");
    }


    static void TestClockFamilies(MainWindow w,string file)
    {
        TextBox? Input(string id)=>All<TextBox>(w).FirstOrDefault(t=>AutomationProperties.GetAutomationId(t)==id);
        foreach(string family in new[]{"esp32s3","esp32c5","esp32p4"})
        {
            var cfg=new ProjectConfig{Name="Clock_"+family,Target=family,PackageId=PackageCatalog.ForTarget(family)[0].Id,
                CpuFrequencyMHz=ChipCatalog.Get(family).CpuFrequenciesMHz.Max()};
            ProjectStore.Save(cfg,file);w.OpenProject(file);Pump();Click(w,Btn(w,"时钟配置"));
            if(family is "esp32s3" or "esp32c5")
                Check(Input("EspClockXtalMHz")==null,family+" fixed/SDK automatic XTAL is output, not an arbitrary editable target");
            var fast=Input("EspClockRtcFastSource");
            Check(family=="esp32s3"?fast==null:fast!=null,family+" RTC fast source editability matches target support");
            if(family=="esp32c5"&&fast!=null)
            {
                Type(w,fast,"XTAL");Click(w,Btn(w,"保存"));w.OpenProject(file);Pump();Click(w,Btn(w,"时钟配置"));
                Check(Input("EspClockRtcFastSource")?.Text=="主晶振"
                    && ProjectStore.Load(file).Kconfig.GetValueOrDefault("CONFIG_RTC_FAST_CLK_SRC_XTAL")=="y",
                    "C5 typed RTC_FAST XTAL persisted and is displayed after reopening");
            }
        }
    }

    static void TestPower(MainWindow w,string file)
    {
        Click(w,Btn(w,"电源配置"));
        TextBox Label(string name) =>
            (All<TextBlock>(w).Single(x=>x.Text==name).GetVisualParent() as StackPanel)?.Children.OfType<TextBox>().Single()
            ?? throw new InvalidOperationException("Missing power estimate field: "+name);
        string active="运行电流 (mA)",sleep="休眠电流 (mA)",duty="运行占比 (%)",cap="电池容量 (mAh)";
        Type(w,Label(active),"100");Type(w,Label(sleep),"0.01");Type(w,Label(duty),"10");Type(w,Label(cap),"1000");
        Click(w,Btn(w,"计算并保存"));
        Check(All<TextBlock>(w).Any(t=>t.Text=="10.009 mA"),"power UI calculates 10.009 mA average");
        Click(w,Btn(w,"保存")); w.OpenProject(file);Pump(); Click(w,Btn(w,"电源配置"));
        Check(Label(active).Text=="100"&&Label(sleep).Text=="0.01"&&Label(duty).Text=="10"&&Label(cap).Text=="1000","four power values survive save and reopen");
        Type(w,Label(duty),"101");Click(w,Btn(w,"计算并保存"));Click(w,Btn(w,"保存"));
        Check(ProjectStore.Load(file).Power.DutyPercent==10,"invalid duty >100 does not change stored estimate");
        w.OpenProject(file);Pump();
    }

    static void TestClockKeyboard(MainWindow w,string file)
    {
        Click(w,Btn(w,"时钟配置"));
        TextBox Cpu()=>All<TextBox>(w).Single(t=>AutomationProperties.GetAutomationId(t)=="EspClockCpuMHz");
        string Feedback()=>All<TextBlock>(w).Single(t=>AutomationProperties.GetAutomationId(t)=="EspClockFeedback").Text??"";
        Type(w,Cpu(),"123");w.KeyPressQwerty(PhysicalKey.Enter,RawInputModifiers.None);Pump();
        Check(Feedback().Contains("支持")||Feedback().Contains("有效"),"Enter on unsupported CPU gives inline feedback");
        w.KeyPressQwerty(PhysicalKey.Escape,RawInputModifiers.None);Pump();Check(Cpu().Text=="240","Escape restores the original field value");
        Type(w,Cpu(),"１６０ MHz");w.KeyPressQwerty(PhysicalKey.Enter,RawInputModifiers.None);Pump();
        Check(Cpu().Text=="160","Enter commits a valid full-width value and normalizes display");
        Check(Cpu().IsFocused,"pressing Enter keeps keyboard focus in the normalized clock field");
        Type(w,Cpu(),"80");w.KeyPressQwerty(PhysicalKey.S,RawInputModifiers.Control);Pump();
        Check(ProjectStore.Load(file).CpuFrequencyMHz==80,"Ctrl+S while typing validates and saves the pending value");
        Type(w,Cpu(),"123");w.KeyPressQwerty(PhysicalKey.S,RawInputModifiers.Control);Pump();
        Check(ProjectStore.Load(file).CpuFrequencyMHz==80&&Feedback().Length>0,"Ctrl+S on invalid value preserves previous project");
        Click(w,All<Button>(w).Single(t=>AutomationProperties.GetAutomationId(t)=="EspClockRevert"));
    }

    [STAThread] static int Main()
    {
        try{AppBuilder.Configure<App>().UseSkia().UseHeadless(new AvaloniaHeadlessPlatformOptions{UseHeadlessDrawing=false}).SetupWithoutStarting();QueryAndLayout();}
        catch(Exception e){Console.Error.WriteLine(e);return 2;}
        Console.WriteLine($"{checks-failures.Count}/{checks} UX checks passed");return failures.Count==0?0:1;
    }
}
