using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Automation;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using ESP32CubeMX.Core;

namespace ESP32CubeMX.Desktop;

/// <summary>
/// The interactive STM32F407 clock tree. Every frequency/divider is an input field
/// and every clock path is visible at once, following the STM32CubeMX clock-tree layout.
/// </summary>
internal sealed class Stm32ClockTree : UserControl
{
    private const double W=1200,H=636;
    private readonly Stm32ProjectConfig project;
    private readonly Action<Stm32ClockConfig> commit;
    private readonly TextBlock localError = new(){Text="",Foreground=Brush.Parse("#A32B3C"),FontSize=12,TextWrapping=TextWrapping.Wrap};

    public Stm32ClockTree(Stm32ProjectConfig project,Action<Stm32ClockConfig> commit)
    {
        this.project=project;this.commit=commit;
        var cfg=project.Clock;var shizhong=Stm32Clock.Calculate(cfg);
        var huabu=new Canvas{Width=W,Height=H,Background=Brush.Parse("#F7FAFC")};
        huabu.Children.Add(new Stm32ClockConnections(cfg,shizhong));
        string F(double v)=>v.ToString("0.###",CultureInfo.InvariantCulture);
        TextBox Box(double value,double width=48)=>new(){Text=F(value),Width=width,MinHeight=26,FontSize=12,Padding=new Thickness(4,2),HorizontalAlignment=HorizontalAlignment.Left,VerticalAlignment=VerticalAlignment.Center};
        var hse=Box(cfg.HseMHz,56);var m=Box(cfg.PllM);var n=Box(cfg.PllN);var p=Box(cfg.PllP);var q=Box(cfg.PllQ);
        string yuanshiMubiao=(shizhong.SysClkHz/1e6).ToString("0.#########",CultureInfo.InvariantCulture);
        var mubiao=new TextBox{Text=yuanshiMubiao,Width=88,MinHeight=26,FontSize=12,Padding=new Thickness(4,2)};
        AutomationProperties.SetAutomationId(mubiao,"F407SysclkTargetMHz");
        AutomationProperties.SetAutomationId(n,"F407PllN");AutomationProperties.SetAutomationId(m,"F407PllM");
        var ahb=Box(cfg.AhbDiv);var apb1=Box(cfg.Apb1Div);var apb2=Box(cfg.Apb2Div);var moshuZhuanhuan=Box(cfg.AdcPrescaler);var rtcDiv=Box(cfg.RtcHseDivider);
        var pllHsi=new RadioButton{Content="HSI",GroupName="stm32pllsource",IsChecked=cfg.PllSource=="HSI",FontSize=12};
        var pllHse=new RadioButton{Content="HSE",GroupName="stm32pllsource",IsChecked=cfg.PllSource!="HSI",FontSize=12};
        var sysHsi=new RadioButton{Content="HSI",GroupName="stm32systemclock",IsChecked=cfg.Source=="HSI",FontSize=12};
        var sysHse=new RadioButton{Content="HSE",GroupName="stm32systemclock",IsChecked=cfg.Source=="HSE",FontSize=12};
        var sysPll=new RadioButton{Content="PLLCLK",GroupName="stm32systemclock",IsChecked=cfg.Source is not ("HSI" or "HSE"),FontSize=12};
        var rtcNone=new RadioButton{Content="关闭",GroupName="stm32rtcsource",IsChecked=cfg.RtcSource is not ("LSI" or "LSE" or "HSE"),FontSize=12};
        var rtcLsi=new RadioButton{Content="LSI",GroupName="stm32rtcsource",IsChecked=cfg.RtcSource=="LSI",FontSize=12};
        var rtcLse=new RadioButton{Content="LSE",GroupName="stm32rtcsource",IsChecked=cfg.RtcSource=="LSE",FontSize=12};
        var rtcHse=new RadioButton{Content="HSE÷",GroupName="stm32rtcsource",IsChecked=cfg.RtcSource=="HSE",FontSize=12};

        TextBlock Label(string text,double size=12,bool bold=false,IBrush? color=null)=>new(){Text=text,FontSize=size,FontWeight=bold?FontWeight.SemiBold:FontWeight.Normal,Foreground=color??Ui.Ink,VerticalAlignment=VerticalAlignment.Center};
        TextBlock Hint(string text)=>new(){Text=text,FontSize=10.5,Foreground=Ui.Muted,TextWrapping=TextWrapping.Wrap};
        StackPanel Row(params Control[] kids){var hang=new StackPanel{Orientation=Orientation.Horizontal,Spacing=4};foreach(var kid in kids)hang.Children.Add(kid);return hang;}
        StackPanel Line(string label,Control input,string suffix="")=>Row(Label(label),input,suffix.Length>0?Label(suffix,12,false,Ui.Muted):new Border());
        Border Card(double x,double y,double width,double? height,string? title,params Control[] content)
        {
            var zhan=new StackPanel{Spacing=3};
            if(title is not null)zhan.Children.Add(Label(title,12.5,true,Ui.Accent));
            foreach(var c in content)zhan.Children.Add(c);
            var card=new Border{Width=width,Height=height??double.NaN,Background=Brush.Parse("#ECF6FB"),BorderBrush=Brush.Parse("#9FBFCE"),BorderThickness=new Thickness(1.2),CornerRadius=new CornerRadius(5),Padding=new Thickness(9,6),Child=zhan};
            Canvas.SetLeft(card,x);Canvas.SetTop(card,y);huabu.Children.Add(card);return card;
        }
        string Rate(double hz)=>shizhong.Rate(hz);
        string RtcRate()=>Stm32Clock.RtcHz(cfg) is double r?shizhong.Rate(r):"未选择";
        double adcHz=shizhong.Apb2Hz/Math.Max(1,cfg.AdcPrescaler);

        // ----- high-speed oscillators -----
        Card(12,26,194,54,"HSI RC",Label("16 MHz",19,true,Ui.Ink),Hint("内部 RC 振荡器 · 固定频率"));
        Card(12,94,194,96,"HSE 外部晶振",Line("输入",hse,"MHz"),Hint("4–26 MHz · 填 8 或 25 等数值"));
        Card(12,422,194,58,"LSE 外部晶振",Label("32.768 kHz",17,true),Hint("低速外部晶振 · RTC 可用"));
        Card(12,492,194,58,"LSI RC",Label("32 kHz",17,true),Hint("低功耗内部 RC · IWDG 可用"));

        // ----- PLL input and PLL -----
        Card(246,26,245,82,"PLL Source Mux",Row(Label("输入源",12,false,Ui.Muted),pllHsi,pllHse),Hint("PLL 输入 0.95–2.10 MHz（由 PLLM 分频后得到）"));
        var pllKapian=Card(246,122,245,218,"PLL",Row(Label("PLLM ÷"),m,Label("PLLN ×"),n),Row(Label("PLLP ÷"),p,Label("PLLQ ÷"),q),
            Label($"VCO 输入 {(shizhong.PllInputHz>0?Rate(shizhong.PllInputHz):"—")}  ·  VCO 输出 {(shizhong.VcoHz>0?Rate(shizhong.VcoHz):"—")}",11.5,true),
            Hint($"PLLCLK {Rate(shizhong.PllOutputHz)} → SYSCLK MUX"),Hint($"PLLQCLK {Rate(shizhong.PllQHz)} → PLL48CLK / USB / SDIO / RNG"));
        Card(246,352,245,58,"IWDG 独立看门狗",Label("32 kHz · 直接来自 LSI",14,true));

        // ----- SYSCLK and high-speed outputs -----
        Card(530,26,214,128,"System Clock Mux",Row(sysHsi,sysHse,sysPll),Line("SYSCLK",mubiao,"MHz"),Hint("回车自动推算 PLL 和下游分频；来源："+shizhong.SourceLabel));
        Card(530,170,214,76,"PLL48CLK",Label(Rate(shizhong.PllQHz),17,true),Hint("USB OTG FS / SDIO / RNG · VCO ÷ PLLQ"));
        var ahbCard=Card(784,26,190,112,"AHB Prescaler",Line("÷",ahb),Label($"HCLK / FCLK  {Rate(shizhong.HclkHz)}",15,true),Hint("Cortex-M4 内核、存储器、DMA · 最高 168 MHz"));
        // A small "core clock summary" block keeps the AHB output readable like CubeMX's output pins.
        Card(784,160,190,66,"内核 / 总线时钟",Label($"CPU {Rate(shizhong.HclkHz)}",13,true),Hint($"AHB ÷{cfg.AhbDiv} · Flash 等待 {shizhong.FlashWaitStates} 周期"));
        Card(530,262,214,92,"Flash 等待周期",Label($"{shizhong.FlashWaitStates} WS",18,true),Hint($"按 HCLK {Rate(shizhong.HclkHz)}、3.3 V 计算"));
        // APB and peripheral branches
        Card(1004,22,185,116,"APB1 Prescaler",Line("÷",apb1),Label($"PCLK1  {Rate(shizhong.Apb1Hz)}",15,true),Hint($"TIMxCLK {Rate(shizhong.Apb1TimerHz)} · TIM2–7 / 12–14 · PCLK1 ≤42 MHz"));
        Card(1004,148,185,116,"APB2 Prescaler",Line("÷",apb2),Label($"PCLK2  {Rate(shizhong.Apb2Hz)}",15,true),Hint($"TIMxCLK {Rate(shizhong.Apb2TimerHz)} · TIM1 / 8–11 · PCLK2 ≤84 MHz"));
        Card(1004,274,185,96,"ADC 时钟",Line("÷",moshuZhuanhuan),Label($"ADCCLK {Rate(adcHz)}",15,true),Hint("ADC1/2/3 · 最多 36 MHz"));
        var rtcKapian=Card(1004,382,185,178,"RTC 时钟源",new WrapPanel{Width=166,Children={rtcNone,rtcLsi,rtcLse,rtcHse}},
            Row(Label("HSE 分频 ÷"),rtcDiv,Label("(2–31)",11,false,Ui.Muted)),Label($"RTCCLK  {RtcRate()}",14,true),Hint("低速域：LSE 32.768 kHz / LSI 32 kHz / HSE÷2–31"));
        // Decorative input/output labels
        var shuoming=new TextBlock{Text="可在 SYSCLK 框填目标频率并按回车反算；也可直接改 PLL 或分频，回车重算下游。明确填写的总线分频不会被覆盖。",FontSize=11,Foreground=Ui.Muted,TextWrapping=TextWrapping.Wrap};
        Canvas.SetLeft(shuoming,12);Canvas.SetTop(shuoming,H-18);shuoming.Width=W-24;huabu.Children.Add(shuoming);

        void Apply()
        {
            localError.Text="";
            bool TryDouble(TextBox box,string label,out double value)
            {
                if(double.TryParse((box.Text??"").Trim(),NumberStyles.Float,CultureInfo.InvariantCulture,out value)||double.TryParse((box.Text??"").Trim(),NumberStyles.Float,CultureInfo.CurrentCulture,out value))return true;
                localError.Text=label+" 必须是数字。";return false;
            }
            bool TryInt(TextBox box,string label,out int value)
            {
                if(int.TryParse((box.Text??"").Trim(),NumberStyles.Integer,CultureInfo.InvariantCulture,out value))return true;
                localError.Text=label+" 必须填写整数。";return false;
            }
            if(!TryDouble(hse,"HSE 输入频率",out double hseValue)||!TryInt(m,"PLLM",out int im)||!TryInt(n,"PLLN",out int inn)||!TryInt(p,"PLLP",out int ip)||!TryInt(q,"PLLQ",out int iq)||
               !TryInt(ahb,"AHB 预分频",out int ia)||!TryInt(apb1,"APB1 预分频",out int i1)||!TryInt(apb2,"APB2 预分频",out int i2)||!TryInt(moshuZhuanhuan,"ADC 预分频",out int iadc)||!TryInt(rtcDiv,"RTC HSE 分频",out int ird))
                return;
            var xiayiXiang=new Stm32ClockConfig
            {
                HseMHz=hseValue,Source=sysHsi.IsChecked==true?"HSI":sysHse.IsChecked==true?"HSE":"PLL",
                PllSource=pllHsi.IsChecked==true?"HSI":"HSE",PllM=im,PllN=inn,PllP=ip,PllQ=iq,
                AhbDiv=ia,Apb1Div=i1,Apb2Div=i2,AdcPrescaler=iadc,
                RtcSource=rtcLsi.IsChecked==true?"LSI":rtcLse.IsChecked==true?"LSE":rtcHse.IsChecked==true?"HSE":"None",RtcHseDivider=ird
            };
            bool fixedApb1=i1!=cfg.Apb1Div,fixedApb2=i2!=cfg.Apb2Div,fixedAdc=iadc!=cfg.AdcPrescaler;
            if(!string.Equals(mubiao.Text?.Trim(),yuanshiMubiao,StringComparison.Ordinal)){
                if(im!=cfg.PllM||inn!=cfg.PllN||ip!=cfg.PllP||iq!=cfg.PllQ){
                    localError.Text="本次同时改了 SYSCLK 目标及 PLL 参数。请先提交其中一种，避免覆盖手动值。";return;}
                if(!Stm32Clock.TrySystemTarget(xiayiXiang,mubiao.Text??"",out var solved,out var yuanyin,!fixedApb1,!fixedApb2,!fixedAdc)){
                    localError.Text=yuanyin;return;}
                xiayiXiang=solved;
            }else{
                Stm32Clock.AdjustDependentDividers(xiayiXiang,!fixedApb1,!fixedApb2,!fixedAdc);
            }
            var jieguo=Stm32Clock.Calculate(xiayiXiang);
            if(!jieguo.Valid){localError.Text=string.Join("；",jieguo.Errors);return;}
            commit(xiayiXiang);
        }
        var apply=ActionButton("应用时钟设置（回车）",Apply);var defaults=ActionButton("填入 F407 常用 168 MHz 配置",()=>commit(Stm32Clock.Preset("HSE",8,168)));
        var anniuJi=new WrapPanel{Margin=new Thickness(0,8,0,0)};anniuJi.Children.Add(apply);anniuJi.Children.Add(defaults);
        var gen=new StackPanel{Spacing=4};
        gen.Children.Add(new ScrollViewer{Content=huabu,HorizontalScrollBarVisibility=Avalonia.Controls.Primitives.ScrollBarVisibility.Auto,VerticalScrollBarVisibility=Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled});
        gen.Children.Add(anniuJi);gen.Children.Add(localError);
        Content=gen;
        foreach(var rongqiKuang in new[]{mubiao,hse,m,n,p,q,ahb,apb1,apb2,moshuZhuanhuan,rtcDiv})
            rongqiKuang.KeyDown+=(_,e)=>{if(e.Key==Key.Enter){Apply();e.Handled=true;}};
    }

