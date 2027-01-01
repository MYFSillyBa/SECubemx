using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;

namespace ESP32CubeMX.Desktop;

// A result-less close (e.g. the window's X) must never authorize a destructive action.
internal enum Stm32SaveChoice { Cancel = 0, Save, Discard }

internal static class WorkspaceDialogs
{
    private static Window Create(string title,double width) => new()
    {
        Title=title,Icon=Ui.AppIcon,Width=width,SizeToContent=SizeToContent.Height,
        WindowStartupLocation=WindowStartupLocation.CenterOwner,CanResize=false,Background=Ui.Panel,Foreground=Ui.Ink
    };

    private static void SetContent(Window dialog,string message,double bodySpacing,double actionSpacing,params Button[] buttons)
    {
        var caozuoJi=new StackPanel{Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Right,Spacing=actionSpacing};
        foreach(var anniu in buttons)caozuoJi.Children.Add(anniu);
        dialog.Content=new StackPanel
        {
            Spacing=bodySpacing,Margin=new Thickness(22),
            Children={new TextBlock{Text=message,TextWrapping=TextWrapping.Wrap},caozuoJi}
        };
    }

    internal static Task<bool> ConfirmAsync(Window owner,string title,string message,bool espLayout)
    {
        var duihuakuang=Create(title,espLayout?440:460);
        var no=new Button{Content="取消"};
        no.Click+=(_,_)=>duihuakuang.Close(false);
        var yes=new Button{Content="确认"};
        yes.Click+=(_,_)=>duihuakuang.Close(true);
        SetContent(duihuakuang,message,espLayout?20:18,espLayout?10:8,no,yes);
        return duihuakuang.ShowDialog<bool>(owner);
    }

    internal static Task<Stm32SaveChoice> AskStm32SaveAsync(Window owner)
    {
        var duihuakuang=Create("STM32 工程尚未保存",500);
        var save=new Button{Content="保存"};
        save.Click+=(_,_)=>duihuakuang.Close(Stm32SaveChoice.Save);
        var discard=new Button{Content="不保存"};
        discard.Click+=(_,_)=>duihuakuang.Close(Stm32SaveChoice.Discard);
        var cancel=new Button{Content="取消"};
        cancel.Click+=(_,_)=>duihuakuang.Close(Stm32SaveChoice.Cancel);
        SetContent(duihuakuang,"是否保存 STM32 工程？",18,8,cancel,discard,save);
        return duihuakuang.ShowDialog<Stm32SaveChoice>(owner);
    }

    internal static Task MessageAsync(Window owner,string title,string message)
    {
        var duihuakuang=Create(title,560);
        var ok=new Button{Content="确定"};
        ok.Click+=(_,_)=>duihuakuang.Close();
        SetContent(duihuakuang,message,18,0,ok);
        return duihuakuang.ShowDialog(owner);
    }
}
