using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using ESP32CubeMX.Desktop;
using ESP32CubeMX.Updater;
using System.Net;
using System.Security.Cryptography;

internal static class UpdateDialogChecks
{
    private sealed class TestHttp(byte[] bytes):HttpMessageHandler
    {
        public int Requests;
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage req,CancellationToken ct)
        {
            Interlocked.Increment(ref Requests);
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK){Content=new ByteArrayContent(bytes),RequestMessage=req});
        }
    }
    static void Pump(){Dispatcher.UIThread.RunJobs();AvaloniaHeadlessPlatform.ForceRenderTimerTick();Dispatcher.UIThread.RunJobs();}
    static void Wait(Func<bool> condition,string label)
    {
        var until=DateTime.UtcNow.AddSeconds(20);
        while(DateTime.UtcNow<until){
            Pump();if(condition())return;
            using var stop=new CancellationTokenSource(40);Dispatcher.UIThread.MainLoop(stop.Token);
        }
        if(!condition())throw new TimeoutException(label);
    }
    static int count=0;
    static void Check(bool ok,string text){if(!ok)throw new Exception(text);Console.WriteLine("PASS "+(++count)+": "+text);}
    static T? Find<T>(Window w,string id) where T:Control=>w.GetVisualDescendants().OfType<T>()
        .FirstOrDefault(x=>x.IsEffectivelyVisible&&AutomationProperties.GetAutomationId(x)==id);
    static void Click(Window w,Control c){
        c.BringIntoView();Pump();var p=c.TranslatePoint(new Point(c.Bounds.Width/2,c.Bounds.Height/2),w)!.Value;
        w.MouseMove(p);w.MouseDown(p,MouseButton.Left);w.MouseUp(p,MouseButton.Left);Pump();
    }
    static object Result(Task t)=>t.GetType().GetProperty("Result")!.GetValue(t)!;
    static object? Get(object x,string key)=>x.GetType().GetProperty(key)!.GetValue(x);
    static (Window Window,Task Completion) Open(Window owner,UpdateManager updater,ReleaseUpdate release,bool recover)
    {
        var type=typeof(MainWindow).Assembly.GetType("ESP32CubeMX.Desktop.UpdateDialog",true)!;
        var w=(Window)Activator.CreateInstance(type,updater,release,new Version(1,5,0),CancellationToken.None,recover)!;
        var t=(Task)type.GetMethod("ShowForResultAsync")!.Invoke(w,[owner])!;
        Wait(()=>w.IsVisible,"update dialog mounted");return(w,t);
    }
    internal static int Run(string output)
    {
        Directory.CreateDirectory(output);
        AppBuilder.Configure<App>().UseSkia().UseHeadless(new AvaloniaHeadlessPlatformOptions{UseHeadlessDrawing=false}).SetupWithoutStarting();
        var owner=new Window{Width=1024,Height=800};owner.Show();Pump();
        // An isolated test apphost provides genuine PE headers for Authenticode inspection.
        // Do not invoke this file, any shell, or updater.Install in this GUI test.
        var bytes=File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory,"ESP32CubeMX.EspClockWorkspaceChecks.exe"));
        var release=new ReleaseUpdate("v9.9.9",new Version(9,9,9),"# Test-only\n- UI state checks",false,bytes.LongLength,Convert.ToHexString(SHA256.HashData(bytes)),false);
        using var fake=new TestHttp(bytes);using var updater=new UpdateManager(new Version(1,5,0),Path.Combine(output,"prepared-"+Guid.NewGuid().ToString("N")),fake);
        var (w,t)=Open(owner,updater,release,false);Click(w,Find<Button>(w,"UpdateDeferBeforeDownload")!);
        Wait(()=>t.IsCompleted,"later before download");
        Check(Get(Result(t),"Choice")?.ToString()=="Cancel"&&fake.Requests==0&&updater.Scheduled==null,"later before download neither fetches nor schedules");
        (w,t)=Open(owner,updater,release,false);Click(w,Find<Button>(w,"UpdateDownload")!);
        Wait(()=>Find<TextBlock>(w,"UpdateReady")!=null||t.IsCompleted,"download/inspection");
        Check(fake.Requests==1&&Find<TextBlock>(w,"UpdateReady")!=null&&!t.IsCompleted,"download verified then waits for a separate user decision");
        var signature=Find<TextBlock>(w,"UpdateSignature")!.Text;
        Console.WriteLine("Actual signature="+signature);
        Check(signature!.Contains("未签名")&&!Find<Button>(w,"UpdateRestart")!.IsEffectivelyEnabled,"unsigned PE explicit consent required; install disabled");
        Check(w.GetVisualDescendants().OfType<TextBlock>().Any(x=>(x.Text??"").Contains("不能证明发布者可信")),"SHA and genuine publisher trust distinguished");
        using(var image=w.CaptureRenderedFrame()!)image.Save(Path.Combine(output,"unsigned-ready.png"));
        Click(w,Find<Button>(w,"UpdateDeferPrepared")!);Wait(()=>t.IsCompleted,"defer prepared");
        var prepared=Result(t);var path=(string)Get(prepared,"InstallerPath")!;
        Check(Get(prepared,"Choice")?.ToString()=="InstallLater"&&UpdateManager.Verify(release,path),"later retains verified package only");
        updater.Schedule(release);
        int requests=fake.Requests;(w,t)=Open(owner,updater,release,true);
        Wait(()=>Find<TextBlock>(w,"UpdateReady")!=null||t.IsCompleted,"cached recovery");
        Check(fake.Requests==requests&&!t.IsCompleted&&Find<CheckBox>(w,"UpdateUnsignedConsent")!.IsChecked==false&&
            !Find<Button>(w,"UpdateRestart")!.IsEffectivelyEnabled,"startup recovery checks cached file without downloading or reconfirming prior consent");
        Click(w,Find<CheckBox>(w,"UpdateUnsignedConsent")!);
        Check(Find<Button>(w,"UpdateRestart")!.IsEffectivelyEnabled,"explicit acknowledgement enables final button");
        Click(w,Find<Button>(w,"UpdateRestart")!);Wait(()=>t.IsCompleted,"return confirmed result only");
        Check(Get(Result(t),"Choice")?.ToString()=="InstallNow"&&Get(Result(t),"ConfirmUnsigned") is true,"explicit click passes unsigned consent without invoking installer");
        // Non-PE bytes with perfectly matching SHA must never be treated as unsigned.
        byte[] invalid=System.Text.Encoding.UTF8.GetBytes("not an executable - isolated QA");
        var bad=release with {Tag="v9.9.10",Version=new Version(9,9,10),Size=invalid.Length,Sha256=Convert.ToHexString(SHA256.HashData(invalid))};
        using var badFake=new TestHttp(invalid);using var badUpdater=new UpdateManager(new Version(1,5,0),Path.Combine(output,"invalid-"+Guid.NewGuid().ToString("N")),badFake);
        (w,t)=Open(owner,badUpdater,bad,true);
        Wait(()=>Find<Button>(w,"UpdateDownload")!=null,"no cached package prompts manually");
        Check(badFake.Requests==0&&!t.IsCompleted,"missing cached package on startup never auto-downloads");
        Click(w,Find<Button>(w,"UpdateDownload")!);Wait(()=>Find<TextBlock>(w,"UpdateReady")!=null||t.IsCompleted,"invalid signed payload inspected");
        Check(Find<TextBlock>(w,"UpdateSignature")!.Text!.Contains("已阻止安装")&&Find<CheckBox>(w,"UpdateUnsignedConsent")==null&&
            !Find<Button>(w,"UpdateRestart")!.IsEffectivelyEnabled&&!Find<Button>(w,"UpdateDeferPrepared")!.IsEffectivelyEnabled,"matching SHA alone cannot make malformed installer actionable");
        using(var image=w.CaptureRenderedFrame()!)image.Save(Path.Combine(output,"invalid-ready.png"));
        var cancel=w.GetVisualDescendants().OfType<Button>().Single(x=>x.IsEffectivelyVisible&&x.Content as string=="取消");
        Click(w,cancel);Wait(()=>t.IsCompleted,"cancel invalid ready");
        Check(Get(Result(t),"Choice")?.ToString()=="Cancel","invalid confirmation cancellation launches nothing");
        owner.Close();Pump();Console.WriteLine(count+" update UX checks passed; no installer started.");return 0;
    }
}