    private Button ActionButton(string label,Action action)
    {
        var anniu=new Button{Content=label,Padding=new Thickness(11,6),CornerRadius=new CornerRadius(7),Background=Ui.Panel,BorderBrush=Ui.Edge,BorderThickness=new Thickness(1),Foreground=Ui.Ink,FontSize=12.5,Margin=new Thickness(0,0,7,0)};
        anniu.Click+=(_,_)=>action();return anniu;
    }
}

/// <summary>Draws the clock-path connections behind the editable STM32 clock-tree nodes.</summary>
internal sealed class Stm32ClockConnections : Control
{
    private readonly Stm32ClockConfig cfg;
    private readonly Stm32ClockResult clock;
    public Stm32ClockConnections(Stm32ClockConfig cfg,Stm32ClockResult clock){this.cfg=cfg;this.clock=clock;}

    public override void Render(DrawingContext dc)
    {
        base.Render(dc);
        var pen=new Pen(Brush.Parse("#80ABBD"),1.2);var penDim=new Pen(Brush.Parse("#C2D2DA"),1.1);
        void Seg(params Point[] pts){for(int xunhuanSuoyin=1;xunhuanSuoyin<pts.Length;xunhuanSuoyin++)dc.DrawLine(pen,pts[xunhuanSuoyin-1],pts[xunhuanSuoyin]);}
        void Dot(double x,double y){dc.DrawEllipse(Brush.Parse("#6D9EB2"),null,new Point(x,y),2,2);}
        // Oscillators into the PLL source selector.
        Seg(new Point(206,55),new Point(227,55),new Point(227,67),new Point(246,67));Dot(206,55);
        Seg(new Point(206,140),new Point(227,140),new Point(227,67),new Point(246,67));
        // PLL source selector -> PLL block.
        Seg(new Point(368,108),new Point(368,122));Dot(368,122);
        // PLLCLK -> SYSCLK mux; PLLQ -> PLL48CLK.
        Seg(new Point(491,200),new Point(510,200),new Point(510,75),new Point(530,75));Dot(530,75);
        // SYSCLK mux -> AHB prescaler.
        Seg(new Point(744,80),new Point(784,80));Dot(784,80);
        // HCLK distribution to APB1 / APB2 and the core.
        Seg(new Point(974,76),new Point(990,76),new Point(990,58),new Point(1004,58));Dot(1004,58);
        Seg(new Point(990,76),new Point(990,190),new Point(1004,190));Dot(1004,190);
        // PLLQ -> PLL48CLK.
        Seg(new Point(491,267),new Point(511,267),new Point(511,208),new Point(530,208));
        // LSI -> IWDG; LSE/LSI -> RTC source selector (schematic low-speed wires).
        Seg(new Point(206,521),new Point(235,521),new Point(235,380),new Point(246,380));
        Seg(new Point(206,451),new Point(232,451),new Point(232,560),new Point(1196,560),new Point(1196,490),new Point(1189,490));
        Seg(new Point(206,521),new Point(232,521),new Point(232,560));
        Seg(new Point(1004,400),new Point(994,400),new Point(994,578),new Point(206,578));
        Seg(new Point(1004,430),new Point(994,430));
    }
}
