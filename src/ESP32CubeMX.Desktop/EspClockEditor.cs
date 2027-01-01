using System.Globalization;
using System.Text.Json;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using ESP32CubeMX.Core;

namespace ESP32CubeMX.Desktop;

public sealed partial class MainWindow
{
    private delegate bool ClockMutation(ProjectConfig target,string text,out string error);
    private sealed record ClockField(TextBox Input,ClockMutation Change,string Initial);
    private readonly Dictionary<string,ClockField> clockFields=[];
    private readonly Dictionary<string,string> clockDraft=[];
    private readonly Dictionary<string,string> clockEcho=[];
    private ProjectConfig? clockOwner;
    private TextBlock? clockFeedback;
    private DispatcherTimer? clockPreviewTimer;
    private Action<ClockTreeModel,bool>? clockPreviewChart;
    private readonly Dictionary<string,(TextBlock Source,TextBlock Rate)> clockPreviewBranches=[];
    private HashSet<string>? clockBaselineErrors;
    private string lastGoodPreview="";
    private void pdszyl()
    {
        if(clockPreviewTimer==null){clockPreviewTimer=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(220)};clockPreviewTimer.Tick+=(_,_)=>ylszcg();}
        clockPreviewTimer.Stop();clockPreviewTimer.Start();
    }
    private void ylszcg()
    {
        clockPreviewTimer?.Stop();
        if(clockPreviewChart==null||clockFeedback==null)return;
        if(!csszhxx(out var xiayiXiang,out var cuowu,out _))
        {
            clockFeedback.Foreground=Brush.Parse("#A83A39");
            clockFeedback.Text="未采用本次输入："+cuowu+" 图中保留"+(lastGoodPreview.Length>0?"上一组有效预览。":"已应用配置。");return;
        }
        bool preview=clockDraft.Count>0;
        var shu=ClockTreeCatalog.Describe(xiayiXiang,showDisabledClockBranches);clockPreviewChart(shu,preview);
        foreach(var b in shu.Branches.Where(x=>x.Enabled))
            if(clockPreviewBranches.TryGetValue(b.Peripheral.Instance,out var hang))
            {
                hang.Source.Text=b.SourceHz is double hezi?b.Source+" · "+ClockTreeCatalog.FormatFrequency(hezi):b.Source;
                hang.Rate.Text=b.Rate+"\n"+b.Divider;ToolTip.SetTip(hang.Rate,"推导值，非实测："+hang.Rate.Text);
            }
        // Mirror solved values into untouched fields without making them separate user constraints.
        void Echo(string id,string value)
        {
            if(clockDraft.ContainsKey(id)||!clockFields.TryGetValue(id,out var f)||f.Input.IsFocused||f.Input.Text==value)return;
            clockEcho[id]=value;f.Input.Text=value;
        }
        foreach(var f in EspClockEngineering.Fields(xiayiXiang))Echo("EspClockExtra"+f.Id,f.Value);
        foreach(var b in shu.Branches.Where(x=>x.Enabled))if(ClockValueEditor.RateField(b.Peripheral) is {} r)
            Echo("EspClock"+b.Peripheral.Instance+"Rate",ConfigValidator.Number(b.Peripheral,r.Parameter.Key,r.Parameter.Default).ToString(CultureInfo.InvariantCulture));
        lastGoodPreview=preview?"预览":"";
        clockFeedback.Foreground=Ui.Muted;clockFeedback.Text=preview?"实时预览 · 已重算下游，尚未写入工程。Enter 应用，Ctrl+S 保存。":"";
    }

    private void ksszbd()
    {
        if(!ReferenceEquals(clockOwner,project)){clockDraft.Clear();clockOwner=project;_shizhongTishi="";selectedClockNode="CPU";clockZoom=1;allClockNodes=false;}
        clockPreviewTimer?.Stop();clockEcho.Clear();clockPreviewChart=null;clockPreviewBranches.Clear();clockBaselineErrors=null;lastGoodPreview="";
        clockFields.Clear();
        clockFeedback=new TextBlock{TextWrapping=TextWrapping.Wrap,Foreground=Ui.Muted,Text=_shizhongTishi};
        AutomationProperties.SetAutomationId(clockFeedback,"EspClockFeedback");
    }

    private TextBox ClockInput(string id,string title,string current,string hint,ClockMutation setter,double width=double.NaN)
    {
        var tb=new TextBox{Text=clockDraft.GetValueOrDefault(id,current),Watermark=hint,MinWidth=80,Width=width,FontSize=13,HorizontalAlignment=HorizontalAlignment.Stretch};
        AutomationProperties.SetAutomationId(tb,id);AutomationProperties.SetName(tb,title);ToolTip.SetTip(tb,hint);
        clockFields[id]=new(tb,setter,current);
        string lastDisplayedText=tb.Text??"";
        tb.TextChanged+=(_,_)=>{
            if(!clockFields.TryGetValue(id,out var huodongXiang)||!ReferenceEquals(huodongXiang.Input,tb))return;
            string yuanshiZhi=tb.Text??"";
            if(string.Equals(yuanshiZhi,lastDisplayedText,StringComparison.Ordinal))return;
            lastDisplayedText=yuanshiZhi;
            if(clockEcho.Remove(id,out var yuqiZhi)&&string.Equals(yuqiZhi,yuanshiZhi,StringComparison.Ordinal))return;
            if(tb.Classes.Remove("clock-invalid")){tb.ClearValue(TemplatedControl.BorderBrushProperty);ToolTip.SetTip(tb,hint);}
            if(string.Equals(yuanshiZhi,current,StringComparison.Ordinal))clockDraft.Remove(id);else clockDraft[id]=yuanshiZhi;
            if(clockFeedback!=null){clockFeedback.Foreground=Ui.Muted;clockFeedback.Text=clockDraft.Count>0?"正在重算下游…":"";}pdszyl();
        };
        tb.KeyDown+=(_,e)=>{
            if(e.Key==Key.Enter){
                e.Handled=true;
                if(ApplyClockEdits()&&clockFields.TryGetValue(id,out var refreshed)){
                    refreshed.Input.BringIntoView();refreshed.Input.Focus();refreshed.Input.SelectAll();
                }
            }
            else if(e.Key==Key.Escape){e.Handled=true;tb.Text=current;clockDraft.Remove(id);}
        };
        return tb;
    }

    private bool ClockDraftAllowsReplacement(string action)
    {
        if(clockDraft.Count==0)return true;
        xzgzq(1);
        ClockError($"时钟树有未应用的输入。请先应用或撤销，再{action}。",null);
        return false;
    }
    private bool csszhxx(out ProjectConfig next,out string error,out TextBox? invalid)
    {
        next=project;error="";invalid=null;
        if(clockDraft.Count==0)return true;
        next=JsonSerializer.Deserialize<ProjectConfig>(xlhgc())!;
         foreach(var id in clockDraft.Keys.Where(k=>k.StartsWith("EspClockExtra",StringComparison.Ordinal)&&k.EndsWith(".Prescaler",StringComparison.Ordinal)))
        {
            string shili=id["EspClockExtra".Length..^".Prescaler".Length];
            if(clockDraft.ContainsKey("EspClock"+shili+"Rate"))
            {error=shili+" 的目标频率和预分频是同一设置的两种输入，请撤销其中一项后再应用。";invalid=clockFields.GetValueOrDefault(id)?.Input;return false;}
        }
        foreach(var (id,ziduan) in clockFields)
        {
            if(!clockDraft.TryGetValue(id,out var yuanshiZhi))continue;
            if(!ziduan.Change(next,yuanshiZhi,out error)){invalid=ziduan.Input;return false;}
        }
        // A refresh may remove a branch while its text is pending. Never commit an orphan silently.
        if(clockDraft.Keys.Any(id=>!clockFields.ContainsKey(id))){error="已编辑的外设不再启用。请撤销输入后重新填写。";return false;}
        clockBaselineErrors??=ConfigValidator.Validate(project).Where(d=>d.Severity=="错误").Select(d=>d.Message).ToHashSet();
        var introduced=ConfigValidator.Validate(next).FirstOrDefault(d=>d.Severity=="错误"&&!clockBaselineErrors.Contains(d.Message));
        if(introduced!=null){error=introduced.Message;return false;}
        return true;
    }
    private bool ApplyClockEdits()
    {
        clockPreviewTimer?.Stop();if(clockDraft.Count==0)return true;
        if(!csszhxx(out var xiayiXiang,out var cuowu,out var invalid)){ClockError(cuowu,invalid);return false;}
        CommitClockCandidate(xiayiXiang);return true;
    }
    private void CommitClockCandidate(ProjectConfig next)
    {
        // Both explicit Apply and successful generation commit the same validated candidate.
        clockPreviewTimer?.Stop();
        project.CpuFrequencyMHz=next.CpuFrequencyMHz;project.Kconfig=next.Kconfig;
        project.Pins=next.Pins;project.Peripherals=next.Peripherals;project.Power=next.Power;
        clockDraft.Clear();_shizhongTishi="时钟设置已应用。";bjybg();sxqb();SetStatus(_shizhongTishi);
    }
    private void ClockError(string message,TextBox? input)
    {
        clockPreviewTimer?.Stop();_shizhongTishi=message;
        if(clockFeedback!=null){clockFeedback.Text=message;clockFeedback.Foreground=Brush.Parse("#AE343D");}
        SetStatus(message);if(input!=null){input.Classes.Add("clock-invalid");input.BorderBrush=Brush.Parse("#AE343D");ToolTip.SetTip(input,message);input.BringIntoView();input.Focus();}
    }

    private static string ClockXtalText(string key)=>key==ClockTreeCatalog.Automatic?"SDK 默认":
        key=="CONFIG_XTAL_FREQ_AUTO"?"自动检测":key.Replace("CONFIG_XTAL_FREQ_","",StringComparison.Ordinal);
    private static string ClockRtcText(string key)=>key==ClockTreeCatalog.Automatic?"SDK 默认":RtcChoiceLabel(key);

    private void gjszbd(ClockTreeModel model)
    {
        ksszbd();
        clocks.Children.Add(Sub("点击树中可配置节点，在框内填写频率或时钟源，下游自动重算。Enter 应用，Esc 撤销当前输入，Ctrl+S 保存；预览不会改写工程。"));
        var ziduanJi=new WrapPanel();
        void Field(string name,Control input,string hint)
        {
            var block=Labeled(name,input);block.Margin=new Thickness(0,0,16,6);
            block.Children.Add(new TextBlock{Text=hint,FontSize=11,Foreground=Ui.Muted,TextWrapping=TextWrapping.Wrap,MaxWidth=240});ziduanJi.Children.Add(block);
        }
        string cpuHints=string.Join(" / ",ClockHardwareRules.CpuFrequencies(project))+" MHz";
        Field("CPU 目标频率（MHz）",ClockInput("EspClockCpuMHz","CPU 目标频率 MHz",project.CpuFrequencyMHz.ToString(CultureInfo.InvariantCulture),
            cpuHints,(ProjectConfig p,string raw,out string error)=>{
                // DFS minimum and boot frequency may change together. Validate their relationship
                // against the finished candidate, not the unedited value in the old project.
                if(!ClockValueEditor.TryNumber(raw,"MHz",out int zhaohezi)){error="请输入正整数 MHz 或带 Hz、kHz、MHz 单位的等值频率。";return false;}
                if(!ClockHardwareRules.TryValidateCpu(p,zhaohezi,out error))return false;
                p.CpuFrequencyMHz=zhaohezi;return true;
            },155),cpuHints);
        if(ClockValueEditor.CrystalEditable(model))
        {
            string hint=string.Join(" / ",model.XtalChoices.Select(ClockXtalText));
            Field("主晶振（MHz）",ClockInput("EspClockXtalMHz","主晶振 MHz",ClockXtalText(model.XtalChoice),hint,ClockValueEditor.TryXtal,155),hint);
        }
        else Field("主晶振",new TextBlock{Text=model.Sources.GetValueOrDefault("XTAL")?.Rate??"SDK 决定",Foreground=Ui.Ink,Margin=new Thickness(0,7)},"固定或硬件自动检测，不可手动改写");
        string rtcHint=string.Join(" / ",model.RtcChoices.Select(ClockRtcText));
        Field("RTC 慢时钟源",ClockInput("EspClockRtcSource","RTC 慢时钟源",ClockRtcText(model.RtcChoice),rtcHint,(ProjectConfig p,string raw,out string error)=>{
            var k=ClockValueEditor.MatchChoice(raw,ClockTreeCatalog.RtcChoices(p),ClockRtcText,"CONFIG_RTC_CLK_SRC_");
            if(k==null){error="不支持的 RTC 时钟源。可输入："+rtcHint;return false;}
            return ClockTreeCatalog.TrySelectRtc(p,k,out error);
        },225),rtcHint);
        string[] fastChoices=ClockTreeCatalog.RtcFastChoices(project);
        if(fastChoices.Length>1)
        {
            static string FastLabel(string k)=>k switch{
                ClockTreeCatalog.Automatic=>"SDK 默认","CONFIG_RTC_FAST_CLK_SRC_RC_FAST"=>"内部快速 RC",
                "CONFIG_RTC_FAST_CLK_SRC_XTAL"=>"主晶振",_=>k};
            string hint=string.Join(" / ",fastChoices.Select(FastLabel));
            Field("RTC 快时钟源",ClockInput("EspClockRtcFastSource","RTC 快时钟源",FastLabel(ClockTreeCatalog.SelectedRtcFast(project)),hint,
                (ProjectConfig p,string raw,out string error)=>{
                    var k=ClockValueEditor.MatchChoice(raw,ClockTreeCatalog.RtcFastChoices(p),FastLabel,"CONFIG_RTC_FAST_CLK_SRC_");
                    if(k==null){error="不支持的 RTC 快时钟源。可输入："+hint;return false;}
                    return ClockTreeCatalog.TrySelectRtcFast(p,k,out error);
                },200),hint);
        }
        clocks.Children.Add(ziduanJi);
        var apply=new Button{Content="应用时钟配置"};AutomationProperties.SetAutomationId(apply,"EspClockApply");apply.Click+=(_,_)=>ApplyClockEdits();
        var revert=new Button{Content="撤销输入"};AutomationProperties.SetAutomationId(revert,"EspClockRevert");revert.Click+=(_,_)=>{clockDraft.Clear();_shizhongTishi="";hzsz();};
        clocks.Children.Add(new StackPanel{Orientation=Orientation.Horizontal,Spacing=8,Children={apply,revert}});
        clocks.Children.Add(clockFeedback!);
    }

    private Control ClockSourceInput(ClockBranch b)
    {
        if(b.Choices.Length==0)return new TextBlock{Text=b.Source is "外部 SCLK" or "外部 SCL"?b.Source+"（从机）":b.Selected,Foreground=Ui.Muted,VerticalAlignment=VerticalAlignment.Center};
        string[] xuanxiang=[ClockTreeCatalog.Automatic,..b.Choices];
        string tishi="支持完整符号或唯一短名，例如支持 XTAL 时可直接填 XTAL。SDK 默认 / "+string.Join(" / ",b.Choices);
        string dangqianZhi=b.Peripheral.ClockSource.Length>0?b.Peripheral.ClockSource:"SDK 默认";
        string biaoshi=b.Peripheral.Instance;
        return ClockInput("EspClock"+biaoshi+"Source",biaoshi+" 时钟源",dangqianZhi,tishi,(ProjectConfig p,string text,out string error)=>{
            string? jian=ClockValueEditor.PeripheralChoice(text,xuanxiang);
            if(jian==null){error=biaoshi+" 时钟源不受支持。可输入："+tishi;return false;}
            var c=p.Peripherals.FirstOrDefault(x=>x.Instance==biaoshi);
            if(c==null){c=new(){Kind=b.Peripheral.Kind,Instance=biaoshi};p.Peripherals.Add(c);}
            c.ClockSource=jian==ClockTreeCatalog.Automatic?"":jian;error="";return true;
        });
    }
    private Control ClockRateInput(ClockBranch b)
    {
        if(ClockValueEditor.RateField(b.Peripheral) is not {} ziduan)return new TextBlock{Text=b.Peripheral.Kind=="I2C"&&ConfigValidator.Number(b.Peripheral,"Role",0)==1?"外部 SCL（从机）":b.Rate,Foreground=Ui.Muted,VerticalAlignment=VerticalAlignment.Center};
        var (guige,danwei)=ziduan;string biaoshi=b.Peripheral.Instance;
        int zhi=ConfigValidator.Number(b.Peripheral,guige.Key,guige.Default);
        string tishi=$"{guige.Label}：{guige.Minimum} 至 {guige.Maximum} {danwei}";
        var mianban=new Grid{ColumnDefinitions=new("*,Auto"),ColumnSpacing=4};
        var rongqiKuang=ClockInput("EspClock"+biaoshi+"Rate",biaoshi+" "+guige.Label,zhi.ToString(CultureInfo.InvariantCulture),tishi,
            (ProjectConfig p,string raw,out string error)=>ClockValueEditor.TryRate(p,biaoshi,raw,out error));
        var badge=new TextBlock{Text=danwei,FontSize=11,VerticalAlignment=VerticalAlignment.Center,Foreground=Ui.Muted};Grid.SetColumn(badge,1);mianban.Children.Add(rongqiKuang);mianban.Children.Add(badge);return mianban;
    }
}
