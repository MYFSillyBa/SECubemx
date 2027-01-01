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
    private sealed class TestHttp(byte[] bytes,bool delayed=false):HttpMessageHandler
    {
        public int Requests;
        private readonly TaskCompletionSource gate=new(TaskCreationOptions.RunContinuationsAsynchronously);
        public void ContinueDownload()=>gate.TrySetResult();
        private sealed class PausedBody(byte[] data,Task gate):MemoryStream(data,false)
        {
            public override async ValueTask<int> ReadAsync(Memory<byte> buffer,CancellationToken token=default)
            {
                if(Position==0)return base.Read(buffer.Span[..Math.Min(buffer.Length,Math.Max(1,checked((int)(Length/3))))]);
                await gate.WaitAsync(token);return base.Read(buffer.Span);
            }
            public override async Task<int> ReadAsync(byte[] buffer,int offset,int count,CancellationToken token)=>
                await ReadAsync(buffer.AsMemory(offset,count),token);
        }
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage req,CancellationToken ct)
        {
            Interlocked.Increment(ref Requests);
            HttpContent content=delayed?new StreamContent(new PausedBody(bytes,gate.Task)):new ByteArrayContent(bytes);
            content.Headers.ContentLength=bytes.LongLength;
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK){Content=content,RequestMessage=req});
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
    static void Constrain(Window w,int width,int height,double scaling)
    {
        var layout=typeof(MainWindow).Assembly.GetType("ESP32CubeMX.Desktop.UpdateWindowLayout",true)!;
        layout.GetMethod("LimitToWorkArea",System.Reflection.BindingFlags.Static|System.Reflection.BindingFlags.NonPublic)!
            .Invoke(null,[w,new PixelSize(width,height),scaling,600d]);Pump();
    }
    static bool Fits(Window w,Control c){
        var p=c.TranslatePoint(new Point(0,0),w);
        return p.HasValue&&p.Value.X>=-1&&p.Value.Y>=-1&&p.Value.X+c.Bounds.Width<=w.ClientSize.Width+1&&p.Value.Y+c.Bounds.Height<=w.ClientSize.Height+1;
    }
    static void CheckNoticeLayout(Window owner,string output)
    {
        var type=typeof(MainWindow).Assembly.GetType("ESP32CubeMX.Desktop.UpdateNotesDialog",true)!;
        string notes="# 更新说明\n"+string.Join("\n",Enumerable.Range(1,300).Select(i=>"- **修复**"+i+" [文档](https://untrusted.invalid/) "+new string('测',240)));
        foreach(var (width,height,scale) in new[]{(1920,1040,1d),(1366,720,1.5),(1280,680,2d),(960,640,2d)})
        {
            var w=(Window)Activator.CreateInstance(type,"更新完成","SECubemx 已升级至 1.6.1",notes,"v1.6.1",true)!;
            var t=(Task)type.GetMethod("ShowForOwnerAsync")!.Invoke(w,[owner])!;
            Wait(()=>w.IsVisible&&Find<Button>(w,"UpdateComplete")!=null,"visible completed modal");
            Constrain(w,width,height,scale);Pump();
            var footer=Find<StackPanel>(w,"UpdateFooter")!;var close=Find<Button>(w,"UpdateComplete")!;
            var scroll=Find<ScrollViewer>(w,"UpdateBodyScroll")!;var rows=Find<StackPanel>(w,"UpdateNotesSummary")!;
            Check(w.ClientSize.Width<=width/scale-20+1&&w.ClientSize.Height<=height/scale-45+1&&Fits(w,footer)&&Fits(w,close),
                $"completion bounded and confirmation visible {width}x{height} @ {scale:P0}");
            Check(rows.Children.Count==5&&rows.GetVisualDescendants().OfType<TextBlock>().All(x=>!(x.Text??"").Contains("**")&&!(x.Text??"").Contains("https://untrusted")),
                "long release Markdown summary limited to five formatted points");
            var link=Find<Button>(w,"UpdateFullNotes")!;
            Check((string?)ToolTip.GetTip(link)==UpdateManager.GitHub+"/releases/tag/v1.6.1","complete release link uses fixed repository+validated tag");
            if(scale>1)
            {
                Check(scroll.Extent.Height>scroll.Viewport.Height,"long content is scrollable at reduced logical screen height");
                var before=close.TranslatePoint(default,w);
                scroll.Offset=new Vector(0,scroll.Extent.Height-scroll.Viewport.Height);Pump();
                Check(before==close.TranslatePoint(default,w)&&Fits(w,close)&&Fits(w,link),"scrolling reaches official notes while footer stays fixed");
                using(var frame=w.CaptureRenderedFrame()!)frame.Save(Path.Combine(output,$"complete-{width}x{height}-{scale*100:0}pct.png"));
            }
            Click(w,close);Wait(()=>t.IsCompleted,"actually dismiss completed modal at reduced size");
        }
    }
    internal static int Run(string output)
    {
        Directory.CreateDirectory(output);
        AppBuilder.Configure<App>().UseSkia().UseHeadless(new AvaloniaHeadlessPlatformOptions{UseHeadlessDrawing=false}).SetupWithoutStarting();
        var owner=new Window{Width=1024,Height=800};owner.Show();Pump();
        if(typeof(MainWindow).Assembly.GetType("ESP32CubeMX.Desktop.UpdateNotesDialog")!=null)CheckNoticeLayout(owner,output);
        // An isolated test apphost provides genuine PE headers for Authenticode inspection.
        // Do not invoke this file, any shell, or updater.Install in this GUI test.
        var bytes=File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory,"ESP32CubeMX.EspClockWorkspaceChecks.exe"));
        var release=new ReleaseUpdate("v9.9.9",new Version(9,9,9),"# Test-only\n- UI state checks",false,bytes.LongLength,Convert.ToHexString(SHA256.HashData(bytes)),false);
        using var fake=new TestHttp(bytes,true);using var updater=new UpdateManager(new Version(1,5,0),Path.Combine(output,"prepared-"+Guid.NewGuid().ToString("N")),fake);
        var (w,t)=Open(owner,updater,release,false);Click(w,Find<Button>(w,"UpdateDeferBeforeDownload")!);
        Wait(()=>t.IsCompleted,"later before download");
        Check(Get(Result(t),"Choice")?.ToString()=="Cancel"&&Get(Result(t),"InstallAuthorized") is false&&fake.Requests==0&&updater.Scheduled==null,"later before download neither fetches nor authorizes or schedules");
        (w,t)=Open(owner,updater,release,false);Click(w,Find<Button>(w,"UpdateDownload")!);
        Wait(()=>w.GetVisualDescendants().OfType<ProgressBar>().Any(x=>x.IsEffectivelyVisible&&x.Value>0&&x.Value<100),"stream transferred a real partial chunk");
        Check(!t.IsCompleted&&Find<TextBlock>(w,"UpdateReady")==null,"actual download progress follows partial byte transfer before inspection");
        using(var frame=w.CaptureRenderedFrame()!)frame.Save(Path.Combine(output,"partial-download.png"));
        fake.ContinueDownload();
        Wait(()=>Find<TextBlock>(w,"UpdateReady")!=null||t.IsCompleted,"download/inspection");
        Check(fake.Requests==1&&Find<TextBlock>(w,"UpdateReady")!=null&&!t.IsCompleted,"download verified then waits for a separate user decision");
        Check(Find<TextBlock>(w,"UpdateReady")!.Text=="更新包校验完成"&&Find<TextBlock>(w,"UpdateSignature")==null&&Find<CheckBox>(w,"UpdateUnsignedConsent")==null&&
            Find<Button>(w,"UpdateRestart")!.IsEffectivelyEnabled,"valid prepared package has one explicit install action and no duplicate warning card or checkbox");
        Check((Find<TextBlock>(w,"UpdateSystemInstallNote")?.Text??"").Contains("Windows 安装程序")&&
            w.GetVisualDescendants().OfType<TextBlock>().Where(x=>x.IsEffectivelyVisible).All(x=>!(x.Text??"").Contains("可信")&&!(x.Text??"").Contains("已签名")),
            "neutral notice preserves Windows checks without implying signed publisher");
        using(var image=w.CaptureRenderedFrame()!)image.Save(Path.Combine(output,"unsigned-ready.png"));
        Constrain(w,960,640,2);Pump();
        var footerSmall=Find<StackPanel>(w,"UpdateFooter")!;
        Check(Fits(w,footerSmall)&&Fits(w,Find<Button>(w,"UpdateRestart")!)&&Fits(w,Find<TextBlock>(w,"UpdateSystemInstallNote")!),"small 200% prepared stage keeps neutral OS notice and actions visible");
        using(var image=w.CaptureRenderedFrame()!)image.Save(Path.Combine(output,"unsigned-ready-200pct.png"));
        Click(w,Find<Button>(w,"UpdateDeferPrepared")!);Wait(()=>t.IsCompleted,"defer prepared");
        var prepared=Result(t);var path=(string)Get(prepared,"InstallerPath")!;
        Check(Get(prepared,"Choice")?.ToString()=="InstallLater"&&Get(prepared,"InstallAuthorized") is false&&UpdateManager.Verify(release,path),"later retains verified package without authorizing installation");
        updater.Schedule(release);
        int requests=fake.Requests;(w,t)=Open(owner,updater,release,true);
        Wait(()=>Find<TextBlock>(w,"UpdateReady")!=null||t.IsCompleted,"cached recovery");
        Check(fake.Requests==requests&&!t.IsCompleted&&Find<CheckBox>(w,"UpdateUnsignedConsent")==null&&Find<Button>(w,"UpdateRestart")!.IsEffectivelyEnabled,
            "startup recovery inspects local cache but waits for explicit current decision");
        var cachedCancel=w.GetVisualDescendants().OfType<Button>().Single(x=>x.IsEffectivelyVisible&&x.Content as string=="取消");
        Click(w,cachedCancel);Wait(()=>t.IsCompleted,"cancel recovered update");
        Check(Get(Result(t),"Choice")?.ToString()=="Cancel"&&Get(Result(t),"InstallAuthorized") is false,"cancel from cached ready never authorizes");
        (w,t)=Open(owner,updater,release,true);Wait(()=>Find<TextBlock>(w,"UpdateReady")!=null,"cached explicit decision");
        Click(w,Find<Button>(w,"UpdateRestart")!);Wait(()=>t.IsCompleted,"return confirmed result only");
        Check(Get(Result(t),"Choice")?.ToString()=="InstallNow"&&Get(Result(t),"InstallAuthorized") is true,"one explicit click authorizes this installation without invoking installer");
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
        Check(Get(Result(t),"Choice")?.ToString()=="Cancel"&&Get(Result(t),"InstallAuthorized") is false,"invalid confirmation cancellation launches nothing");
        // Trusted PE fixture: Microsoft-signed local .NET host. Read bytes only;
        // transport is fake, and no product installer or system prompt is started.
        string signedPath=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),"dotnet","dotnet.exe");
        if(File.Exists(signedPath))
        {
            byte[] signed=File.ReadAllBytes(signedPath);
            var signedRelease=release with {Tag="v9.9.11",Version=new Version(9,9,11),Size=signed.LongLength,Sha256=Convert.ToHexString(SHA256.HashData(signed))};
            using var goodFake=new TestHttp(signed);using var goodUpdater=new UpdateManager(new Version(1,5,0),Path.Combine(output,"signed-"+Guid.NewGuid().ToString("N")),goodFake);
            (w,t)=Open(owner,goodUpdater,signedRelease,false);Click(w,Find<Button>(w,"UpdateDownload")!);
            Wait(()=>Find<TextBlock>(w,"UpdateReady")!=null||t.IsCompleted,"signed PE preparation");
            string signedLocal=goodUpdater.CachedInstaller(signedRelease)??throw new Exception("Signed fixture cache absent");
            var signedInspection=UpdateManager.InspectInstaller(signedRelease,signedLocal);
            Console.WriteLine("Actual Microsoft .NET signature: "+signedInspection.Signature);
            if(signedInspection.Signature==InstallerSignatureStatus.Trusted)
            {
                Check(Find<TextBlock>(w,"UpdateSignature")==null&&Find<Button>(w,"UpdateRestart")!.IsEffectivelyEnabled,"trusted package uses same concise ready control, no duplicate trust card");
                Click(w,Find<Button>(w,"UpdateRestart")!);Wait(()=>t.IsCompleted,"trusted explicit action");
                Check(Get(Result(t),"InstallAuthorized") is true,"trusted package also requires explicit one-time click");
            }
            else
            {
                Check(!Find<Button>(w,"UpdateRestart")!.IsEffectivelyEnabled,"if machine cannot verify signed fixture it fails closed");
                w.Close();Wait(()=>t.IsCompleted,"blocked trusted fixture");
                Check(Get(Result(t),"InstallAuthorized") is false,"blocked signed fixture cannot authorize");
            }
        }
        owner.Close();Pump();Console.WriteLine(count+" update UX checks passed; no installer started.");return 0;
    }
}
