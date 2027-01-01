using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using ESP32CubeMX.Core;

namespace ESP32CubeMX.Desktop;

internal sealed class GenerationPlanWindow:Window
{
    internal static Task<bool> ConfirmAsync(Window owner,GenerationPlan plan)
        =>new GenerationPlanWindow(plan).ShowDialog<bool>(owner);

    private static T Id<T>(T control,string id) where T:Control
    { AutomationProperties.SetAutomationId(control,id);return control; }
    private static TextBlock Text(string text,double size=13,IBrush? color=null)=>new()
    {Text=text,FontSize=size,Foreground=color??Ui.Ink,TextWrapping=TextWrapping.Wrap};

    private static (string Label,IBrush Color) Describe(GenerationOperation action)=>action switch
    {
        GenerationOperation.Create=>("新建",Ui.Accent),
        GenerationOperation.Update=>("更新",Ui.Accent),
        GenerationOperation.MergeUserCode=>("合并用户区",Ui.Accent),
        GenerationOperation.Preserve=>("保留",Ui.Muted),
        GenerationOperation.Delete=>("删除",Brush.Parse("#9A4D18")),
        GenerationOperation.Unchanged=>("无变化",Ui.Muted),
        _=>("冲突",Brush.Parse("#B42318"))
    };

    private GenerationPlanWindow(GenerationPlan plan)
    {
        Title="生成预检";Icon=Ui.AppIcon;Width=1000;Height=730;MinWidth=720;MinHeight=480;
        WindowStartupLocation=WindowStartupLocation.CenterOwner;ShowInTaskbar=false;
        Background=Ui.Page;Foreground=Ui.Ink;
        FontFamily=new("Segoe UI Variable Text, Segoe UI, Microsoft YaHei UI");
        var root=new Grid{Margin=new Thickness(24),RowDefinitions=new("Auto,Auto,*,Auto"),RowSpacing=14};
        var header=new StackPanel{Spacing=6};
        header.Children.Add(Id(new TextBlock{Text=plan.CanExecute?"检查将要生成的文件":"生成被阻止",FontSize=24,FontWeight=FontWeight.SemiBold,Foreground=Ui.Ink},"GenerationPlanHeading"));
        header.Children.Add(Text("输出目录："+plan.Directory,13,Ui.Muted));
        var summary=new WrapPanel{ItemSpacing=8,LineSpacing=6};
        foreach(var kind in Enum.GetValues<GenerationOperation>())
        {
            int count=plan.Entries.Count(x=>x.Operation==kind);
            if(count==0)continue;
            var info=Describe(kind);
            summary.Children.Add(new Border{CornerRadius=new CornerRadius(6),Padding=new Thickness(9,5),
                Background=Ui.Panel,BorderBrush=Ui.Edge,BorderThickness=new Thickness(1),
                Child=Text($"{info.Label}  {count}",13,info.Color)});
        }
        header.Children.Add(summary);root.Children.Add(header);
        var columns=new Grid{ColumnDefinitions=new("125,2.1*,3*"),ColumnSpacing=9,Margin=new Thickness(10,2)};
        columns.Children.Add(Text("操作",13,Ui.Muted));
        var file=Text("相对路径 / 字节变化",13,Ui.Muted);Grid.SetColumn(file,1);columns.Children.Add(file);
        var reason=Text("说明",13,Ui.Muted);Grid.SetColumn(reason,2);columns.Children.Add(reason);
        Grid.SetRow(columns,1);root.Children.Add(columns);
        var rows=new StackPanel{Spacing=5};
        int Order(GenerationOperation operation)=>operation switch{GenerationOperation.Conflict=>0,GenerationOperation.Delete=>1,GenerationOperation.MergeUserCode=>2,GenerationOperation.Update=>3,GenerationOperation.Create=>4,GenerationOperation.Preserve=>5,_=>6};
        foreach(var entry in plan.Entries.OrderBy(e=>Order(e.Operation)).ThenBy(e=>e.Path,StringComparer.Ordinal))
        {
            var info=Describe(entry.Operation);var row=new Grid{ColumnDefinitions=new("125,2.1*,3*"),ColumnSpacing=9};
            row.Children.Add(Text(info.Label,13,info.Color));
            var path=new StackPanel{Spacing=3};
            path.Children.Add(new SelectableTextBlock{Text=entry.Path,FontSize=12.5,TextWrapping=TextWrapping.Wrap,Foreground=Ui.Ink});
            if(entry.BeforeBytes.HasValue||entry.AfterBytes.HasValue)
                path.Children.Add(Text($"{entry.BeforeBytes?.ToString("N0")??"—"} → {entry.AfterBytes?.ToString("N0")??"—"} B",11,Ui.Muted));
            Grid.SetColumn(path,1);row.Children.Add(path);
            var detail=Text(entry.Reason,12.5,entry.Operation==GenerationOperation.Conflict?info.Color:Ui.Muted);
            Grid.SetColumn(detail,2);row.Children.Add(detail);
            rows.Children.Add(new Border{CornerRadius=new CornerRadius(4),Padding=new Thickness(10,8),
                BorderBrush=Ui.Edge,BorderThickness=new Thickness(0,0,0,1),Background=Ui.Panel,Child=row});
        }
        var scroller=Id(new ScrollViewer{Content=rows,HorizontalScrollBarVisibility=Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled,
            VerticalScrollBarVisibility=Avalonia.Controls.Primitives.ScrollBarVisibility.Auto},"GenerationPlanFiles");
        Grid.SetRow(scroller,2);root.Children.Add(scroller);
        var footer=new Grid{ColumnDefinitions=new("*,Auto"),ColumnSpacing=14};
        footer.Children.Add(Text(plan.CanExecute
            ?"仅操作这里列出的文件；其他用户文件不受影响。确认后会再次校验项目和磁盘，变化则停止。"
            :"请处理上方冲突后重新预检，或使用新的输出目录。此次不会写入任何文件。",12.5,Ui.Muted));
        var cancel=Id(new Button{Content=plan.CanExecute?"取消":"关闭",IsCancel=true,Padding=new Thickness(17,9)},"GenerationPlanCancel");
        cancel.Click+=(_,_)=>Close(false);
        var apply=Id(new Button{Content="确认生成",IsDefault=plan.CanExecute,IsEnabled=plan.CanExecute,
            Background=Ui.Accent,Foreground=Brushes.White,Padding=new Thickness(17,9)},"GenerationPlanApply");
        apply.Click+=(_,_)=>{if(plan.CanExecute)Close(true);};
        var buttons=new StackPanel{Orientation=Orientation.Horizontal,Spacing=10,VerticalAlignment=VerticalAlignment.Center};
        buttons.Children.Add(cancel);buttons.Children.Add(apply);Grid.SetColumn(buttons,1);footer.Children.Add(buttons);
        Grid.SetRow(footer,3);root.Children.Add(footer);Content=root;
    }
}
