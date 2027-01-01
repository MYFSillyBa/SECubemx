using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using Avalonia.VisualTree;
using ESP32CubeMX.Desktop;
using ESP32CubeMX.Updater;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Net;

internal static class Program{
    static bool native;
    static int checks;
    static string root="";
    static readonly Assembly product=typeof(MainWindow).Assembly;
    static readonly BindingFlags members=BindingFlags.Static|BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic;
    static Type T(string n)=>product.GetType("ESP32CubeMX.Desktop."+n,true)!;
    static object? Call(string type,string method,params object?[] args)=>T(type).GetMethods(members).Single(x=>x.Name==method&&x.GetParameters().Length==args.Length).Invoke(null,args);
    static void Check(bool ok,string m){if(!ok)throw new InvalidOperationException("FAIL "+m);Console.WriteLine("PASS "+(++checks)+": "+m);}
    static void Pump(int ms=100){
        Dispatcher.UIThread.RunJobs();
        using var cts=new CancellationTokenSource(ms);
        Dispatcher.UIThread.MainLoop(cts.Token);
        if(!native)AvaloniaHeadlessPlatform.ForceRenderTimerTick();
        Dispatcher.UIThread.RunJobs();
    }
    static void Wait(Func<bool> cond,string desc,int sec=15){
        var sw=System.Diagnostics.Stopwatch.StartNew();
        while(!cond()&&sw.Elapsed.TotalSeconds<sec)Pump(100);
        if(!cond())throw new TimeoutException(desc);
    }
    static TControl? Find<TControl>(Window w,string id) where TControl:Control=>w.GetVisualDescendants().OfType<TControl>().SingleOrDefault(x=>AutomationProperties.GetAutomationId(x)==id&&x.IsEffectivelyVisible);
    static Rect Relative(Window w,Control c){
        var p=c.TranslatePoint(default(Point),w)??throw new InvalidOperationException("detached control "+AutomationProperties.GetAutomationId(c));
        return new Rect(p,c.Bounds.Size);
    }
    static bool Contained(Rect outer,Rect inner)=>inner.Height>0&&inner.Width>0&&inner.X>=outer.X-1&&inner.Y>=outer.Y-1&&inner.Right<=outer.Right+1&&inner.Bottom<=outer.Bottom+1;
    static void Limit(Window w,PixelSize screen,double scale)=>Call("UpdateWindowLayout","LimitToWorkArea",w,screen,scale,600d);
    static string Markdown(bool unbroken){
        var b=new StringBuilder("# 测试用更新说明（非真实发布）\n\n");
        // Deliberately overlong Chinese, text-elements with surrogate pairs, and external Markdown link syntax.
        for(int i=0;i<300;i++){
            b.Append("- **更新要点 ").Append(i).Append("** [请勿访问](https://example.invalid/untrusted) ");
            b.Append(unbroken?string.Concat(Enumerable.Repeat("超长更新说明测试🚀",180)):"时钟树更新，修复设备时钟频率及软件更新交互。");b.Append('\n');
        }
        b.Append("~~~text\n忽略代码围栏里的说明\n~~~\n");
        return b.ToString();
    }
    static Window Completed(string notes,string? tag,bool complete=true)=>(Window)Activator.CreateInstance(T("UpdateNotesDialog"),"QA 更新完成","SECubemx 测试更新完成",notes,tag,complete)!;
    static Window Update(UpdateManager u,ReleaseUpdate release,bool ready)=>(Window)Activator.CreateInstance(T("UpdateDialog"),u,release,new Version(1,6,0),CancellationToken.None,ready)!;
    static void CheckSummary(Window w,string label){
        var summary=Find<StackPanel>(w,"UpdateNotesSummary");
        Check(summary is not null&&summary.Children.Count is >=1 and <=5,label+" summary limited to 5 rows");
        var text=summary!.GetVisualDescendants().OfType<TextBlock>().Select(t=>t.Text??"").ToArray();
        Check(text.Length>0&&text.All(t=>new System.Globalization.StringInfo(t).LengthInTextElements<=133)&&text.All(t=>!t.Contains("https://example.invalid")),label+" bounded text elements and no untrusted Markdown link destination");
        var link=Find<Button>(w,"UpdateFullNotes");
        var tip=link is null?null:ToolTip.GetTip(link) as string;
        Check(tip==UpdateManager.GitHub+"/releases/tag/v9.9.9",label+" full notes uses fixed trusted official release URL");
    }
    static void Layout(Window w,string label,PixelSize screen,double scale,string[] actions, bool summary,bool requireScroll,bool unsigned){
        Limit(w,screen,scale);
        w.ShowActivated=false;
        if(!w.IsVisible)w.Show();
        Pump(250);
        // Model screen work area after showing; direct test omits auto-monitor handler on purpose.
        Limit(w,screen,scale);
        Pump(150);
        var client=new Rect(w.ClientSize);
        var maxW=screen.Width/scale-28;
        var maxH=Math.Min(760,screen.Height/scale-60);
        Check(w.ClientSize.Width<=maxW+1&&w.ClientSize.Height<=maxH+1,label+" window fits simulated work area at "+scale);
        var body=Find<ScrollViewer>(w,"UpdateBodyScroll")??throw new InvalidOperationException("missing body");
        var footer=Find<StackPanel>(w,"UpdateFooter")??throw new InvalidOperationException("missing footer");
        var fb=Relative(w,footer);var bb=Relative(w,body);
        Check(Contained(client,bb)&&Contained(client,fb)&&bb.Bottom<=fb.Y+1,label+" body and footer geometry inside non-overlapping client");
        foreach(var id in actions){
            var b=Find<Control>(w,id)??throw new InvalidOperationException(label+" absent "+id);
            Check(Contained(client,Relative(w,b))&&Contained(fb,Relative(w,b)),label+" action "+id+" visible in pinned footer");
        }
        if(unsigned){
            var ready=Find<TextBlock>(w,"UpdateReady");
            var restart=Find<Button>(w,"UpdateRestart")!;
            Check(ready is not null&&(ready.Text??"").Contains("更新包校验完成"),label+" normal ready headline is concise");
            Check(Find<CheckBox>(w,"UpdateUnsignedConsent") is null&&Find<TextBlock>(w,"UpdateSignature") is null,label+" no duplicate checkbox or warning card on valid ready page");
            Check(restart.IsEffectivelyEnabled,label+" actual Restart and update remains accessible and is explicit authorization");
        }
        if(summary)CheckSummary(w,label);
        var overflow=body.Extent.Height-body.Viewport.Height;
        if(requireScroll)Check(overflow>2,label+" oversized content has a real scroll extent");
        if(overflow>2){
            var footerBefore=Relative(w,footer);
            body.Offset=new Vector(0,overflow);
            Pump(100);
            Check(body.Offset.Y>1&&Math.Abs(Relative(w,footer).Y-footerBefore.Y)<1,label+" scrolling body keeps footer stationary");
        }
        if(native&&OperatingSystem.IsWindows()){
            var handle=w.TryGetPlatformHandle()?.Handle??IntPtr.Zero;
            var dpi=GetDpiForWindow(handle);
            if(GetWindowRect(handle,out var rect))Console.WriteLine($"NATIVE {label} dpi={dpi} rect={rect.R-rect.L}x{rect.B-rect.T} client={w.ClientSize}");
            Check(dpi>0,label+" genuine Windows window DPI");
        }
        if(!native&&label.Contains("1280x680")&&label.Contains("ultra")){
            using var img=w.CaptureRenderedFrame();img?.Save(Path.Combine(root,label.Replace("@","_")+".png"));
        }
        Console.WriteLine("MEASURE "+JsonSerializer.Serialize(new{label,scale,work=new{screen.Width,screen.Height},window=new{w.ClientSize.Width,w.ClientSize.Height},body=new{bb.X,bb.Y,bb.Width,bb.Height},footer=new{fb.X,fb.Y,fb.Width,fb.Height},overflow}));
    }
    static void Click(Window w,Control c){
        var point=c.TranslatePoint(new Point(c.Bounds.Width/2,c.Bounds.Height/2),w)??throw new InvalidOperationException("no hit point");
        w.MouseMove(point);w.MouseDown(point,MouseButton.Left);w.MouseUp(point,MouseButton.Left);Pump(100);
    }
    static void ActualActions(Window w,string label,bool summary,string action,bool ready=false){
        if(native)return;
        if(summary){
            var link=Find<Button>(w,"UpdateFullNotes")!;
            var body=Find<ScrollViewer>(w,"UpdateBodyScroll")!;
            var footer=Find<StackPanel>(w,"UpdateFooter")!;
            var before=Relative(w,footer);
            link.BringIntoView();Pump(100);
            Check(link.IsEffectivelyEnabled&&Contained(Relative(w,body),Relative(w,link))&&Math.Abs(before.Y-Relative(w,footer).Y)<1,label+" trusted notes link can be brought fully into view without moving action buttons");
            // Do not invoke an external URL. Only the layout and fixed tooltip are checked.
        }
        if(ready){
            Check(Find<Button>(w,"UpdateRestart")!.IsEffectivelyEnabled,label+" actual restart ready for explicit click");
        }
        Click(w,Find<Button>(w,action)!);
        Wait(()=>!w.IsVisible,label+" real action click closes window");
        Check(!w.IsVisible,label+" real "+action+" click remains usable in narrow work area");
        if(ready){
            var tcs=w.GetType().GetField("completion",members)!.GetValue(w)!;
            var task=(Task)tcs.GetType().GetProperty("Task")!.GetValue(tcs)!;
            Check(task.IsCompletedSuccessfully,label+" only update request returned");
            var r=task.GetType().GetProperty("Result")!.GetValue(task)!;
            Check(r.GetType().GetProperty("Choice")!.GetValue(r)?.ToString()=="InstallNow"&&r.GetType().GetProperty("InstallAuthorized")!.GetValue(r) is true,label+" explicit restart click returned authorization, no installation invoked");
        }
    }
    static object CompletedRequest(Window w){
        var c=w.GetType().GetField("completion",members)!.GetValue(w)!;
        var task=(Task)c.GetType().GetProperty("Task")!.GetValue(c)!;
        if(!task.IsCompletedSuccessfully)throw new InvalidOperationException("No closed update request");
        return task.GetType().GetProperty("Result")!.GetValue(task)!;
    }
    static void AssertNotAuthorized(Window w,string expected,string label){
        var r=CompletedRequest(w);
        Check(r.GetType().GetProperty("Choice")!.GetValue(r)?.ToString()==expected&&r.GetType().GetProperty("InstallAuthorized")!.GetValue(r) is false,label+" choice="+expected+" returns no install authorization");
    }
    static Button CancelButton(Window w)=>w.GetVisualDescendants().OfType<Button>().Single(x=>x.IsEffectivelyVisible&&x.Content as string=="取消");
    static void ExtraReadyActions(UpdateManager u,ReleaseUpdate release,PixelSize screen,double scale){
        // A checkbox-free ready screen is not authorization until Restart is actually clicked.
        foreach(var mode in new[]{"cancel","later","window-close"}){
            var w=Update(u,release,true);string label="960x640@2-ultra-prepared-"+mode;
            try{
                Limit(w,screen,scale);w.Show();Wait(()=>Find<TextBlock>(w,"UpdateReady")!=null,label);
                Layout(w,label,screen,scale,["UpdateDeferPrepared","UpdateRestart"],false,false,true);
                var tcs=w.GetType().GetField("completion",members)!.GetValue(w)!;
                var task=(Task)tcs.GetType().GetProperty("Task")!.GetValue(tcs)!;
                Check(!task.IsCompleted,label+" ready alone does not produce an install request");
                if(mode=="cancel"){
                    var cancel=CancelButton(w);Check(Contained(new Rect(w.ClientSize),Relative(w,cancel)),label+" Cancel remains visible");
                    if(!native)Click(w,cancel);else w.Close();
                }else if(mode=="later"&&!native)Click(w,Find<Button>(w,"UpdateDeferPrepared")!);
                else w.Close();
                Wait(()=>!w.IsVisible,label+" closes");
                AssertNotAuthorized(w,mode=="later"&&!native?"InstallLater":"Cancel",label);
            }finally{if(w.IsVisible)w.Close();Pump(50);}
        }
    }
    [STAThread] static int Main(string[] args){
      try{
        if(args.Length!=3)throw new ArgumentException("Usage: UpdateLayoutChecks <headless|native> <new output dir> <known unsigned installer; inspect only>");
        native=args[0]=="native";if(!native&&args[0]!="headless")throw new ArgumentException("mode");
        root=Path.GetFullPath(args[1]);if(Directory.Exists(root)||File.Exists(root))throw new InvalidOperationException("use new directory");Directory.CreateDirectory(root);
        if(native)AppBuilder.Configure<App>().UsePlatformDetect().LogToTrace().SetupWithoutStarting();
        else AppBuilder.Configure<App>().UseSkia().UseHeadless(new AvaloniaHeadlessPlatformOptions{UseHeadlessDrawing=false}).SetupWithoutStarting();
        var fixture=Path.GetFullPath(args[2]);var h=Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(fixture)));
        string home=Path.Combine(root,"fake-cache");
        var cache=Path.Combine(home,"9.9.9");Directory.CreateDirectory(cache);
        File.Copy(fixture,Path.Combine(cache,UpdateManager.InstallerAsset));
        using var u=new UpdateManager(new Version(1,6,0),home,new NeverDownload());
        var screens=native?new[]{(new PixelSize(1366,720),1.5),(new PixelSize(1280,680),2d)}:new[]{(new PixelSize(1920,1040),1d),(new PixelSize(1920,1040),1.5),(new PixelSize(1920,1040),2d),(new PixelSize(1366,720),1.5),(new PixelSize(1280,680),2d),(new PixelSize(960,640),2d)};
        var official=(string)Call("UpdateReleaseSummary","OfficialReleaseUrl","https://example.invalid/attacker")!;
        Check(official==UpdateManager.GitHub+"/releases","invalid release tag falls back to fixed GitHub releases URL");
        foreach(bool ultra in new[]{false,true}){
            var notes=Markdown(ultra);
            var release=new ReleaseUpdate("v9.9.9",new Version(9,9,9),notes,false,new FileInfo(fixture).Length,h,true);
            foreach(var (screen,scale) in screens){
                var key=$"{screen.Width}x{screen.Height}@{scale}-{(ultra?"ultra":"long")}";
                var w=Completed(notes,release.Tag);
                try{Layout(w,key+"-completed",screen,scale,["UpdateComplete"],true,false,false);ActualActions(w,key+"-completed",true,"UpdateComplete");}finally{if(w.IsVisible)w.Close();Pump(50);}
                w=Update(u,release,false);
                try{Layout(w,key+"-discovery",screen,scale,["UpdateDeferBeforeDownload","UpdateDownload"],true,false,false);ActualActions(w,key+"-discovery",true,"UpdateDeferBeforeDownload");}finally{if(w.IsVisible)w.Close();Pump(50);}
                w=Update(u,release,true);
                try{
                    Limit(w,screen,scale);w.ShowActivated=false;w.Show();
                    Wait(()=>Find<TextBlock>(w,"UpdateReady")!=null,key+" ready from verified cache");
                    Layout(w,key+"-prepared",screen,scale,["UpdateDeferPrepared","UpdateRestart"],false,false,true);
                    ActualActions(w,key+"-prepared",false,"UpdateRestart",true);
                }finally{if(w.IsVisible)w.Close();Pump(50);}
            }
        }
        var latest=new ReleaseUpdate("v9.9.9",new Version(9,9,9),Markdown(true),false,new FileInfo(fixture).Length,h,true);
        ExtraReadyActions(u,latest,new PixelSize(960,640),2);
        var invalidHome=Path.Combine(root,"invalid-ready-cache");
        var invalidDir=Path.Combine(invalidHome,"9.9.10");Directory.CreateDirectory(invalidDir);
        string bad=Path.Combine(invalidDir,UpdateManager.InstallerAsset);File.WriteAllText(bad,"not an executable");
        var badRelease=new ReleaseUpdate("v9.9.10",new Version(9,9,10),Markdown(true),false,new FileInfo(bad).Length,Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(bad))),true);
        using(var invalidManager=new UpdateManager(new Version(1,6,0),invalidHome,new NeverDownload())){
            var w=Update(invalidManager,badRelease,true);
            try{
                Limit(w,new PixelSize(960,640),2);w.Show();Wait(()=>Find<TextBlock>(w,"UpdateReady")!=null,"invalid fixture view");
                Layout(w,"960x640@2-ultra-invalid",new PixelSize(960,640),2,["UpdateDeferPrepared","UpdateRestart"],false,false,false);
                var heading=Find<TextBlock>(w,"UpdateReady");var signature=Find<TextBlock>(w,"UpdateSignature");
                Check(heading?.Text?.Contains("无法安装")==true&&signature is not null&&Find<CheckBox>(w,"UpdateUnsignedConsent") is null,"invalid matching digest remains specifically and visibly blocked");
                Check(Find<Button>(w,"UpdateRestart")!.IsEffectivelyEnabled==false&&Find<Button>(w,"UpdateDeferPrepared")!.IsEffectivelyEnabled==false,"invalid package cannot restart or be deferred for install");
                if(!native)Click(w,CancelButton(w));else w.Close();Wait(()=>!w.IsVisible,"invalid cancelled");
                AssertNotAuthorized(w,"Cancel","invalid ready");
            }finally{if(w.IsVisible)w.Close();Pump(50);}
        }
        // Failure/info dialog keeps body scrollable even for an intentionally unbroken ultra-long error.
        var error=Completed(Markdown(true),null,false);
        try{Layout(error,"1280x680@2-ultra-error",new PixelSize(1280,680),2,["UpdateComplete"],false,true,false);}finally{error.Close();Pump(50);}
        Check(u.Scheduled is null&&!u.HasCompletedUpdate,"test did not schedule or execute installation");
        Console.WriteLine($"{checks} independent layout checks passed, mode={(native?"native Win32":"headless simulated logical work area")}");return 0;
      }catch(Exception e){Console.Error.WriteLine(e);return 1;}
    }
    [StructLayout(LayoutKind.Sequential)]struct WinRect{public int L,T,R,B;}
    [DllImport("user32.dll")]static extern uint GetDpiForWindow(IntPtr h);
    [DllImport("user32.dll")]static extern bool GetWindowRect(IntPtr h,out WinRect rect);
    sealed class NeverDownload:HttpMessageHandler{
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,CancellationToken token)=>throw new InvalidOperationException("layout test must use only cache, no network");
    }
}