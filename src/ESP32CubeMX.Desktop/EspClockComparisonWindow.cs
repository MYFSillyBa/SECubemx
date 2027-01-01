using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Media;
using ESP32CubeMX.Core;

namespace ESP32CubeMX.Desktop;

internal sealed class EspClockComparisonWindow : Window
{
    internal EspClockComparisonWindow(EspClockComparisonSnapshot reference,EspClockComparisonSnapshot current,bool draft)
    {
        var comparison=EspClockComparison.Compare(reference,current);
        Title="ESP 时钟影响对比 A/B";Icon=Ui.AppIcon;Width=960;Height=650;MinWidth=640;MinHeight=360;
        WindowStartupLocation=WindowStartupLocation.CenterOwner;Background=Ui.Panel;Foreground=Ui.Ink;
        var title=Text("时钟配置差异",18,true);
        var identity=reference.Identity;
        var subtitle=Text($"{identity.Target} · {identity.Package} · {identity.Framework} · {identity.SdkVersion}",12);
        var note=Text(draft?"B = 当前有效草稿预览，尚未应用；A = 已应用参考。":"B = 当前已应用配置（不计未应用草稿）；A = 已应用参考。",13,true);
        AutomationProperties.SetAutomationId(note,"EspClockCompareMode");
        var explanation=Text("此表复用时钟树推导、SDK 目标及已知分频。不是板上实测。未确定的频率不会计算数值差；缺少的外设分支显示为未启用 / 未连接。",12);
        var onlyChanged=new CheckBox{Content="只显示有变化的项目",VerticalAlignment=VerticalAlignment.Center};
        AutomationProperties.SetAutomationId(onlyChanged,"EspClockCompareOnlyChanges");
        var summary=Text("",12,true);AutomationProperties.SetAutomationId(summary,"EspClockCompareSummary");
        var top=new StackPanel{Spacing=6,Children={title,subtitle,note,explanation,summary,onlyChanged}};
        var items=new StackPanel{Spacing=4};
        var scroll=new ScrollViewer{Content=items,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled};
        AutomationProperties.SetAutomationId(scroll,"EspClockCompareRows");
        Grid Row(Control c0,Control c1,Control c2,Control c3)=>new()
        {
            ColumnDefinitions=new("1.0*,1.75*,1.75*,1.05*"),ColumnSpacing=8,
            Children={At(c0,0),At(c1,1),At(c2,2),At(c3,3)}
        };
        static Control At(Control item,int column){Grid.SetColumn(item,column);return item;}
        void Render()
        {
            items.Children.Clear();
            items.Children.Add(Row(Text("时钟 / 外设",12,true),Text("参考 A",12,true),Text(draft?"草稿 B":"已应用 B",12,true),Text("变化",12,true)));
            int altered=comparison.Count(row=>row.Changed);
            summary.Text=$"{altered} 项有变化 / {comparison.Count} 项；仅比较配置推导与目标。";
            foreach(var row in comparison.Where(r=>onlyChanged.IsChecked!=true||r.Changed))
            {
                var line=Row(Text(row.Node,12,true),Value(row.Reference),Value(row.Current),Text(Change(row),12,row.Changed));
                AutomationProperties.SetAutomationId(line,"EspClockCompare-"+row.Key);
                items.Children.Add(new Border{Background=row.Changed?Ui.Subtle:Ui.Panel,BorderBrush=Ui.Edge,
                    BorderThickness=new Thickness(0,0,0,1),Padding=new Thickness(4,5),Child=line});
            }
            if(onlyChanged.IsChecked==true&&altered==0)items.Children.Add(Text("没有变化；取消筛选可查看所有时钟节点。",12));
        }
        onlyChanged.IsCheckedChanged+=(_,_)=>Render();Render();
        var close=new Button{Content="完成",IsDefault=true,IsCancel=true,HorizontalAlignment=HorizontalAlignment.Right};
        AutomationProperties.SetAutomationId(close,"EspClockCompareClose");close.Click+=(_,_)=>Close();
        var layout=new Grid{Margin=new Thickness(18),RowDefinitions=new("Auto,*,Auto"),RowSpacing=9};
        layout.Children.Add(top);Grid.SetRow(scroll,1);layout.Children.Add(scroll);Grid.SetRow(close,2);layout.Children.Add(close);Content=layout;
    }

    private static TextBlock Text(string text,double size,bool bold=false)=>new()
    {
        Text=text,FontSize=size,TextWrapping=TextWrapping.Wrap,
        FontWeight=bold?FontWeight.SemiBold:FontWeight.Normal,Foreground=bold?Ui.Ink:Ui.Muted
    };

    private static Control Value(EspClockComparisonValue? value)
    {
        if(value is null)return Text("未启用 / 未连接",12);
        var source=value.Source.Length==0?"独立来源 / SDK 管理":value.Source;
        if(value.SourceHertz is double hz)source+=" · "+ClockTreeCatalog.FormatFrequency(hz,value.SourceApproximate);
        var rate=Text(value.Rate,14,true);
        return new StackPanel{Spacing=2,Children={rate,Text("来源："+source,12),Text(value.Relation,12),Text(value.Evidence,11)}};
    }

    private static string Delta(double hz)=>hz==0?"0 Hz":(hz>0?"+":"−")+ClockTreeCatalog.FormatFrequency(Math.Abs(hz));
    private static string Change(EspClockComparisonRow row)
    {
        if(!row.Changed)return "无变化";
        if(row.Reference is null)return "新增 / 已启用";
        if(row.Current is null)return "移除 / 未启用";
        var changes=new List<string>();
        if(row.FrequencyDelta is double delta&&delta!=0)
            changes.Add("频率 "+Delta(delta));
        else if(row.Reference.Rate!=row.Current.Rate)
            changes.Add("目标 / 频率表示变化");
        if(row.SourceFrequencyDelta is double sourceDelta&&sourceDelta!=0)
            changes.Add("来源频率 "+Delta(sourceDelta));
        if(row.Reference.Source!=row.Current.Source)changes.Add("来源变化");
        if(row.Reference.Relation!=row.Current.Relation)changes.Add("分频 / 选择变化");
        if(row.Reference.Evidence!=row.Current.Evidence||row.Reference.Approximate!=row.Current.Approximate||row.Reference.SourceApproximate!=row.Current.SourceApproximate)changes.Add("确定性变化");
        if(changes.Count==0)changes.Add("配置表示变化");
        return string.Join("\n",changes);
    }
}
