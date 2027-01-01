using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using ESP32CubeMX.Core;

namespace ESP32CubeMX.Desktop;

public sealed partial class MainWindow
{
    private async Task PreviewPinReassignmentAsync()
    {
        if(!hasProject||!ClockDraftAllowsReplacement("自动分配引脚"))return;
        var source=project;
        if(!PinAllocator.TryPlanReassignment(source,out var plan,out string error))
        {
            SetStatus(error);
            await WorkspaceDialogs.MessageAsync(this,"无法生成引脚分配方案",error);
            return;
        }

        var dialog=new Window
        {
            Title="引脚自动分配预览",Icon=Ui.AppIcon,Width=760,Height=470,MinWidth=540,MinHeight=360,
            WindowStartupLocation=WindowStartupLocation.CenterOwner,Background=Ui.Panel,Foreground=Ui.Ink
        };
        var summary=new TextBlock
        {
            Text=$"原有引脚保留 {plan.PreservedCount} 个（含固定 {plan.FixedCount} 个） · 移动 {plan.MovedCount} 个 · 新增 {plan.AddedCount} 个",
            FontWeight=FontWeight.SemiBold,FontSize=15,TextWrapping=TextWrapping.Wrap
        };
        AutomationProperties.SetAutomationId(summary,"PinPlanningSummary");
        var rows=new StackPanel{Spacing=4};
        Grid Row(string signal,string from,string to,bool header=false)
        {
            var row=new Grid{ColumnDefinitions=new("*,170,170"),ColumnSpacing=12};
            foreach(var (text,index) in new[]{signal,from,to}.Select((value,index)=>(value,index)))
            {
                var label=new TextBlock{Text=text,FontWeight=header?FontWeight.SemiBold:FontWeight.Normal,
                    Foreground=header?Ui.Muted:Ui.Ink,TextWrapping=TextWrapping.Wrap,VerticalAlignment=VerticalAlignment.Center};
                Grid.SetColumn(label,index);row.Children.Add(label);
            }
            return row;
        }
        string Location(int? gpio,int? pad)=>gpio is null?"未分配":pad is int physical?$"GPIO{gpio} · 封装脚 {physical}":$"GPIO{gpio} · 封装脚未映射";
        rows.Children.Add(new Border{Background=Ui.Subtle,Padding=new Thickness(10),CornerRadius=new CornerRadius(5),
            Child=Row("信号 / 标签","当前","拟分配",true)});
        foreach(var change in plan.Changes)
        {
            string name=string.IsNullOrWhiteSpace(change.Label)?change.Signal:$"{change.Signal}\n{change.Label}";
            var row=Row(name,Location(change.FromGpio,change.FromPad),Location(change.ToGpio,change.ToPad));
            AutomationProperties.SetAutomationId(row,"PinChange_"+change.Signal);
            rows.Children.Add(new Border{Padding=new Thickness(10,6),CornerRadius=new CornerRadius(4),Child=row});
        }
        if(plan.Changes.Count==0)
            rows.Children.Add(new TextBlock{Text="当前布线已满足全部待分配信号，无需移动或新增引脚。",TextWrapping=TextWrapping.Wrap,Margin=new Thickness(8)});
        var cancel=new Button{Content=plan.Changes.Count==0?"关闭":"取消",IsCancel=true};
        var confirm=new Button{Content="确认应用",IsEnabled=plan.Changes.Count>0,Background=Ui.Accent,Foreground=Brushes.White};
        AutomationProperties.SetAutomationId(cancel,"PinPlanningCancel");
        AutomationProperties.SetAutomationId(confirm,"PinPlanningConfirm");
        cancel.Click+=(_,_)=>dialog.Close(false);
        confirm.Click+=(_,_)=>dialog.Close(true);
        var root=new Grid{RowDefinitions=new("Auto,*,Auto"),RowSpacing=14,Margin=new Thickness(20)};
        root.Children.Add(new StackPanel{Spacing=7,Children={summary,new TextBlock
        {
            Text="在当前芯片、封装与引脚限制下尽量保留原布线；固定 GPIO 与锁定信号不变。请确认物理接线可按方案调整。",
            Foreground=Ui.Muted,TextWrapping=TextWrapping.Wrap
        }}});
        var scroll=new ScrollViewer{Content=rows,VerticalScrollBarVisibility=Avalonia.Controls.Primitives.ScrollBarVisibility.Auto};
        Grid.SetRow(scroll,1);root.Children.Add(scroll);
        var buttons=new StackPanel{Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Right,Spacing=10,Children={cancel,confirm}};
        Grid.SetRow(buttons,2);root.Children.Add(buttons);dialog.Content=root;

        if(await dialog.ShowDialog<bool>(this)!=true||plan.Changes.Count==0)return;
        if(!hasProject||!ReferenceEquals(source,project)){SetStatus("工程已切换，未应用引脚方案。");return;}
        if(!ClockDraftAllowsReplacement("自动分配引脚"))return;
        if(!PinAllocator.TryApplyReassignment(source,plan,out error)){SetStatus(error);return;}
        // The plan is applied once, so the complete reassignment is a single undo step.
        bjybg();hzyjjh();bjyj();hzws();Validate();
        SetStatus($"引脚分配完成：保留 {plan.PreservedCount}，移动 {plan.MovedCount}，新增 {plan.AddedCount}。");
    }
}
