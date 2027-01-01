using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using ESP32CubeMX.Core;

namespace ESP32CubeMX.Desktop;

public sealed partial class MainWindow
{
    // Session-only baseline. The project file is never changed by comparison.
    private EspClockComparisonSnapshot? espClockReference;

    private void ClearEspClockComparison()=>espClockReference=null;

    private Control BuildEspClockComparison()
    {
        var capture=ClockId(Ui.PrimaryButton("捕获参考 A"),"EspClockCaptureA");
        var compare=ClockId(Ui.SecondaryButton("比较已应用 B"),"EspClockCompareApplied");
        var preview=ClockId(Ui.SecondaryButton("比较草稿 B"),"EspClockCompareDraft");
        var clear=ClockId(Ui.SecondaryButton("清除 A"),"EspClockClearA");
        var feedback=ClockId(new TextBlock{TextWrapping=TextWrapping.Wrap,Foreground=Ui.Muted},"EspClockCompareStatus");
        var controls=new WrapPanel{Orientation=Orientation.Horizontal};
        foreach(var button in new[]{capture,compare,preview,clear}){button.Margin=new Thickness(0,0,7,4);controls.Children.Add(button);}
        void SyncButtons()
        {
            compare.IsEnabled=preview.IsEnabled=clear.IsEnabled=espClockReference!=null;
        }
        void ShowReference(string? status=null)
        {
            SyncButtons();
            feedback.Text=status??(espClockReference is null?"尚未捕获参考 A。捕获当前已应用配置后，可继续修改并比较。":
                "参考 A 已捕获（已应用，"+espClockReference.Values.First(v=>v.Key=="node:CPU").Rate+"）。草稿仅在主动比较草稿 B 时计入。");
        }
        bool EnsureIdentity()
        {
            if(espClockReference==null)return false;
            if(EspClockComparison.IsCompatible(espClockReference,project))return true;
            ClearEspClockComparison();
            ShowReference("芯片、封装、开发框架或 SDK 已变化，旧参考 A 已清除。请重新捕获。");
            return false;
        }
        if(espClockReference==null||EnsureIdentity())ShowReference();
        capture.Click+=(_,_)=>{
            try
            {
                espClockReference=EspClockComparison.Capture(project);
                ShowReference(clockDraft.Count>0?"已捕获参考 A（当前已应用配置；未应用草稿未纳入）。":null);
            }
            catch(Exception error){ShowReference("无法捕获时钟参考："+error.Message);}
        };
        clear.Click+=(_,_)=>{ClearEspClockComparison();ShowReference();};
        async Task CompareAsync(bool draft)
        {
            try
            {
                if(!EnsureIdentity())return;
                var reference=espClockReference!;
                ProjectConfig candidate=project;
                if(draft)
                {
                    if(clockDraft.Count==0){ShowReference("当前没有未应用草稿。请使用“比较已应用 B”。");return;}
                    if(!csszhxx(out candidate,out string reason,out _))
                    {
                        ShowReference("草稿无效，未进行比较："+reason+"。仍可比较已应用 B；输入不会被修改。");
                        return;
                    }
                }
                var snapshot=EspClockComparison.Capture(candidate);
                if(snapshot.Identity!=reference.Identity){ShowReference("草稿改变了芯片或 SDK 身份，不能与 A 比较。");return;}
                await new EspClockComparisonWindow(reference,snapshot,draft).ShowDialog(this);
                ShowReference();
            }
            catch(Exception error){ShowReference("时钟对比失败："+error.Message);}
        }
        compare.Click+=async(_,_)=>await CompareAsync(false);
        preview.Click+=async(_,_)=>await CompareAsync(true);
        var content=new StackPanel{Spacing=5,Children={new TextBlock{Text="方案 A/B · 时钟影响对比",Foreground=Ui.Ink,FontWeight=FontWeight.SemiBold},controls,feedback}};
        return new Border{BorderBrush=Ui.Edge,BorderThickness=new Thickness(1),Background=Ui.Subtle,CornerRadius=new CornerRadius(6),Padding=new Thickness(10),Child=content};
    }
}
