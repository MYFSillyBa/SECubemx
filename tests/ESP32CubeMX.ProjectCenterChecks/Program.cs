using System.Diagnostics;
using System.Reflection;
using System.Text;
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
    private static readonly BindingFlags Flags=BindingFlags.Instance|BindingFlags.NonPublic|BindingFlags.Public;
    private static int checks,failures;
    private static void Check(bool condition,string label)
    {
        checks++;if(!condition)failures++;
        Console.WriteLine((condition?"PASS: ":"FAIL: ")+label);
    }
    private static void Pump(){Dispatcher.UIThread.RunJobs();AvaloniaHeadlessPlatform.ForceRenderTimerTick();Dispatcher.UIThread.RunJobs();}
    private static void Wait(Func<bool> predicate)
    {
        var timer=Stopwatch.StartNew();
        while(!predicate()&&timer.Elapsed.TotalSeconds<20){Pump();Thread.Sleep(15);}
        if(!predicate())throw new TimeoutException("UI action did not complete.");
        Pump();
    }
    private static IEnumerable<T> Visible<T>(Window w) where T:Control=>w.GetVisualDescendants().OfType<T>().Where(c=>c.IsEffectivelyVisible);
    private static Button Find(Window w,string label)=>Visible<Button>(w).Single(b=>b.Content as string==label);
    private static Button Named(Window w,string label)=>Visible<Button>(w).Single(b=>AutomationProperties.GetName(b)==label);
    private static Button ById(Window w,string id)=>Visible<Button>(w).Single(b=>AutomationProperties.GetAutomationId(b)==id);
    private static string TreeHash(string root)=>string.Join("\n",Directory.EnumerateFiles(root,"*",SearchOption.AllDirectories).OrderBy(f=>f,StringComparer.Ordinal).Select(f=>Path.GetRelativePath(root,f)+":"+Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(File.ReadAllBytes(f)))));
    private static void Click(Window w,Control c)
    {
        c.BringIntoView();Pump();
        var point=c.TranslatePoint(new Point(c.Bounds.Width/2,c.Bounds.Height/2),w)??throw new Exception("Control detached.");
        w.MouseMove(point);w.MouseDown(point,MouseButton.Left);w.MouseUp(point,MouseButton.Left);Pump();
    }
    private static T Field<T>(MainWindow w,string field)=>(T)typeof(MainWindow).GetField(field,Flags)!.GetValue(w)!;
    private static object? Call(MainWindow w,string method,params object[] args)=>typeof(MainWindow).GetMethod(method,Flags)!.Invoke(w,args);
    private static Window Dialog(MainWindow w,string title){Wait(()=>w.OwnedWindows.Any(d=>d.IsVisible&&d.Title==title));return w.OwnedWindows.Single(d=>d.IsVisible&&d.Title==title);}
    [STAThread]
    private static int Main(string[] args)
    {
        try
        {
            if(args.Length!=2||!Path.IsPathFullyQualified(args[0])||!File.Exists(Path.Combine(args[1],"tools","idf.py")))throw new ArgumentException("Provide absolute output root and an installed ESP-IDF path.");
            string dir=Path.Combine(args[0],"center-"+Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            var history=Path.Combine(dir,"history.json");
            Environment.SetEnvironmentVariable("SECUBEMX_RECENT_PROJECTS_FILE",history);
            var store=RecentProjectStore.Default;
            string a=Path.Combine(dir,"真实工程.espmx"),b=Path.Combine(dir,"copy.espmx"),legacy=Path.Combine(dir,"legacy.stmx");
            ProjectStore.Save(new(){Name="CenterProject",Target="esp32s3"},a);
            string initial=File.ReadAllText(a);
            File.WriteAllText(a,initial,new UTF8Encoding(true));
            var loaded=ProjectStore.LoadVersioned(a);
            Check(loaded.Project.Name=="CenterProject"&&loaded.Fingerprint==ProjectStore.Fingerprint(a),"BOM-aware loading fingerprints exact on-disk bytes");
            loaded.Project.Name="Second";
            string? next=ProjectStore.SaveVersioned(loaded.Project,a,loaded.Fingerprint);
            Check(next!=null&&next==ProjectStore.Fingerprint(a)&&ProjectStore.Load(a).Name=="Second","guarded save of unchanged disk returns real written fingerprint");
            File.WriteAllText(a,initial+"\n");
            var outside=File.ReadAllBytes(a);
            Check(ProjectStore.SaveVersioned(loaded.Project,a,next)==null&&File.ReadAllBytes(a).SequenceEqual(outside),"concurrent external file change blocks replacement");
            Check(ProjectStore.SaveVersioned(loaded.Project,b,next)==null&&!File.Exists(b),"missing bound file is not silently recreated");
            File.WriteAllText(legacy,"fixture");
            Check(store.Remember(a,ProjectHistoryKind.Esp32,"first")&&store.Remember(legacy,ProjectHistoryKind.Stm32,"legacy")&&store.Remember(a,ProjectHistoryKind.Esp32,"last"),"records only recognized files");
            Check(store.Read().Count==2&&store.Read()[0].Path==a&&store.Read()[0].Name=="last","MRU order and duplicate suppression");
            Check(!store.Remember(a,ProjectHistoryKind.Stm32)&&!store.Remember("relative.espmx",ProjectHistoryKind.Esp32)&&!store.Remember(b,ProjectHistoryKind.Esp32),"invalid formats, relative and missing paths rejected");
            Check(store.Remove(legacy)&&File.Exists(legacy)&&store.Read().Count==1,"history removal preserves project bytes");
            for(int i=0;i<15;i++){var item=Path.Combine(dir,$"fixture-{i}.espmx");File.WriteAllText(item,initial);store.Remember(item,ProjectHistoryKind.Esp32);}
            Check(store.Read().Count==12&&store.Read()[0].Name=="fixture-14","bounded history of 12 most recent projects");
            Check(store.Clear()&&store.Read().Count==0&&File.Exists(a)&&File.Exists(legacy),"clearing history never deletes projects");
            File.WriteAllText(history,"{invalid");
            Check(store.Read().Count==0,"corrupt local metadata does not prevent workbench");
            store.Clear();

            AppBuilder.Configure<App>().UseSkia().UseHeadless(new AvaloniaHeadlessPlatformOptions{UseHeadlessDrawing=false}).SetupWithoutStarting();
            var w=new MainWindow{Width=1080,Height=700};
            w.Show();Pump();
            using(var image=w.CaptureRenderedFrame()!)image.Save(Path.Combine(dir,"center-empty.png"));
            string[] entries=["新建 ESP32 工程","打开 ESP32 工程","新建 STM32 工程","打开 STM32 工程（.stmx / .ioc）…","从嘉立创EDA导入","导入原理图快照 JSON…"];
            Check(entries.All(e=>Visible<Button>(w).Any(c=>c.Content as string==e&&c.Bounds.Width>20&&c.Bounds.Height>10)),"all prior actions exist at minimum window size");
            Check(Visible<TextBlock>(w).Any(c=>c.Text=="暂无最近工程"),"history empty state rendered");
            w.OpenProject(a);Pump();
            Check(w.HasProject&&!w.IsDirty&&store.Read().Single().Path==a,"real ESP open records project only after parse");
            var p=Field<ProjectConfig>(w,"project");
            p.Name="LocalPending";Call(w,"bjybg");Pump();
            ProjectStore.Save(new(){Name="ExternallyChanged",Target="esp32s3"},a);
            outside=File.ReadAllBytes(a);
            Click(w,Find(w,"保存"));var conflict=Dialog(w,"原工程已发生外部变化");
            Click(conflict,Find(conflict,"取消"));Wait(()=>!w.OwnedWindows.Any(d=>d.IsVisible));
            Check(w.IsDirty&&Field<ProjectConfig>(w,"project").Name=="LocalPending"&&File.ReadAllBytes(a).SequenceEqual(outside),"click Save detects external edit; Cancel preserves local edits and disk");
            Check((bool)Call(w,"TrySaveProjectToPath",b)!&&ProjectStore.Load(b).Name=="LocalPending"&&File.ReadAllBytes(a).SequenceEqual(outside)&&!w.IsDirty,"same Save-As write path saves only independent copy");
            Check(store.Read().First().Path==b&&Field<string?>(w,"generatedDirectory")==null,"copy moves history and clears old generated output binding");
            p.Name="RetainedDraft";Call(w,"bjybg");Pump();
            Click(w,Find(w,"＋ 新建"));var question=Dialog(w,"新建工程");
            Click(question,Find(question,"取消"));Wait(()=>!w.OwnedWindows.Any(d=>d.IsVisible));
            Check(w.HasProject&&ReferenceEquals(p,Field<ProjectConfig>(w,"project"))&&w.IsDirty,"cancel new-project prompt preserves current object and dirty state");
            Click(w,Find(w,"＋ 新建"));question=Dialog(w,"新建工程");
            Click(question,Find(question,"不保存"));Wait(()=>Visible<Button>(w).Any(c=>c.Content as string=="返回"));
            Click(w,Find(w,"返回"));Wait(()=>w.HasProject);
            Check(ReferenceEquals(p,Field<ProjectConfig>(w,"project"))&&p.Name=="RetainedDraft"&&w.IsDirty&&Field<string>(w,"projectFile")==b,"cancel chip picker returns active project with pending edits");
            Click(w,Find(w,"撤销"));Pump();
            Check(!w.IsDirty&&Field<ProjectConfig>(w,"project").Name=="LocalPending","undo stack retained after picker cancellation");
            Click(w,Find(w,"工程中心"));Wait(()=>!w.HasProject);
            Check(Visible<TextBlock>(w).Any(c=>c.Text=="最近工程"),"toolbar returns to project center");
            using(var image=w.CaptureRenderedFrame()!)image.Save(Path.Combine(dir,"center-recent.png"));
            Click(w,Named(w,"打开最近工程 LocalPending"));Wait(()=>w.HasProject);
            Check(Field<ProjectConfig>(w,"project").Name=="LocalPending"&&Field<string>(w,"projectFile")==b,"real recent open loads saved ESP project");
            Click(w,Find(w,"工程中心"));Wait(()=>!w.HasProject);
            Click(w,Named(w,"移除最近工程 LocalPending"));Wait(()=>store.Read().All(c=>c.Path!=b));
            Check(File.Exists(b)&&ProjectStore.Load(b).Name=="LocalPending","recent remove button only removes metadata");
            Click(w,Find(w,"清空记录"));var clear=Dialog(w,"清空最近工程记录");
            Click(clear,Find(clear,"取消"));Wait(()=>!w.OwnedWindows.Any(d=>d.IsVisible));
            Check(store.Read().Count==1,"cancel clear leaves recent files listed");
            Click(w,Find(w,"清空记录"));clear=Dialog(w,"清空最近工程记录");
            Click(clear,Find(clear,"确认"));Wait(()=>store.Read().Count==0);
            Check(File.Exists(a)&&File.Exists(b)&&Visible<TextBlock>(w).Any(c=>c.Text=="暂无最近工程"),"confirmed clear empties metadata only");
            // Existing generated output is bound to its saved configuration. A successful
            // regeneration must report success; an externally changed one must not touch output.
            string output=Path.Combine(dir,"generated");
            ProjectGenerator.Generate(new(){Name="RegenCenter",Target="esp32s3",SdkPath=args[1]},output);
            string generatedConfig=Path.Combine(output,"project.espmx");
            w.OpenProject(generatedConfig);Pump();
            var regen=(Task<bool>)Call(w,"GenerateProjectAsync")!;
            var planWindow=Dialog(w,"生成预检");
            Click(planWindow,ById(planWindow,"GenerationPlanApply"));
            Wait(()=>regen.IsCompleted);
            Check(regen.IsCompletedSuccessfully&&regen.Result&&File.Exists(Path.Combine(output,"CMakeLists.txt")),"real current generation result reports successful regeneration");
            // A valid unapplied clock draft is a candidate only until the user accepts
            // and the exact generation transaction succeeds.
            Click(w,Find(w,"时钟配置"));
            TextBox Cpu()=>Visible<TextBox>(w).Single(t=>AutomationProperties.GetAutomationId(t)=="EspClockCpuMHz");
            Cpu().Text="160 MHz";Pump();
            string beforePlan=TreeHash(output);
            regen=(Task<bool>)Call(w,"GenerateProjectAsync")!;
            planWindow=Dialog(w,"生成预检");
            Check(Field<ProjectConfig>(w,"project").CpuFrequencyMHz==240&&Cpu().Text=="160 MHz"&&TreeHash(output)==beforePlan,
                "generation preview is read-only and shows a candidate without applying clock draft");
            Click(planWindow,ById(planWindow,"GenerationPlanCancel"));Wait(()=>regen.IsCompleted);
            Check(regen.IsCompletedSuccessfully&&!regen.Result&&w.IsDirty&&Cpu().Text=="160 MHz"&&TreeHash(output)==beforePlan,
                "cancel leaves the original output and pending clock draft intact");
            regen=(Task<bool>)Call(w,"GenerateProjectAsync")!;
            planWindow=Dialog(w,"生成预检");
            string defaults=Path.Combine(output,"sdkconfig.defaults");
            byte[] oldDefaults=File.ReadAllBytes(defaults);
            File.AppendAllText(defaults,"\n# external editor change during preview\n");
            string changedTree=TreeHash(output);
            Click(planWindow,ById(planWindow,"GenerationPlanApply"));Wait(()=>regen.IsCompleted);
            Check(regen.IsCompletedSuccessfully&&!regen.Result&&w.IsDirty&&Cpu().Text=="160 MHz"&&TreeHash(output)==changedTree,
                "external file edit during preview is detected and no output or draft is overwritten");
            File.WriteAllBytes(defaults,oldDefaults);
            regen=(Task<bool>)Call(w,"GenerateProjectAsync")!;
            planWindow=Dialog(w,"生成预检");Click(planWindow,ById(planWindow,"GenerationPlanApply"));Wait(()=>regen.IsCompleted);
            Check(regen.IsCompletedSuccessfully&&regen.Result&&!w.IsDirty&&ProjectStore.Load(generatedConfig).CpuFrequencyMHz==160,
                "confirmed fresh plan writes and commits the same validated clock candidate");
            var external=ProjectStore.Load(generatedConfig);external.Name="ExternallyChangedGenerated";
            ProjectStore.Save(external,generatedConfig);
            byte[] externalBytes=File.ReadAllBytes(generatedConfig);
            string cmake=File.ReadAllText(Path.Combine(output,"CMakeLists.txt"));
            var pending=Field<ProjectConfig>(w,"project");pending.Name="LocalGenerated";Call(w,"bjybg");Pump();
            regen=(Task<bool>)Call(w,"GenerateProjectAsync")!;
            Wait(()=>regen.IsCompleted);
            Check(regen.IsCompletedSuccessfully&&!regen.Result&&w.IsDirty&&File.ReadAllBytes(generatedConfig).SequenceEqual(externalBytes)&&File.ReadAllText(Path.Combine(output,"CMakeLists.txt"))==cmake,
                "real generation detects external configuration edit and preserves output and local edit");
            w.OpenProject(generatedConfig);Pump();
            w.Close();Pump();
            Console.WriteLine($"{checks-failures}/{checks} Project Center checks passed; {dir}");
            return failures==0?0:1;
        }
        catch(Exception e){Console.Error.WriteLine(e);return 2;}
    }
}
