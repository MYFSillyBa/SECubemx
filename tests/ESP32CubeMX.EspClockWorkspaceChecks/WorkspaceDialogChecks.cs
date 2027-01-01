using System.Reflection;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;
using ESP32CubeMX.Desktop;

internal static class WorkspaceDialogChecks
{
    static readonly Type dialogs=typeof(MainWindow).Assembly.GetType("ESP32CubeMX.Desktop.WorkspaceDialogs",true)!;
    static readonly Type legacy=typeof(MainWindow).Assembly.GetType("ESP32CubeMX.Desktop.Stm32Window",true)!;
    const BindingFlags Methods=BindingFlags.Static|BindingFlags.NonPublic;
    const BindingFlags Fields=BindingFlags.Instance|BindingFlags.NonPublic;
    static int count;
    static void Pump(){Dispatcher.UIThread.RunJobs();AvaloniaHeadlessPlatform.ForceRenderTimerTick();Dispatcher.UIThread.RunJobs();}
    static void Wait(Func<bool> condition,string label)
    {
        var until=DateTime.UtcNow.AddSeconds(20);
        while(DateTime.UtcNow<until){Pump();if(condition())return;using var stop=new CancellationTokenSource(40);Dispatcher.UIThread.MainLoop(stop.Token);}
        throw new TimeoutException(label);
    }
    static void Check(bool ok,string label){if(!ok)throw new Exception(label);Console.WriteLine("PASS "+(++count)+": "+label);}
    static object Result(Task pending)
    {
        if(pending.IsFaulted)throw pending.Exception!;
        return pending.GetType().GetProperty("Result")!.GetValue(pending)!;
    }
    static Window ActiveDialog(Window owner)
    {
        Wait(()=>owner.OwnedWindows.Any(w=>w.IsVisible),"owned modal");
        return owner.OwnedWindows.Single(w=>w.IsVisible);
    }
    static void Click(Window w,string caption)
    {
        var b=w.GetVisualDescendants().OfType<Button>().Single(b=>b.IsEffectivelyVisible&&(string?)b.Content==caption);
        b.BringIntoView();Pump();
        var point=b.TranslatePoint(new Point(b.Bounds.Width/2,b.Bounds.Height/2),w)!.Value;
        w.MouseMove(point);w.MouseDown(point,MouseButton.Left);w.MouseUp(point,MouseButton.Left);Pump();
    }
    static Task Show(string name,params object[] args)=>(Task)dialogs.GetMethod(name,Methods)!.Invoke(null,args)!;
    static Window NewLegacy(string? path)
    {
        var w=(Window)Activator.CreateInstance(legacy,new object?[]{null})!;
        legacy.GetField("projectFile",Fields)!.SetValue(w,path);
        legacy.GetField("dirty",Fields)!.SetValue(w,true);
        w.Show();Pump();
        return w;
    }
    static bool Dirty(Window w)=>(bool)legacy.GetField("dirty",Fields)!.GetValue(w)!;
    static void CloseLegacy(Window w,string caption)
    {
        w.Close();Click(ActiveDialog(w),caption);
    }
    internal static int Run(string output)
    {
        Directory.CreateDirectory(output);
        AppBuilder.Configure<App>().UseSkia().UseHeadless(new AvaloniaHeadlessPlatformOptions{UseHeadlessDrawing=false}).SetupWithoutStarting();
        var owner=new Window{Width=900,Height=600,Content=new Button{Content="Owner"}};
        owner.Show();Pump();
        foreach(var esp in new[]{true,false})
        foreach(var (caption,expected) in new[]{("确认",true),("取消",false),("X",false)})
        {
            var task=Show("ConfirmAsync",owner,"确认测试","原提示",esp);
            var w=ActiveDialog(owner);
            var panel=(StackPanel)w.Content!;
            Check(w.Width==(esp?440:460)&&panel.Spacing==(esp?20:18)&&((StackPanel)panel.Children[1]).Spacing==(esp?10:8),
                $"confirm layout preserved, ESP={esp}");
            if(caption=="X")w.Close();else Click(w,caption);
            Wait(()=>task.IsCompleted,"confirm decision");
            Check((bool)Result(task)==expected&&owner.IsVisible,$"confirm {caption}, ESP={esp}");
        }
        foreach(var (caption,expected) in new[]{("保存","Save"),("不保存","Discard"),("取消","Cancel"),("X","Cancel")})
        {
            var task=Show("AskStm32SaveAsync",owner);
            var w=ActiveDialog(owner);
            var captions=((StackPanel)((StackPanel)w.Content!).Children[1]).Children.Cast<Button>().Select(b=>(string?)b.Content);
            Check(w.Width==500&&captions.SequenceEqual(new[]{"取消","不保存","保存"}),"same STM32 save control order and width");
            if(caption=="X")w.Close();else Click(w,caption);
            Wait(()=>task.IsCompleted,"STM32 save decision");
            Check(Result(task).ToString()==expected&&owner.IsVisible,"STM32 save dialog "+caption);
        }
        foreach(var caption in new[]{"确定","X"})
        {
            var task=Show("MessageAsync",owner,"错误提示","保存失败");
            var w=ActiveDialog(owner);
            Check(w.Width==560&&((TextBlock)((StackPanel)w.Content!).Children[0]).Text=="保存失败","error dialog keeps original text and size");
            if(caption=="X")w.Close();else Click(w,caption);
            Wait(()=>task.IsCompleted,"message dismissed");
            Check(!task.IsFaulted&&owner.IsVisible,"message dismissed "+caption);
        }
        owner.Close();Pump();

        // Exercise the real legacy STM32 window's close/save handlers, not just the dialog.
        string path=Path.Combine(output,"dialog-save-"+Guid.NewGuid().ToString("N")+".stmx");
        var legacyWindow=NewLegacy(path);
        CloseLegacy(legacyWindow,"取消");
        Wait(()=>!legacyWindow.OwnedWindows.Any(w=>w.IsVisible),"legacy cancel");
        Check(legacyWindow.IsVisible&&Dirty(legacyWindow)&&!File.Exists(path),"actual legacy close cancel neither saves nor closes");
        legacyWindow.Close();ActiveDialog(legacyWindow).Close();
        Wait(()=>!legacyWindow.OwnedWindows.Any(w=>w.IsVisible),"legacy X");
        Check(legacyWindow.IsVisible&&Dirty(legacyWindow)&&!File.Exists(path),"actual legacy close X neither saves nor closes");
        CloseLegacy(legacyWindow,"保存");
        Wait(()=>!legacyWindow.IsVisible,"legacy saved and closed");
        Check(File.Exists(path)&&!Dirty(legacyWindow),"actual legacy save wrote project and permits close");

        string discardPath=Path.Combine(output,"dialog-discard-"+Guid.NewGuid().ToString("N")+".stmx");
        legacyWindow=NewLegacy(discardPath);
        CloseLegacy(legacyWindow,"不保存");
        Wait(()=>!legacyWindow.IsVisible,"legacy discarded");
        Check(!File.Exists(discardPath),"actual legacy discard closes without writing");

        // A regular file cannot contain a child project: deterministic SaveProjectStore failure.
        string impossible=Path.Combine(path,"cannot-save.stmx");
        legacyWindow=NewLegacy(impossible);
        CloseLegacy(legacyWindow,"保存");
        var error=ActiveDialog(legacyWindow);
        Check(error.Title=="保存失败"&&Dirty(legacyWindow)&&legacyWindow.IsVisible,"actual failing save leaves owner dirty and visible");
        Click(error,"确定");
        Wait(()=>!legacyWindow.OwnedWindows.Any(w=>w.IsVisible),"save failure dismissed");
        Check(legacyWindow.IsVisible&&Dirty(legacyWindow),"save failure does not authorize closing");
        CloseLegacy(legacyWindow,"不保存");
        Wait(()=>!legacyWindow.IsVisible,"discard after failed save");
        Console.WriteLine(count+" workspace dialog checks passed; "+output);
        return 0;
    }
}
