using System.Reflection;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using Avalonia.VisualTree;
using ESP32CubeMX.Core;
using ESP32CubeMX.Desktop;

internal static class ProjectRoutingChecks
{
    static readonly Assembly desktop=typeof(MainWindow).Assembly;
    static readonly Type files=desktop.GetType("ESP32CubeMX.Desktop.ProjectFileTypes",true)!;
    static readonly Type routing=desktop.GetType("ESP32CubeMX.Desktop.Stm32ProjectRouting",true)!;
    static readonly Type saveDialog=desktop.GetType("ESP32CubeMX.Desktop.Stm32SaveFormatDialog",true)!;
    const BindingFlags StaticMethods=BindingFlags.Static|BindingFlags.Public|BindingFlags.NonPublic;
    static int count;
    static T Call<T>(Type type,string name,params object?[] args)
    {
        try{return (T)type.GetMethod(name,StaticMethods)!.Invoke(null,args)!;}
        catch(TargetInvocationException ex) when(ex.InnerException is not null){throw ex.InnerException;}
    }
    static void Check(bool ok,string label){if(!ok)throw new Exception(label);Console.WriteLine($"PASS {++count}: {label}");}
    static void Reject(Action test,string label)
    {
        try{test();}catch(InvalidDataException){Check(true,label);return;}
        throw new Exception("Accepted: "+label);
    }
    static Stm32ProjectFormat Resolve(string path)=>Call<Stm32ProjectFormat>(routing,"Resolve",path);
    static void Pump(){Dispatcher.UIThread.RunJobs();AvaloniaHeadlessPlatform.ForceRenderTimerTick();Dispatcher.UIThread.RunJobs();}
    static void Wait(Func<bool> condition,string label)
    {
        var until=DateTime.UtcNow.AddSeconds(35);
        while(DateTime.UtcNow<until){Pump();if(condition())return;using var stop=new CancellationTokenSource(40);Dispatcher.UIThread.MainLoop(stop.Token);}
        throw new TimeoutException(label);
    }
    static T Find<T>(Window w,string id) where T:Control=>w.GetVisualDescendants().OfType<T>().Single(c=>AutomationProperties.GetAutomationId(c)==id);
    static void Click(Window w,Control c)
    {
        c.BringIntoView();Pump();var point=c.TranslatePoint(new Point(c.Bounds.Width/2,c.Bounds.Height/2),w)!.Value;
        w.MouseMove(point);w.MouseDown(point,MouseButton.Left);w.MouseUp(point,MouseButton.Left);Pump();
    }
    static Button Named(Window w,string text)=>w.GetVisualDescendants().OfType<Button>().Single(b=>b.IsEffectivelyVisible&&(string?)b.Content==text);
    static (Window,Task<string?>) Save(Window owner,string? current,string? blocked,bool selectIoc=false)
    {
        var w=(Window)Activator.CreateInstance(saveDialog,new object?[]{"RouteTest",current,blocked,selectIoc})!;
        var pending=w.ShowDialog<string?>(owner);Wait(()=>w.IsVisible,"save mounted");return(w,pending);
    }
    static void VerifyWorkspace(MainWindow main,string path,string expected)
    {
        var pending=main.OpenStm32Async(path);
        Wait(()=>main.OwnedWindows.Any(w=>w.IsVisible)||pending.IsCompleted,"open "+path);
        var opened=main.OwnedWindows.SingleOrDefault(w=>w.IsVisible);
        Check(opened?.GetType().Name==expected,"actual workspace "+expected+" "+Path.GetExtension(path));
        opened!.Close();Wait(()=>pending.IsCompleted,"close "+expected);
    }
    internal static int Run(string output)
    {
        output=Path.Combine(output,"routing-"+Guid.NewGuid().ToString("N"));Directory.CreateDirectory(output);
        var openEsp=Call<FilePickerOpenOptions>(files,"OpenEsp");
        var openStm=Call<FilePickerOpenOptions>(files,"OpenStm32");
        Check(openEsp.FileTypeFilter!.Single().Patterns!.SequenceEqual(new[]{"*.espmx"}),"ESP picker unchanged");
        Check(openStm.FileTypeFilter!.Single().Patterns!.SequenceEqual(new[]{"*.stmx","*.ioc","*.stm2mx"}),"STM32 shared filter preserves legacy extension");
        var saveEsp=Call<FilePickerSaveOptions>(files,"SaveEsp","保存", "RouteTest",true);
        Check(saveEsp.SuggestedFileName=="RouteTest.espmx"&&saveEsp.DefaultExtension=="espmx"&&saveEsp.FileTypeChoices!.Single().Patterns!.SequenceEqual(new[]{"*.espmx"}),"ESP save suggestions unchanged");
        Check(Call<FilePickerSaveOptions>(files,"SaveEsp","迁移","RouteTest",false).FileTypeChoices is null,"migration save keeps previous no-filter policy");
        foreach(var suffix in new[]{".stmx",".ioc"})
        {
            var option=Call<FilePickerSaveOptions>(files,"SaveStm32","RouteTest",suffix);
            Check(option.SuggestedFileName=="RouteTest"+suffix&&option.DefaultExtension==suffix[1..]&&option.FileTypeChoices!.Single().Patterns!.SequenceEqual(new[]{"*"+suffix}),"STM32 save options "+suffix);
        }
        foreach(var name in new[]{"a.STMX","a.IOC","a.STM2MX"})
            Check(Call<bool>(files,"IsStm32",name),"shell classifies "+name);
        foreach(var name in new[]{"a.espmx","a.ioc2","a.stmx.bak","a",""})
            Check(!Call<bool>(files,"IsStm32",name),"shell does not misclassify "+name);

        string legacy=Path.Combine(output,"legacy.stmx");
        Stm32ProjectStore.Save(Stm32ProjectRules.NewProject(),legacy);
        string official=Path.Combine(output,"official.stmx");
        var db=Stm32OfficialDatabase.Open(Stm32OfficialDatabase.DiscoverInstallation()??throw new Exception("Installed STM32 reference database unavailable"));
        var e=db.Entries.First(x=>x.ReferenceName=="STM32F407VGTx");
        Stm32OfficialProjectStore.Save(Stm32OfficialProjectStore.Create(e),official);
        var (loadedOfficial,isJson)=Call<(Stm32OfficialProject,bool)>(routing,"LoadOfficial",official,db);
        Check(isJson&&loadedOfficial.DeviceId==e.Id,"actual official JSON reader retains identity");
        string ioc=Path.Combine(output,"import.IOC");
        File.WriteAllText(ioc,"Mcu.UserName=STM32F407VGTx\nProjectManager.ProjectName=RouterIOC\n");
        var (loadedIoc,importIsJson)=Call<(Stm32OfficialProject,bool)>(routing,"LoadOfficial",ioc,db);
        Check(!importIsJson&&loadedIoc.Name=="RouterIOC"&&loadedIoc.DeviceId==e.Id,"actual IOC reader preserves project intent");
        string iocNamedJson=Path.Combine(output,"old-json.ioc");
        File.Copy(official,iocNamedJson);
        Check(Call<(Stm32OfficialProject,bool)>(routing,"LoadOfficial",iocNamedJson,db).Item2,"legacy IOC-named official JSON still loads");

        string data=Path.Combine(AppContext.BaseDirectory,"data","stm32-hal2");
        Environment.SetEnvironmentVariable("SECUBEMX_HAL2_DFP_PATH",data);
        var catalog=Stm32Hal2Catalog.Open(data);
        const string sku="STM32C531CBT6";
        var entry=catalog.Entries.Single(x=>x.OrderCodes.Contains(sku));
        string unified=Path.Combine(output,"hal2.stmx");
        var config=Stm32Hal2PinConfiguration.Create(catalog,entry,sku,"NoTZ");
        config.Save(unified);
        string old=Path.Combine(output,"hal2.STM2MX");File.Copy(unified,old);
        foreach(var (path,expected) in new[]{(legacy,Stm32ProjectFormat.Legacy),(official,Stm32ProjectFormat.Official),(ioc,Stm32ProjectFormat.Official),(unified,Stm32ProjectFormat.Hal2),(old,Stm32ProjectFormat.Hal2)})
            Check(Resolve(path)==expected,"resolve by retained parser "+Path.GetFileName(path));
        string wrongOld=Path.Combine(output,"legacy.stm2mx");File.Copy(legacy,wrongOld);
        Reject(()=>Resolve(wrongOld),"legacy JSON cannot use HAL2-only old extension");
        string malformed=Path.Combine(output,"bad.stmx");
        foreach(var raw in new[]{"{","{}","{\"FormatVersion\":999}","{\"FormatVersion\":1,\"formatversion\":2}"})
        {
            File.WriteAllText(malformed,raw);
            Reject(()=>Resolve(malformed),"corrupt or unsupported STM32 rejected");
            Check(File.ReadAllText(malformed)==raw,"unsupported file unmodified");
        }
        Reject(()=>Call<(Stm32OfficialProject,bool)>(routing,"LoadOfficial",malformed,db),"unsupported non-IOC cannot reach importer");

        AppBuilder.Configure<App>().UseSkia().UseHeadless(new AvaloniaHeadlessPlatformOptions{UseHeadlessDrawing=false}).SetupWithoutStarting();
        var main=new MainWindow();main.Show();Pump();
        string esp=Path.Combine(output,"esp.espmx");
        ProjectStore.Save(new ProjectConfig{Name="RouteESP",Target="esp32s3"},esp);
        main.OpenProject(esp);Pump();
        Check(main.Title!.Contains("RouteESP"),"actual ESP workspace opens ESP project");
        string badEsp=Path.Combine(output,"bad.espmx");File.WriteAllText(badEsp,"{");
        try{main.OpenProject(badEsp);throw new Exception("bad ESP accepted");}catch(InvalidDataException){}
        Check(main.Title!.Contains("RouteESP")&&File.ReadAllText(badEsp)=="{","failed ESP open preserves active workspace and file");
        VerifyWorkspace(main,legacy,"Stm32Window");
        VerifyWorkspace(main,unified,"Stm32Hal2DeviceWindow");
        VerifyWorkspace(main,old,"Stm32Hal2DeviceWindow");
        var pending=main.OpenStm32Async(malformed);Wait(()=>pending.IsCompleted,"reject invalid STM32 from shell");
        Check(main.Title!.Contains("RouteESP")&&!main.OwnedWindows.Any(w=>w.IsVisible),"invalid STM32 leaves ESP owner untouched");

        var (w,choice)=Save(main,old,null);
        var input=Find<TextBox>(w,"Stm32SavePath");
        Check(input.Text==Path.ChangeExtension(old,".stmx"),"old HAL2 proposed save uses current .stmx extension");
        Click(w,Find<RadioButton>(w,"Stm32SaveIoc"));
        Check(input.Text==Path.ChangeExtension(old,".ioc"),"switch to IOC updates recognized suffix");
        input.Text=Path.Combine(output,"custom.other");Pump();
        Click(w,Find<RadioButton>(w,"Stm32SaveStmx"));
        Check(input.Text.EndsWith(".other"),"unknown suffix not silently forced");
        Click(w,Find<Button>(w,"Stm32SaveSubmit"));
        Check(!choice.IsCompleted&&!string.IsNullOrWhiteSpace(Find<TextBlock>(w,"Stm32SaveWarning").Text),"unknown suffix rejected on submit");
        Click(w,Named(w,"取消"));Wait(()=>choice.IsCompleted,"cancel save dialog");
        Check(choice.Result is null,"cancel returns no path");

        (w,choice)=Save(main,old,"HAL2 不支持 IOC",true);
        Check(!Find<RadioButton>(w,"Stm32SaveIoc").IsEnabled&&Find<RadioButton>(w,"Stm32SaveStmx").IsChecked==true,"unsupported IOC stays disabled even if preselected");
        input=Find<TextBox>(w,"Stm32SavePath");input.Text=Path.Combine(output,"new-config");Pump();
        Click(w,Find<Button>(w,"Stm32SaveSubmit"));Wait(()=>choice.IsCompleted,"extensionless submission");
        Check(choice.Result==Path.Combine(output,"new-config.stmx")&&!File.Exists(choice.Result),"extensionless path proposes .stmx without writing");

        byte[] original=File.ReadAllBytes(legacy);
        (w,choice)=Save(main,legacy,null);
        Click(w,Find<Button>(w,"Stm32SaveSubmit"));
        Check(!choice.IsCompleted&&(string?)Find<Button>(w,"Stm32SaveSubmit").Content=="确认覆盖","existing path requires separate overwrite confirmation");
        Click(w,Find<Button>(w,"Stm32SaveSubmit"));Wait(()=>choice.IsCompleted,"overwrite confirmation");
        Check(choice.Result==legacy&&File.ReadAllBytes(legacy).SequenceEqual(original),"confirmed picker returns path, serialization still controlled by caller");
        main.Close();Pump();
        Console.WriteLine(count+" project route checks passed; "+output);return 0;
    }
}
