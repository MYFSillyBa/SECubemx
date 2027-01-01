using System.Reflection;
using System.Security.Cryptography;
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
    private static int count;
    private static void Check(bool ok,string name)
    { if(!ok)throw new Exception(name);Console.WriteLine("PASS "+(++count)+": "+name); }
    private static Dictionary<string,string> Tree(string root)=>Directory.Exists(root)?Directory.EnumerateFiles(root,"*",SearchOption.AllDirectories)
        .ToDictionary(p=>Path.GetRelativePath(root,p),p=>Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(p)))):[];
    private static bool Same(Dictionary<string,string> a,Dictionary<string,string> b)=>a.Count==b.Count&&a.All(p=>b.TryGetValue(p.Key,out var hash)&&hash==p.Value);
    private static bool Entry(GenerationPlan plan,string file,GenerationOperation operation)=>plan.Entries.Any(x=>x.Path==file&&x.Operation==operation);
    private static void Reject(Action run,string name)
    {
        try{run();}catch(Exception error) when(error is IOException or InvalidOperationException or InvalidDataException)
        {Check(true,name);return;}
        throw new Exception("Expected rejection: "+name);
    }
    private static void Pump(){Dispatcher.UIThread.RunJobs();AvaloniaHeadlessPlatform.ForceRenderTimerTick();Dispatcher.UIThread.RunJobs();}
    private static void Wait(Func<bool> condition,string name)
    {
        var deadline=DateTime.UtcNow.AddSeconds(15);
        while(!condition()&&DateTime.UtcNow<deadline){Pump();using var tick=new CancellationTokenSource(20);Dispatcher.UIThread.MainLoop(tick.Token);}
        if(!condition())throw new TimeoutException(name);
    }
    [STAThread]
    private static int Main(string[] args)
    {
        if(args.Length!=1){Console.Error.WriteLine("Usage: GenerationPlanChecks <scratch directory>");return 2;}
        var root=Path.Combine(Path.GetFullPath(args[0]),"generation-plan-"+Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        string sdk=Path.Combine(root,"fake-idf"),cmake=Path.Combine(sdk,"tools","cmake");
        Directory.CreateDirectory(cmake);
        File.WriteAllText(Path.Combine(sdk,"tools","idf.py"),"# Fixture, not executed.");
        File.WriteAllText(Path.Combine(cmake,"version.cmake"),"set(IDF_VERSION_MAJOR 5)\nset(IDF_VERSION_MINOR 5)\nset(IDF_VERSION_PATCH 4)\n");
        ProjectConfig Project()=>new(){Name="PlanChecks",Target="esp32s3",PackageId=PackageCatalog.ForTarget("esp32s3")[0].Id,SdkPath=sdk,CpuFrequencyMHz=240};
        var p=Project();string output=Path.Combine(root,"new-output");
        var plan=ProjectGenerator.Plan(p,output);
        Check(plan.CanExecute&&plan.Entries.Count>0&&plan.Entries.All(e=>e.Operation==GenerationOperation.Create)&&!Directory.Exists(output),"fresh plan describes real files without creating the destination");
        AppBuilder.Configure<App>().UseSkia().UseHeadless(new AvaloniaHeadlessPlatformOptions{UseHeadlessDrawing=false}).SetupWithoutStarting();
        var owner=new Window{Width=1200,Height=850,Content=new TextBlock{Text="Test workspace"}};owner.Show();Pump();
        var windowType=typeof(MainWindow).Assembly.GetType("ESP32CubeMX.Desktop.GenerationPlanWindow",true)!;
        var confirmMethod=windowType.GetMethod("ConfirmAsync",BindingFlags.Static|BindingFlags.NonPublic)!;
        Window Dialog(GenerationPlan preview,out Task<bool> result)
        {
            result=(Task<bool>)confirmMethod.Invoke(null,new object[]{owner,preview})!;
            Wait(()=>owner.OwnedWindows.Any(w=>w.IsVisible&&w.Title=="生成预检"),"open real preflight window");
            Pump();return owner.OwnedWindows.Single(w=>w.IsVisible&&w.Title=="生成预检");
        }
        Button Button(Window window,string id)=>window.GetVisualDescendants().OfType<Button>().Single(x=>AutomationProperties.GetAutomationId(x)==id);
        void Click(Window w,Button b)
        {
            b.BringIntoView();Pump();
            var center=b.TranslatePoint(new Point(b.Bounds.Width/2,b.Bounds.Height/2),w)!.Value;
            w.MouseMove(center);w.MouseDown(center,MouseButton.Left);w.MouseUp(center,MouseButton.Left);Pump();
        }
        bool Result(Task<bool> t){Wait(()=>t.IsCompleted,"dialog completion");return t.GetAwaiter().GetResult();}
        var w=Dialog(plan,out var task);
        Check(w.GetVisualDescendants().OfType<SelectableTextBlock>().Any(t=>t.Text=="project.espmx"),"real window lists planned project configuration path");
        using(var frame=w.CaptureRenderedFrame())frame!.Save(Path.Combine(root,"preflight-new.png"));
        Click(w,Button(w,"GenerationPlanCancel"));Check(!Result(task)&&!Directory.Exists(output),"Cancel leaves output directory absent");
        w=Dialog(plan,out task);w.Close();Check(!Result(task)&&!Directory.Exists(output),"X leaves output directory absent");
        w=Dialog(plan,out task);Click(w,Button(w,"GenerationPlanApply"));
        Check(Result(task)&&!Directory.Exists(output),"confirm returns approval without itself writing");
        ProjectGenerator.ExecutePlan(p,plan);
        var baseline=Tree(output);
        string cli=Path.Combine(root,"cli");
        ProjectGenerator.Generate(p,cli);
        Check(Same(baseline,Tree(cli)),"confirmed plan bytes identical to public CLI Generate");
        Check(plan.Entries.Where(e=>e.Operation==GenerationOperation.Create).All(e=>File.Exists(Path.Combine(output,e.Path))&&new FileInfo(Path.Combine(output,e.Path)).Length==e.AfterBytes),"every preview create exactly matches actual file and byte length");
        var unchanged=ProjectGenerator.Plan(p,output);
        Check(unchanged.CanExecute&&unchanged.Entries.All(e=>e.Operation==GenerationOperation.Unchanged),"same project reports unchanged including metadata");
        string main=Path.Combine(output,"main","main.c"),defaults=Path.Combine(output,"sdkconfig.defaults"),manifest=Path.Combine(output,".esp32mx-generated.json"),cfg=Path.Combine(output,"project.espmx");
        string generatedMain=File.ReadAllText(main);
        File.WriteAllText(main,generatedMain.Replace("// Add your application logic here. / 在此编写业务逻辑。","int preserve_user = 42;"));
        File.WriteAllText(Path.Combine(output,"main","notes.txt"),"my unrelated file");
        File.WriteAllText(Path.Combine(output,"sdkconfig"),"external sdk config");
        string cache=Path.Combine(output,".esp32mx","sdkconfig");Directory.CreateDirectory(Path.GetDirectoryName(cache)!);File.WriteAllText(cache,"old private cache");
        p.Components.Add(new(){Name="espressif/mqtt",Version="*"});
        var userPlan=ProjectGenerator.Plan(p,output);var userBefore=Tree(output);
        Check(userPlan.CanExecute&&Entry(userPlan,"main/main.c",GenerationOperation.Preserve)&&Entry(userPlan,"components/esp32mx_config/idf_component.yml",GenerationOperation.Create),"preview identifies retained USER CODE and new dependency");
        ProjectGenerator.ExecutePlan(p,userPlan);
        Check(File.ReadAllText(main).Contains("int preserve_user = 42;")&&File.ReadAllText(Path.Combine(output,"main","notes.txt"))=="my unrelated file","regeneration retains user code and untracked file");
        // Simulate a legitimately generated older template: the old skeleton hash is in the ownership manifest.
        string previousTemplate=File.ReadAllText(main).Replace("#include \"esp32mx.h\"","#include \"esp32mx.h\"\n// old generated header");
        File.WriteAllText(main,previousTemplate);
        var ownership=System.Text.Json.JsonSerializer.Deserialize<Dictionary<string,string>>(File.ReadAllText(manifest))!;
        ownership["main/main.c"]="user-v1:"+Convert.ToHexString(SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(new UserCodeMerger(previousTemplate).Skeleton)));
        File.WriteAllText(manifest,System.Text.Json.JsonSerializer.Serialize(ownership));
        var merge=ProjectGenerator.Plan(p,output);
        Check(merge.CanExecute&&Entry(merge,"main/main.c",GenerationOperation.MergeUserCode),"preview expressly identifies user region merge when a generated template changed");
        ProjectGenerator.ExecutePlan(p,merge);
        Check(File.ReadAllText(main).Contains("int preserve_user = 42;")&&!File.ReadAllText(main).Contains("old generated header"),"actual merge updates template and preserves user region byte content");
        p.CpuFrequencyMHz=160;p.Components.Clear();var update=ProjectGenerator.Plan(p,output);var before=Tree(output);
        Check(update.CanExecute&&Entry(update,"sdkconfig.defaults",GenerationOperation.Update)&&Entry(update,".esp32mx/sdkconfig",GenerationOperation.Delete)&&Entry(update,"components/esp32mx_config/idf_component.yml",GenerationOperation.Delete)&&Same(before,Tree(output)),"read-only plan identifies changed defaults, obsolete dependency and private cache deletion");
        w=Dialog(update,out task);
        Check(w.GetVisualDescendants().OfType<SelectableTextBlock>().Any(t=>t.Text==".esp32mx/sdkconfig"),"real preview shows cache deletion");
        using(var frame=w.CaptureRenderedFrame())frame!.Save(Path.Combine(root,"preflight-update.png"));
        Click(w,Button(w,"GenerationPlanCancel"));Check(!Result(task)&&Same(before,Tree(output)),"cancel preserves all existing files and cache");
        var stale=ProjectGenerator.Plan(p,output);
        File.AppendAllText(main,"\n// external edit after preview\n");before=Tree(output);
        Reject(()=>ProjectGenerator.ExecutePlan(p,stale),"stale preserved user file blocks execution");
        Check(Same(before,Tree(output)),"stale preserved-file plan writes nothing");
        update=ProjectGenerator.Plan(p,output);before=Tree(output);
        Check(update.CanExecute&&Entry(update,"main/main.c",GenerationOperation.Preserve),"new preview retains externally customized whole entry file");
        ProjectGenerator.ExecutePlan(p,update);
        Check(!File.Exists(cache)&&!File.Exists(Path.Combine(output,"components/esp32mx_config/idf_component.yml"))&&File.ReadAllText(Path.Combine(output,"sdkconfig"))=="external sdk config"&&File.ReadAllText(main).Contains("external edit after preview"),"execution deletes only declared obsolete/private files and retains all user files");
        Check(ProjectStore.Load(cfg).CpuFrequencyMHz==160,"actual written configuration matches confirmed plan");
        stale=ProjectGenerator.Plan(p,output);before=Tree(output);p.CpuFrequencyMHz=80;
        Reject(()=>ProjectGenerator.ExecutePlan(p,stale),"changed in-memory configuration rejects plan");
        Check(Same(before,Tree(output)),"changed project writes nothing");
        var oldManifest=File.ReadAllText(manifest);
        stale=ProjectGenerator.Plan(p,output);File.AppendAllText(manifest,"\n");before=Tree(output);
        Reject(()=>ProjectGenerator.ExecutePlan(p,stale),"changed manifest bytes reject plan");
        Check(Same(before,Tree(output)),"changed manifest writes nothing");
        File.WriteAllText(manifest,oldManifest);
        var generatedC=Path.Combine(output,"components","esp32mx_config","esp32mx.c");
        File.AppendAllText(generatedC,"\n// manual generated-region edit\n");
        var conflict=ProjectGenerator.Plan(p,output);before=Tree(output);
        Check(!conflict.CanExecute&&Entry(conflict,"components/esp32mx_config/esp32mx.c",GenerationOperation.Conflict),"generated-region modification appears as named conflict");
        w=Dialog(conflict,out task);
        Check(!Button(w,"GenerationPlanApply").IsEnabled&&w.GetVisualDescendants().OfType<SelectableTextBlock>().Any(t=>t.Text=="components/esp32mx_config/esp32mx.c"),"real conflict window identifies file and has disabled confirm button");
        using(var frame=w.CaptureRenderedFrame())frame!.Save(Path.Combine(root,"preflight-conflict.png"));
        Click(w,Button(w,"GenerationPlanCancel"));Check(!Result(task),"conflict window can only close without approval");
        Reject(()=>ProjectGenerator.ExecutePlan(p,conflict),"direct conflicted plan cannot execute");
        Check(Same(before,Tree(output)),"conflicted plan preserves all files");
        string malformedDir=Path.Combine(root,"malformed");ProjectGenerator.Generate(p,malformedDir);
        string malformedMain=Path.Combine(malformedDir,"main","main.c");
        File.WriteAllText(malformedMain,File.ReadAllText(malformedMain).Replace("/* USER CODE END Application */","/* USER CODE END Wrong */"));before=Tree(malformedDir);
        var malformed=ProjectGenerator.Plan(p,malformedDir);
        Check(!malformed.CanExecute&&Entry(malformed,"main/main.c",GenerationOperation.Conflict),"invalid USER CODE markers rejected in preview");
        Reject(()=>ProjectGenerator.Generate(p,malformedDir),"CLI retains prior invalid USER CODE protection");
        Check(Same(before,Tree(malformedDir)),"invalid marker does not write");
        string foreign=Path.Combine(root,"foreign");Directory.CreateDirectory(foreign);File.WriteAllText(Path.Combine(foreign,"project.espmx"),"unmanaged project");before=Tree(foreign);
        var foreignPlan=ProjectGenerator.Plan(p,foreign);
        Check(!foreignPlan.CanExecute&&Entry(foreignPlan,"project.espmx",GenerationOperation.Conflict)&&Same(before,Tree(foreign)),"other unowned project blocked before any write");
        string newDest=Path.Combine(root,"late-file");stale=ProjectGenerator.Plan(p,newDest);
        Directory.CreateDirectory(newDest);File.WriteAllText(Path.Combine(newDest,"CMakeLists.txt"),"new external file");before=Tree(newDest);
        Reject(()=>ProjectGenerator.ExecutePlan(p,stale),"file appearing after absent-file plan blocks all writes");
        Check(Same(before,Tree(newDest)),"new destination's late file is preserved");
        string sdkCheck=Path.Combine(root,"sdk-change");stale=ProjectGenerator.Plan(p,sdkCheck);
        string versionFile=Path.Combine(cmake,"version.cmake");var originalVersion=File.ReadAllText(versionFile);
        File.WriteAllText(versionFile,"set(IDF_VERSION_MAJOR 5)\nset(IDF_VERSION_MINOR 2)\nset(IDF_VERSION_PATCH 7)\n");
        Reject(()=>ProjectGenerator.ExecutePlan(p,stale),"SDK-derived generation output changed after preview");
        Check(!Directory.Exists(sdkCheck),"SDK change leaves destination absent");
        File.WriteAllText(versionFile,originalVersion);
        string tamperedDir=Path.Combine(root,"tampered-manifest");ProjectGenerator.Generate(p,tamperedDir);
        string tamperedManifest=Path.Combine(tamperedDir,".esp32mx-generated.json");
        var tampered=System.Text.Json.JsonSerializer.Deserialize<Dictionary<string,string>>(File.ReadAllText(tamperedManifest))!;
        tampered["../outside.txt"]="forged";
        File.WriteAllText(tamperedManifest,System.Text.Json.JsonSerializer.Serialize(tampered));before=Tree(tamperedDir);
        var unsafePlan=ProjectGenerator.Plan(p,tamperedDir);
        Check(!unsafePlan.CanExecute&&Entry(unsafePlan,"../outside.txt",GenerationOperation.Conflict),"unsafe ownership path blocked, shown explicitly");
        Reject(()=>ProjectGenerator.ExecutePlan(p,unsafePlan),"unsafe manifest cannot be executed");
        Check(Same(before,Tree(tamperedDir))&&!File.Exists(Path.Combine(root,"outside.txt")),"unsafe plan writes nothing outside or inside output");
        string blocked=Path.Combine(root,"path-blocked");Directory.CreateDirectory(Path.Combine(blocked,"CMakeLists.txt"));before=Tree(blocked);
        var blockedPlan=ProjectGenerator.Plan(p,blocked);
        Check(!blockedPlan.CanExecute&&Entry(blockedPlan,"CMakeLists.txt",GenerationOperation.Conflict)&&Same(before,Tree(blocked)),"directory at file path produces named conflict");
        string invalid=Path.Combine(root,"invalid");p.CpuFrequencyMHz=113;
        var invalidPlan=ProjectGenerator.Plan(p,invalid);
        Check(!invalidPlan.CanExecute&&!Directory.Exists(invalid),"invalid project never creates output directory");
        Reject(()=>ProjectGenerator.Generate(p,invalid),"public CLI still rejects invalid config");
        Check(!Directory.Exists(invalid),"invalid CLI configuration leaves directory absent");
        owner.Close();Pump();Console.WriteLine($"PASS {count} generation plan checks; fixture {root}");return 0;
    }
}
