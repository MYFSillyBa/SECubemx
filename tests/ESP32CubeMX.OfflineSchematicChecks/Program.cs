using System.Reflection;
using System.Text.Json;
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
    static int checks;
    static void Check(bool condition,string label)
    {
        if(!condition)throw new InvalidOperationException("FAIL: "+label);
        Console.WriteLine($"PASS {++checks}: {label}");
    }
    static void Reject<T>(Action action,string label) where T:Exception
    {
        try { action(); } catch(T) { Check(true,label); return; }
        throw new InvalidOperationException("Unexpected acceptance: "+label);
    }
    static string Snapshot(string projectId="project-1",string sheet="sheet-1",string reference="U1",
        string gpio4="GPIO_OUT",string gpio5="GPIO_IN",string? when="2027-01-01T04:00:00Z")
        => JsonSerializer.Serialize(new
        {
            schema=SchematicSnapshotReader.Schema,
            source=new {projectId,projectName="OfflineRevision",schematicUuid=sheet,clientVersion="fixture",capturedAt=when},
            components=new[]{
                new {reference,name="ESP32-S3-WROOM-1",footprint="ESP32-S3-WROOM-1",
                    attributes=new Dictionary<string,string>{{"DeviceName","ESP32-S3-WROOM-1"},{"Value","ESP32-S3-WROOM-1"}},
                    pins=new[]{new{number="4",name="GPIO4",net=gpio4},new{number="5",name="GPIO5",net=gpio5}}}
            }
        });
    static string State(ProjectConfig project)=>JsonSerializer.Serialize(project);
    static ProjectConfig Copy(ProjectConfig project)=>JsonSerializer.Deserialize<ProjectConfig>(State(project))!;
    static SchematicSnapshot Read(string root,string name,string json)
    {
        string path=Path.Combine(root,name);
        File.WriteAllText(path,json);
        return SchematicUpdateWorkflow.ReadSavedSnapshotAsync(path).GetAwaiter().GetResult();
    }
    static void Pump()
    {
        Dispatcher.UIThread.RunJobs();
        AvaloniaHeadlessPlatform.ForceRenderTimerTick();
        Dispatcher.UIThread.RunJobs();
    }
    static void Wait(Func<bool> until,string label)
    {
        var timeout=DateTime.UtcNow.AddSeconds(20);
        while(DateTime.UtcNow<timeout)
        {
            Pump();
            if(until())return;
            using var step=new CancellationTokenSource(30);
            Dispatcher.UIThread.MainLoop(step.Token);
        }
        throw new TimeoutException(label);
    }
    static Button ButtonNamed(Window window,string label) => window.GetVisualDescendants().OfType<Button>()
        .Single(b=>Equals(b.Content,label));
    static void Click(Window window,Control button)
    {
        button.BringIntoView();Pump();
        Point p=button.TranslatePoint(new Point(button.Bounds.Width/2,button.Bounds.Height/2),window)!.Value;
        window.MouseMove(p);window.MouseDown(p,MouseButton.Left);window.MouseUp(p,MouseButton.Left);Pump();
    }
    [STAThread]
    static int Main(string[] args)
    {
        if(args.Length!=1)throw new ArgumentException("Usage: OfflineSchematicChecks <isolated scratch root>");
        string root=Path.Combine(Path.GetFullPath(args[0]),"offline-"+Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        var old=Read(root,"before.json",Snapshot());
        var changed=Read(root,"after.json",Snapshot(gpio4:"GPIO_IN",gpio5:"GPIO_OUT",when:"2027-01-01T05:30:00Z"));
        string exported=Path.Combine(root,"saved-from-preview.json");
        SchematicUpdateWorkflow.SaveSnapshotAsync(changed,exported).GetAwaiter().GetResult();
        var exportedSnapshot=SchematicUpdateWorkflow.ReadSavedSnapshotAsync(exported).GetAwaiter().GetResult();
        Check(exportedSnapshot.Hash==changed.Hash&&exportedSnapshot.CapturedAt==changed.CapturedAt&&
            exportedSnapshot.ProjectId==changed.ProjectId&&exportedSnapshot.SchematicUuid==changed.SchematicUuid,
            "actual saved snapshot preserves normalized content hash, origin and timestamp");
        byte[] savedSnapshot=File.ReadAllBytes(exported);
        Reject<IOException>(()=>SchematicUpdateWorkflow.SaveSnapshotAsync(old,exported).GetAwaiter().GetResult(),"export refuses overwrite existing revision");
        Check(savedSnapshot.SequenceEqual(File.ReadAllBytes(exported)),"prior saved revision remains byte-identical");
        var initial=SchematicRecognizer.Recognize(old);
        Check(initial.SelectedController is {Target:"esp32s3"},"actual recognition finds ESP32-S3 controller");
        Check(initial.Proposals.Any(p=>p.IsPin&&p.Pin==4&&p.Function=="GPIO_Output")&&
              initial.Proposals.Any(p=>p.IsPin&&p.Pin==5&&p.Function=="GPIO_Input"),"actual fixture maps output/input");
        string sdk=Path.Combine(root,"sdk");
        Directory.CreateDirectory(Path.Combine(sdk,"tools"));
        File.WriteAllText(Path.Combine(sdk,"tools","idf.py"),"# fixture marker");
        File.WriteAllText(Path.Combine(sdk,"version.txt"),"v5.5.4");
        var project=SchematicSyncPlanner.CreateProject(initial,initial.Proposals.Where(p=>p.DefaultSelected),sdk);
        string original=State(project);
        Check(project.SchematicSync?.ProjectId=="project-1"&&project.SchematicSync.SchematicUuid=="sheet-1","saved source has both identifiers");
        Check(changed.CapturedAt>old.CapturedAt,"actual local parser preserves export date");
        string file=Path.Combine(root,"project.espmx");
        ProjectStore.Save(project,file);
        var reopened=ProjectStore.Load(file);
        Check(reopened.SchematicSync?.SchematicUuid=="sheet-1","offline linkage survives real save/reopen");

        var same=SchematicUpdateWorkflow.Prepare(project,old,offline:true);
        Check(same.Changes.Count==0&&State(project)==original,"same snapshot no-op, original and baseline unchanged");
        var plan=SchematicUpdateWorkflow.Prepare(project,exportedSnapshot,offline:true);
        Check(plan.Changes.Count(c=>c.Category=="pin")==2,"actual updated local snapshot yields two GPIO differences");
        Check(plan.Changes.All(c=>c.DefaultSelected),"confirmed uncomplicated changes are proposed by default");
        Check(State(project)==original,"planning never modifies active project");
        var live=SchematicUpdateWorkflow.Prepare(project,changed);
        Check(live.Changes.Select(c=>c.Id).SequenceEqual(plan.Changes.Select(c=>c.Id)),"live and offline share same verified three-way differences");
        var noChange=SchematicSyncPlanner.ApplyUpdate(project,plan,[]);
        Check(State(noChange)==original,"cancel or zero selections preserve original state and baseline");
        var applied=SchematicSyncPlanner.ApplyUpdate(project,plan,plan.Changes.Select(c=>c.Id));
        Check(applied.Pins.Single(p=>p.Pin==4).Function=="GPIO_Input"&&applied.Pins.Single(p=>p.Pin==5).Function=="GPIO_Output","apply actual selected pin revisions");
        Check(applied.SchematicSync!.SnapshotHash==changed.Hash&&State(project)==original,"new revision baseline only on returned project");
        Check(SchematicUpdateWorkflow.Prepare(applied,changed,true).Changes.Count==0,"reapplying same saved revision is idempotent");
        Check(File.ReadAllText(file).Contains("GPIO_Output"),"preview and apply did not rewrite the saved source file");

        var locked=Copy(project);
        locked.Pins.Single(p=>p.Pin==4).Locked=true;
        var lockedPlan=SchematicUpdateWorkflow.Prepare(locked,changed,true);
        Check(lockedPlan.Changes.Any(c=>c.Locked&&!c.DefaultSelected),"locked pin protected and not selected");
        var lockedApplied=SchematicSyncPlanner.ApplyUpdate(locked,lockedPlan,lockedPlan.Changes.Select(c=>c.Id));
        Check(lockedApplied.Pins.Single(p=>p.Pin==4).Function=="GPIO_Output"&&lockedApplied.Pins.Single(p=>p.Pin==4).Locked,"even requesting every update cannot overwrite lock");
        var manual=Copy(project);manual.Pins.Single(p=>p.Pin==4).Label="my hand edit";
        var conflict=SchematicUpdateWorkflow.Prepare(manual,changed,true);
        Check(conflict.Changes.Any(c=>c.IsConflict&&!c.DefaultSelected),"manual change requires explicit choice");
        var kept=SchematicSyncPlanner.ApplyUpdate(manual,conflict,conflict.Changes.Where(c=>c.DefaultSelected).Select(c=>c.Id));
        Check(kept.Pins.Single(p=>p.Pin==4).Label=="my hand edit","other accepted change preserves manual conflict");

        Reject<InvalidDataException>(()=>SchematicUpdateWorkflow.Prepare(project,Read(root,"other-project.json",Snapshot(projectId:"different")),true),"different project rejected");
        Reject<InvalidDataException>(()=>SchematicUpdateWorkflow.Prepare(project,Read(root,"other-sheet.json",Snapshot(sheet:"different")),true),"same project different sheet rejected");
        Reject<InvalidDataException>(()=>SchematicUpdateWorkflow.Prepare(project,Read(root,"missing-sheet.json",Snapshot(sheet:"")),true),"incoming file missing sheet identifier rejected");
        var legacy=Copy(project);legacy.SchematicSync!.SchematicUuid="";
        Reject<InvalidDataException>(()=>SchematicUpdateWorkflow.Prepare(legacy,changed,true),"legacy ambiguous link cannot use offline source guessing");
        Check(SchematicUpdateWorkflow.Prepare(legacy,changed,false).Changes.Count==plan.Changes.Count,"legacy live matching behavior preserved");
        Reject<InvalidDataException>(()=>SchematicUpdateWorkflow.Prepare(new ProjectConfig(),changed,true),"unlinked project rejected");
        Reject<InvalidDataException>(()=>SchematicUpdateWorkflow.Prepare(project,Read(root,"other-controller.json",Snapshot(reference:"U2")),true),"changed controller reference rejected");
        var wrong=Copy(project);wrong.Target="esp32c3";
        Reject<InvalidDataException>(()=>SchematicUpdateWorkflow.Prepare(wrong,changed,true),"changed current target rejected");
        Reject<JsonException>(()=>Read(root,"bad.json","{bad"),"malformed snapshot rejected by actual parser");
        Reject<InvalidDataException>(()=>Read(root,"unknown-schema.json",Snapshot().Replace(SchematicSnapshotReader.Schema,"new-schema")),"unknown schema rejected");
        string oversize=Path.Combine(root,"oversize.json");
        using(var stream=File.Create(oversize))stream.SetLength(SchematicUpdateWorkflow.MaximumSavedSnapshotBytes+1);
        Reject<InvalidDataException>(()=>SchematicUpdateWorkflow.ReadSavedSnapshotAsync(oversize).GetAwaiter().GetResult(),"oversized local snapshot rejected before reading");
        Check(State(project)==original,"all rejections preserve project and baseline");

        // Actual headless UI uses the production preview constructor and user button events.
        AppBuilder.Configure<App>().UseSkia().UseHeadless(new AvaloniaHeadlessPlatformOptions{UseHeadlessDrawing=false}).SetupWithoutStarting();
        var type=typeof(MainWindow).Assembly.GetType("ESP32CubeMX.Desktop.SchematicImportWindow",throwOnError:true)!;
        Check(typeof(MainWindow).GetMethod("UpdateFromSchematicSnapshotAsync",BindingFlags.NonPublic|BindingFlags.Instance)!=null,"desktop offline update entry exists");
        var owner=new Window{Width=1100,Height=800};owner.Show();Pump();
        Window Preview()=>(Window)Activator.CreateInstance(type,changed,plan.Recognition,plan,project,sdk,true)!;
        var window=Preview();
        Task<bool> answer=window.ShowDialog<bool>(owner);
        Wait(()=>window.IsVisible,"offline preview opens");
        Check(window.Title=="从保存的快照更新配置","offline preview title not live");
        var texts=window.GetVisualDescendants().OfType<TextBlock>().Select(t=>t.Text??"").ToArray();
        Check(texts.Any(t=>t.Contains("本地 JSON 快照")&&t.Contains("导出时间"))&&texts.Any(t=>t.Contains("不代表当前 EDA 图纸的最新状态")),"local source and export time warning appear");
        var ai=window.GetVisualDescendants().OfType<Button>().Single(b=>Equals(b.Content,"AI 辅助识别"));
        Check(!ai.IsVisible&&!ai.IsEnabled&&texts.Any(t=>t.Contains("不连接 EDA 或 AI 服务")),"no AI connection available in offline preview");
        Check(ButtonNamed(window,"保存原理图快照…").IsVisible,"preview exposes actual snapshot-save action");
        Click(window,ButtonNamed(window,"取消"));Wait(()=>answer.IsCompleted,"cancel preview");
        Check(!answer.Result&&State(project)==original,"actual cancel leaves project untouched");
        window=Preview(); answer=window.ShowDialog<bool>(owner);Wait(()=>window.IsVisible,"reopened offline preview");
        Click(window,ButtonNamed(window,"应用更新"));Wait(()=>answer.IsCompleted,"apply preview");
        Check(answer.Result,"production preview accepts checked valid changes");
        var chosen=(IReadOnlyList<string>)type.GetProperty("SelectedChangeIds")!.GetValue(window)!;
        var selected=SchematicSyncPlanner.ApplyUpdate(project,plan,chosen);
        Check(chosen.Count==2&&selected.Pins.Single(p=>p.Pin==4).Function=="GPIO_Input"&&State(project)==original,"actual preview selection applies via original three-way merge");
        owner.Close();Pump();

        // Exercise the actual owning workspace, avoiding the native file picker using
        // the already read local snapshot. All recent-file writes use a disposable test path.
        string? previousHistory=Environment.GetEnvironmentVariable("SECUBEMX_RECENT_PROJECTS_FILE");
        Environment.SetEnvironmentVariable("SECUBEMX_RECENT_PROJECTS_FILE",Path.Combine(root,"recent-projects.json"));
        try
        {
            var main=new MainWindow(); main.OpenProject(file); main.Show();Pump();
            var currentField=typeof(MainWindow).GetField("project",BindingFlags.NonPublic|BindingFlags.Instance)!;
            var fingerprint=typeof(MainWindow).GetMethod("xlhgc",BindingFlags.NonPublic|BindingFlags.Instance)!;
            var preview=typeof(MainWindow).GetMethod("PreviewSchematicUpdateAsync",BindingFlags.NonPublic|BindingFlags.Instance)!;
            ProjectConfig Current()=>(ProjectConfig)currentField.GetValue(main)!;
            string Fingerprint()=>(string)fingerprint.Invoke(main,null)!;
            var current=Current(); string expected=Fingerprint();byte[] savedFile=File.ReadAllBytes(file);
            Check(main.GetVisualDescendants().OfType<Button>().Any(b=>Equals(b.Content,"从快照更新配置")&&b.IsEnabled),"real workspace toolbar exposes offline action");
            Task pending=(Task)preview.Invoke(main,new object[]{exportedSnapshot,current,expected,true})!;
            Wait(()=>main.OwnedWindows.Any(w=>w.IsVisible),"workspace preview");
            var modal=main.OwnedWindows.Single(w=>w.IsVisible);
            Check(modal.Title=="从保存的快照更新配置","actual workspace uses offline preview");
            Click(modal,ButtonNamed(modal,"应用更新"));Wait(()=>pending.IsCompleted,"workspace accepts update");
            pending.GetAwaiter().GetResult();
            Check(Current().Pins.Single(p=>p.Pin==4).Function=="GPIO_Input"&&main.IsDirty,"actual workspace applies selected changes");
            Click(main,ButtonNamed(main,"撤销"));Wait(()=>Fingerprint()==expected,"one undo");
            Check(Fingerprint()==expected&& !main.IsDirty&&savedFile.SequenceEqual(File.ReadAllBytes(file)),"one actual undo restores exact original state and no disk changes");
            Check(!ButtonNamed(main,"撤销").IsEnabled,"single undo step consumed");

            // Start an import preview with an existing dirty workspace. Cancelling the
            // final three-way save decision must preserve that workspace, not discard it.
            current=Current();
            current.Pins.Single(p=>p.Pin==4).Label="local unsaved edit";
            typeof(MainWindow).GetMethod("bjybg",BindingFlags.NonPublic|BindingFlags.Instance)!.Invoke(main,null);
            string dirtyState=Fingerprint();
            var import=typeof(MainWindow).GetMethod("ShowFirstImportAsync",BindingFlags.NonPublic|BindingFlags.Instance)!;
            Task imported=(Task)import.Invoke(main,new object[]{changed})!;
            Wait(()=>main.OwnedWindows.Any(w=>w.IsVisible),"new import preview");
            modal=main.OwnedWindows.Single(w=>w.IsVisible);
            Click(modal,ButtonNamed(modal,"应用导入"));
            Wait(()=>main.OwnedWindows.Any(w=>w.IsVisible&&w.Title=="保存工程"),"three-way import confirmation");
            var save=main.OwnedWindows.Single(w=>w.IsVisible&&w.Title=="保存工程");
            Check(ButtonNamed(save,"保存").IsEnabled&&ButtonNamed(save,"不保存").IsEnabled&&ButtonNamed(save,"取消").IsEnabled,"new import has save/discard/cancel workflow");
            Click(save,ButtonNamed(save,"取消"));Wait(()=>imported.IsCompleted,"cancel import replacement");
            imported.GetAwaiter().GetResult();
            Check(Fingerprint()==dirtyState&&main.IsDirty&&savedFile.SequenceEqual(File.ReadAllBytes(file)),"cancel replacement preserves unsaved workspace and saved file");
            typeof(MainWindow).GetMethod("CloseAfterPreparation",BindingFlags.NonPublic|BindingFlags.Instance)!.Invoke(main,null);
            Pump();
        }
        finally { Environment.SetEnvironmentVariable("SECUBEMX_RECENT_PROJECTS_FILE",previousHistory); }

        Console.WriteLine($"{checks} checks passed. {root}"); return 0;
    }
}
