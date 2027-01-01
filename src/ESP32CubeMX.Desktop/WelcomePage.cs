using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Media;
using ESP32CubeMX.Core;

namespace ESP32CubeMX.Desktop;

internal sealed class WelcomePage : UserControl
{
    public event Action? NewRequested;
    public event Action? OpenRequested;
    public event Action? ImportRequested;
    public event Action? ImportFileRequested;
    public event Action? NewStm32Requested;
    public event Action? OpenStm32Requested;
    public event Action<RecentProject>? RecentRequested;
    public event Action? ClearRecentRequested;

    private readonly RecentProjectStore lishi;
    private readonly StackPanel zuijinJi=new(){Spacing=8};
    private readonly Button qingkong=new(){Content="清空记录",FontSize=12,Foreground=Ui.Muted,Background=Brushes.Transparent,BorderThickness=new Thickness(0),Padding=new Thickness(6,4)};

    public WelcomePage() : this(RecentProjectStore.Default) { }

    internal WelcomePage(RecentProjectStore history)
    {
        lishi=history;
        // The project center gives real project entry points and continuation equal space:
        // primary new-project action, secondary file/import actions, tertiary history controls.
        // Reuse the desktop light-theme palette, 8/12/16/24 spacing, and existing button tokens.
        var gen=new StackPanel{MaxWidth=1100,Spacing=20,Margin=new Thickness(24),HorizontalAlignment=HorizontalAlignment.Stretch};
        var tou=new Grid{ColumnDefinitions=new("Auto,*"),ColumnSpacing=16,VerticalAlignment=VerticalAlignment.Center};
        tou.Children.Add(new Border{Width=64,Height=64,CornerRadius=new CornerRadius(14),ClipToBounds=true,
            Child=new Image{Source=Ui.AppBitmap,Stretch=Stretch.Uniform}});
        var biaoti=new StackPanel{Spacing=4,VerticalAlignment=VerticalAlignment.Center,Children={
            new TextBlock{Text="欢迎使用 SECubemx",FontSize=28,FontWeight=FontWeight.SemiBold,Foreground=Ui.Ink},
            new TextBlock{Text="工程中心 · 新建、打开或继续硬件配置",FontSize=14,Foreground=Ui.Muted,TextWrapping=TextWrapping.Wrap}}};
        Grid.SetColumn(biaoti,1);tou.Children.Add(biaoti);gen.Children.Add(tou);

        var buju=new Grid{ColumnDefinitions=new("1*,1.15*"),ColumnSpacing=16};
        var kaishi=new StackPanel{Spacing=16};
        kaishi.Children.Add(biaotiWenben("开始配置"));
        kaishi.Children.Add(pingtaiKa("ESP32","引脚、时钟、外设与 ESP-IDF / PlatformIO 工程",
            dongzuo("新建 ESP32 工程",()=>NewRequested?.Invoke(),true),
            dongzuo("打开 ESP32 工程",()=>OpenRequested?.Invoke())));
        kaishi.Children.Add(pingtaiKa("STM32","原生器件工作台与已支持的 CMake / Keil 工程",
            dongzuo("新建 STM32 工程",()=>NewStm32Requested?.Invoke()),
            dongzuo("打开 STM32 工程（.stmx / .ioc）…",()=>OpenStm32Requested?.Invoke(),compact:true)));
        kaishi.Children.Add(new Border{Height=1,Background=Ui.Edge});
        kaishi.Children.Add(new StackPanel{Spacing=8,Children={
            biaotiWenben("从原理图开始",15),
            new TextBlock{Text="选择实时连接，或导入已保存的 JSON 快照。",FontSize=12,Foreground=Ui.Muted,TextWrapping=TextWrapping.Wrap},
            dongzuo("从嘉立创EDA导入",()=>ImportRequested?.Invoke()),
            dongzuo("导入原理图快照 JSON…",()=>ImportFileRequested?.Invoke())}});
        buju.Children.Add(kapian(kaishi));

        var jiluTou=new Grid{ColumnDefinitions=new("*,Auto"),ColumnSpacing=8};
        jiluTou.Children.Add(new StackPanel{Spacing=3,Children={biaotiWenben("最近工程"),
            new TextBlock{Text="继续上次成功打开或保存的工程。",Foreground=Ui.Muted,FontSize=12,TextWrapping=TextWrapping.Wrap}}});
        qingkong.Click+=(_,_)=>ClearRecentRequested?.Invoke();
        ToolTip.SetTip(qingkong,"只清除最近工程记录，不删除工程文件。");
        AutomationProperties.SetAutomationId(qingkong,"ClearRecentProjects");
        Grid.SetColumn(qingkong,1);jiluTou.Children.Add(qingkong);
        var jiluMianban=new StackPanel{Spacing=12,Children={jiluTou,new ScrollViewer{
            Content=zuijinJi,MaxHeight=330,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled,
            VerticalScrollBarVisibility=ScrollBarVisibility.Auto}}};
        var jiluKa=kapian(jiluMianban);Grid.SetColumn(jiluKa,1);buju.Children.Add(jiluKa);
        gen.Children.Add(buju);
        gen.Children.Add(new TextBlock{Text="最近记录仅保存在本机；移除记录不会删除项目。",Foreground=Ui.Muted,FontSize=11.5,TextWrapping=TextWrapping.Wrap});
        Content=new ScrollViewer{Content=gen,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};
        RefreshRecent();
    }

