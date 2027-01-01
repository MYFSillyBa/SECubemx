using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Interactivity;
using Avalonia.LogicalTree;
using Avalonia.Threading;
using ESP32CubeMX.Core;
using ESP32CubeMX.Desktop;
using System.Reflection;

internal static class Program
{
    [STAThread] private static int Main()
    {
        AppBuilder.Configure<App>().UseSkia().UseHeadless(new AvaloniaHeadlessPlatformOptions{UseHeadlessDrawing=false}).SetupWithoutStarting();
        var window=new MainWindow();
        const BindingFlags flags=BindingFlags.Instance|BindingFlags.NonPublic;
        var type=window.GetType();
        var model=new ProjectConfig{BoardDevices=[new(){Name="device1"}],ApplicationActions=[new(){Name="action1"}],
            Firmware=new(){Variables=new(){{"counter",0}},Scenarios=[new(){Name="case1"}]}};
        type.GetField("project",flags)!.SetValue(window,model);type.GetField("hasProject",flags)!.SetValue(window,true);
        var tabs=(TabControl)type.GetField("engineeringTabs",flags)!.GetValue(window)!;
        int good=0,bad=0;
        void Page(int index){tabs.SelectedIndex=index;type.GetMethod("DrawEngineeringPage",flags)!.Invoke(window,null);}
        void Click(string label){var area=(StackPanel)type.GetField("engineeringContent",flags)!.GetValue(window)!;
            var b=area.GetLogicalDescendants().OfType<Button>().Single(x=>Equals(x.Content,label));
            b.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));Dispatcher.UIThread.RunJobs();}
        void Assert(bool v,string msg){Console.WriteLine((v?"PASS ":"FAIL ")+msg);if(v)good++;else bad++;}
        Page(1);Click("添加板级设备");Click("添加业务动作");Page(3);Click("添加场景");
        Assert(model.BoardDevices.Select(x=>x.Name).SequenceEqual(["device1","device0"]),"workspace button fills free device0 without duplicating device1");
        Assert(model.ApplicationActions.Select(x=>x.Name).SequenceEqual(["action1","action0"]),"workspace button fills free action0 without duplicating action1");
        Assert(model.Firmware!.Scenarios.Select(x=>x.Name).SequenceEqual(["case1","case0"]),"simulation button fills free case0 without duplicating case1");
        Console.WriteLine($"RESULT passed={good} failed={bad}");return bad==0?0:1;
    }
}