    internal void RefreshRecent()
    {
        zuijinJi.Children.Clear();
        var jiluJi=lishi.Read();
        qingkong.IsEnabled=jiluJi.Count>0;
        if(jiluJi.Count==0)
        {
            zuijinJi.Children.Add(new Border{Background=Ui.Subtle,CornerRadius=new CornerRadius(10),Padding=new Thickness(20),Child=
                new StackPanel{Spacing=6,Children={
                    biaotiWenben("暂无最近工程",16),
                    new TextBlock{Text="成功打开或保存工程后，工程会出现在这里。",Foreground=Ui.Muted,FontSize=13,TextWrapping=TextWrapping.Wrap}}}});
            return;
        }
        foreach(var jilu in jiluJi)
        {
            var xinxi=new Grid{ColumnDefinitions=new("*,Auto"),ColumnSpacing=8};
            var mingcheng=new TextBlock{Text=jilu.Name,FontSize=14,FontWeight=FontWeight.SemiBold,Foreground=Ui.Ink,TextTrimming=TextTrimming.CharacterEllipsis};
            var lujing=new TextBlock{Text=jilu.Path,FontSize=11.5,Foreground=Ui.Muted,TextTrimming=TextTrimming.CharacterEllipsis};
            ToolTip.SetTip(lujing,jilu.Path);
            xinxi.Children.Add(new StackPanel{Spacing=3,Children={mingcheng,lujing,new TextBlock{
                Text=$"{(jilu.Kind==ProjectHistoryKind.Esp32?"ESP32":"STM32")} · {jilu.LastUsedUtc.ToLocalTime():yyyy-MM-dd HH:mm}",
                FontSize=11.5,Foreground=Ui.Muted}}});
            var dakai=dongzuo("打开",()=>RecentRequested?.Invoke(jilu),compact:true);
            AutomationProperties.SetName(dakai,"打开最近工程 "+jilu.Name);
            AutomationProperties.SetAutomationId(dakai,"RecentOpen");
            var yichu=dongzuo("移除",()=>{if(lishi.Remove(jilu.Path))RefreshRecent();},compact:true);
            AutomationProperties.SetName(yichu,"移除最近工程 "+jilu.Name);
            AutomationProperties.SetAutomationId(yichu,"RecentRemove");
            ToolTip.SetTip(yichu,"仅移除记录，不删除文件");
            var caozuoJi=new StackPanel{Orientation=Orientation.Horizontal,Spacing=4,VerticalAlignment=VerticalAlignment.Center,Children={dakai,yichu}};
            Grid.SetColumn(caozuoJi,1);xinxi.Children.Add(caozuoJi);
            zuijinJi.Children.Add(new Border{Background=Ui.Subtle,BorderBrush=Ui.Edge,BorderThickness=new Thickness(1),
                CornerRadius=new CornerRadius(8),Padding=new Thickness(12),Child=xinxi});
        }
    }

    private static TextBlock biaotiWenben(string text,double size=19)=>new(){Text=text,FontSize=size,FontWeight=FontWeight.SemiBold,Foreground=Ui.Ink};

    private static Control pingtaiKa(string name,string description,params Button[] buttons)
    {
        var caozuoJi=new WrapPanel{Orientation=Orientation.Horizontal};
        foreach(var anniu in buttons){anniu.Margin=new Thickness(0,0,6,6);caozuoJi.Children.Add(anniu);}
        return new StackPanel{Spacing=7,Children={biaotiWenben(name,16),new TextBlock{Text=description,Foreground=Ui.Muted,
            FontSize=12,TextWrapping=TextWrapping.Wrap},caozuoJi}};
    }

    private static Border kapian(Control content)=>new(){Background=Ui.Panel,BorderBrush=Ui.Edge,BorderThickness=new Thickness(1),
        CornerRadius=new CornerRadius(12),Padding=new Thickness(20),Child=content};

    private static Button dongzuo(string title,Action run,bool primary=false,bool compact=false)
    {
        var anniu=primary?Ui.PrimaryButton(title):Ui.SecondaryButton(title);
        anniu.Padding=compact?new Thickness(8,5):new Thickness(12,7);
        anniu.FontSize=compact?12:13;
        anniu.Click+=(_,_)=>run();
        return anniu;
    }
}
