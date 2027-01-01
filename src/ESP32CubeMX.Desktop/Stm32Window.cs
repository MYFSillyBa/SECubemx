using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using ESP32CubeMX.Core;

namespace ESP32CubeMX.Desktop;

/// <summary>Native STM32 configuration workspace. It is a peer of the ESP32 workspace with its own model, pins, clocks and generator.</summary>
internal sealed class Stm32Window : Window
{
    private Stm32ProjectConfig project;
    private string? projectFile;
    private string selectedPin="PA9",pinNotice="",_shizhongTishi="",peripheralNotice="",projectNotice="";
    private bool dirty,closingApproved;
    private readonly TabControl tabs=new();
    private readonly TabItem _yinjiaoBiaoqianye=new(){Header="引脚配置"},peripheralTab=new(){Header="外设配置"},clockTab=new(){Header="时钟配置"},projectTab=new(){Header="工程管理"};
    private readonly TextBlock status=new(){Foreground=Ui.Muted,FontSize=12,VerticalAlignment=VerticalAlignment.Center};
    private readonly TextBlock counts=new(){Foreground=Ui.Muted,FontSize=12,VerticalAlignment=VerticalAlignment.Center};

    public Stm32Window(string? path=null)
    {
        if(path is null)project=Stm32ProjectRules.NewProject();
        else { project=Stm32ProjectStore.Load(path);projectFile=path; }
        selectedPin=project.Pins.FirstOrDefault()?.Pin??"PA9";
        Title="SECubemx — STM32 配置";Icon=Ui.AppIcon;Width=1500;Height=900;MinWidth=1100;MinHeight=700;
        Background=Ui.Page;Foreground=Ui.Ink;FontFamily=new("Segoe UI Variable Text, Segoe UI, Microsoft YaHei UI");
        tabs.Items.Add(_yinjiaoBiaoqianye);tabs.Items.Add(peripheralTab);tabs.Items.Add(clockTab);tabs.Items.Add(projectTab);
        tabs.Margin=new Thickness(8,6,8,0);
        Content=gjbj();
        sxqb();
        if(projectFile is not null)RecentProjectStore.Default.Remember(projectFile,ProjectHistoryKind.Stm32,project.Name);
        Closing+=async (_,e)=>
        {
            if(!dirty||closingApproved)return;
            e.Cancel=true;
            var xuanzeXiang=await AskCloseChoiceAsync();
            if(xuanzeXiang==Stm32SaveChoice.Save){if(await ybbcgc()){closingApproved=true;Close();}}
            else if(xuanzeXiang==Stm32SaveChoice.Discard){closingApproved=true;Close();}
        };
    }

    private Control gjbj()
    {
        var gen=new Grid{RowDefinitions=new("Auto,Auto,*,28")};
        var brand=new Grid{ColumnDefinitions=new("*,Auto"),ColumnSpacing=14,Margin=new Thickness(16,10)};
        var logo=new Border{Width=36,Height=36,CornerRadius=new CornerRadius(9),Background=Brushes.Transparent,Child=new Image{Source=Ui.AppBitmap,Stretch=Stretch.Uniform},ClipToBounds=true};
        var biaoji=new StackPanel{Orientation=Orientation.Horizontal,Spacing=10,VerticalAlignment=VerticalAlignment.Center};
        biaoji.Children.Add(logo);biaoji.Children.Add(new StackPanel{Spacing=1,VerticalAlignment=VerticalAlignment.Center,Children={
            new TextBlock{Text="SECubemx · STM32 工作台",FontSize=16,FontWeight=FontWeight.SemiBold,Foreground=Ui.Ink},
            new TextBlock{Text="STM32F407VG · 引脚复用 / 时钟 / CMake / Keil",FontSize=11.5,Foreground=Ui.Muted}}});
        brand.Children.Add(biaoji);
        var navigation=new StackPanel{Orientation=Orientation.Horizontal,Spacing=8,VerticalAlignment=VerticalAlignment.Center};
        var back=new Button{Content="返回",Padding=new Thickness(12,6),CornerRadius=new CornerRadius(7),Background=Brush.Parse("#EEF5F7"),BorderThickness=new Thickness(0),Foreground=Ui.Ink};
        back.Click+=async(_,_)=>await Guard(async()=>Close());navigation.Children.Add(back);
        Grid.SetColumn(navigation,1);brand.Children.Add(navigation);
        gen.Children.Add(new Border{Background=Brush.Parse("#F7FBFC"),BorderBrush=Ui.Edge,BorderThickness=new Thickness(0,0,0,1),Child=brand});

        var gongjulan=new Grid{ColumnDefinitions=new("*,Auto"),Margin=new Thickness(10,7)};
        var caozuoJi=new WrapPanel{Orientation=Orientation.Horizontal};
        void Add(Control control){control.Margin=new Thickness(0,0,6,0);caozuoJi.Children.Add(control);}
        Add(ToolbarButton("新建",ybxjgc));Add(ToolbarButton("打开",ybdkgc));Add(ToolbarButton("保存",ybbcgc));Add(ToolbarButton("另存为…",async()=>{await SaveProjectAsAsync(true);}));Add(ToolbarButton("生成代码",GenerateAsync));
        gongjulan.Children.Add(caozuoJi);
        var leixingBiaoqian=new Border{Background=Brush.Parse("#EAF6FA"),BorderBrush=Ui.Accent,BorderThickness=new Thickness(1),CornerRadius=new CornerRadius(7),Padding=new Thickness(10,4),Child=new TextBlock{Text="STM32F407VG · LQFP100",Foreground=Ui.Accent,FontSize=12,FontWeight=FontWeight.SemiBold}};
        Grid.SetColumn(leixingBiaoqian,1);gongjulan.Children.Add(leixingBiaoqian);
        gen.Children.Add(new Border{Background=Ui.Panel,BorderBrush=Ui.Edge,BorderThickness=new Thickness(0,0,0,1),Child=gongjulan});Grid.SetRow((Control)gen.Children[^1],1);

        Grid.SetRow(tabs,2);gen.Children.Add(tabs);
        var dibu=new Grid{ColumnDefinitions=new("*,Auto")};dibu.Children.Add(status);Grid.SetColumn(counts,1);dibu.Children.Add(counts);
        var footerBorder=new Border{Background=Brush.Parse("#F1F6F8"),BorderBrush=Ui.Edge,BorderThickness=new Thickness(0,1,0,0),Padding=new Thickness(10,4),Child=dibu};Grid.SetRow(footerBorder,3);gen.Children.Add(footerBorder);
        return gen;
    }

    private Button ToolbarButton(string label,Func<Task> action)
    {
        var anniu=new Button{Content=label,Padding=new Thickness(12,6),CornerRadius=new CornerRadius(7),Background=Ui.Subtle,BorderThickness=new Thickness(0),Foreground=Ui.Ink,FontSize=13};
        anniu.Click+=async(_,_)=>await Guard(action);return anniu;
    }
    private Button ActionButton(string label,Func<Task> action,int padX=12,int padY=7)
    {
        var anniu=new Button{Content=label,Padding=new Thickness(padX,padY),CornerRadius=new CornerRadius(7),Background=Ui.Panel,BorderBrush=Ui.Edge,BorderThickness=new Thickness(1),Foreground=Ui.Ink,FontSize=13};
        anniu.Click+=async(_,_)=>await Guard(action);return anniu;
    }
    private async Task Guard(Func<Task> action){try{await action();}catch(Exception yichang){szzt(yichang.Message);await MessageAsync("STM32 配置",yichang.Message);}}
    private void szzt(string text)=>Dispatcher.UIThread.Post(()=>status.Text=text);
    private void bjybg(){dirty=true;Title=$"SECubemx — {project.Name} *";}
    private void sxbt()=>Title=$"SECubemx — {project.Name}{(dirty?" *":"")}";

    private void sxqb()
    {
        var mcu=Stm32Catalog.Get(project.Target);
        _yinjiaoBiaoqianye.Content=gjyjym(mcu);peripheralTab.Content=gjwsym(mcu);clockTab.Content=gjszym(mcu);projectTab.Content=gjgcym(mcu);
        var d=Stm32ProjectRules.Validate(project);
        counts.Text=$"{project.Pins.Count} 引脚 · {d.Count(x=>x.Severity=="错误")} 错误 · {d.Count(x=>x.Severity=="警告")} 警告";
        sxbt();
    }
    private static TextBlock Heading(string text)=>new(){Text=text,FontSize=16,FontWeight=FontWeight.SemiBold,Foreground=Ui.Ink};
    private static TextBlock Sub(string text)=>new(){Text=text,FontSize=12,Foreground=Ui.Muted,TextWrapping=TextWrapping.Wrap};
    private static Control PageScroll(Control content)=>new ScrollViewer{Content=new Border{Background=Ui.Panel,BorderBrush=Ui.Edge,BorderThickness=new Thickness(1),CornerRadius=new CornerRadius(6),Padding=new Thickness(14),Margin=new Thickness(6),Child=content},HorizontalScrollBarVisibility=Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled};
    private static Border Notice(string text)=>new(){Background=Brush.Parse("#FFF1E4"),BorderBrush=Brush.Parse("#E8C59A"),BorderThickness=new Thickness(1),CornerRadius=new CornerRadius(7),Padding=new Thickness(10,7),Child=new TextBlock{Text=text,Foreground=Brush.Parse("#825919"),TextWrapping=TextWrapping.Wrap,FontSize=12}};
    private Control DiagnosticBanner()
    {
        var liebiao=Stm32ProjectRules.Validate(project);
        if(liebiao.Count==0)return new Border{Background=Brush.Parse("#EEF8F3"),BorderBrush=Brush.Parse("#B9DBC9"),BorderThickness=new Thickness(1),CornerRadius=new CornerRadius(7),Padding=new Thickness(10,6),Child=Sub("当前配置通过校验。")};
        return Notice(string.Join("\n",liebiao.Take(5).Select(d=>$"{d.Severity} · {d.Message}"))+(liebiao.Count>5?$"\n…另有 {liebiao.Count-5} 条":""));
    }

    private Control gjyjym(Stm32Mcu mcu)
    {
        var yemian=new Grid{RowDefinitions=new("Auto,Auto,*"),RowSpacing=8,Margin=new Thickness(6)};
        yemian.Children.Add(DiagnosticBanner());
        yemian.Children.Add(Sub("选择左侧引脚后，在右侧从该引脚真实支持的复用功能中选择。功能名可为 USART1_TX、I2C1_SCL、SPI1_SCK、TIM1_CH1、ADC1_IN0 等；GPIO_Input/Output/OpenDrain/Interrupt 为通用模式。"));
        Grid.SetRow(yemian.Children[^1],1);
        var zhuti=new Grid{ColumnDefinitions=new("*,12,360")};Grid.SetRow(zhuti,2);yemian.Children.Add(zhuti);
        var biaoge=new StackPanel{Spacing=0};
        var head=new Grid{ColumnDefinitions=new("42,92,1.3*,1.4*"),ColumnSpacing=8,Margin=new Thickness(4,5)};
        foreach(var (wenben,col) in new[]{("焊盘",0),("引脚",1),("分配功能",2),("标签",3)}){var t=new TextBlock{Text=wenben,FontSize=11.5,Foreground=Ui.Muted,FontWeight=FontWeight.SemiBold};Grid.SetColumn(t,col);head.Children.Add(t);}
        biaoge.Children.Add(head);
        foreach(var yinjiao in mcu.Pins)
        {
            var fenpei=project.Pins.FirstOrDefault(p=>p.Pin==yinjiao.Name);bool yiXuanxiang=yinjiao.Name==selectedPin;
            var hang=new Button{Padding=new Thickness(4,5),HorizontalAlignment=HorizontalAlignment.Stretch,HorizontalContentAlignment=HorizontalAlignment.Stretch,Background=yiXuanxiang?Brush.Parse("#E2F1F7"):Ui.Panel,BorderBrush=Ui.Edge,BorderThickness=new Thickness(0,0,0,1),CornerRadius=new CornerRadius(0),MinHeight=29};
            var wangge=new Grid{ColumnDefinitions=new("42,92,1.3*,1.4*"),ColumnSpacing=8};
            void tjwb(string? value,int col,bool bold=false,IBrush? brush=null){var t=new TextBlock{Text=value??"",FontSize=12,Foreground=brush??(yinjiao.IsIo?Ui.Ink:Ui.Muted),FontWeight=bold?FontWeight.SemiBold:FontWeight.Normal,VerticalAlignment=VerticalAlignment.Center,TextTrimming=TextTrimming.CharacterEllipsis};Grid.SetColumn(t,col);wangge.Children.Add(t);}
            tjwb(yinjiao.Number.ToString(),0);tjwb(yinjiao.Name,1,yinjiao.IsIo);tjwb(fenpei?.Function??(yinjiao.IsIo?"未配置":yinjiao.Type),2);tjwb(fenpei?.Label??"",3,false,Ui.Muted);
            hang.Content=wangge;string yinjiaoMingcheng=yinjiao.Name;hang.Click+=(_,_)=>{selectedPin=yinjiaoMingcheng;pinNotice="";sxqb();};biaoge.Children.Add(hang);
        }
        zhuti.Children.Add(new ScrollViewer{Content=new Border{Background=Ui.Panel,BorderBrush=Ui.Edge,BorderThickness=new Thickness(1),CornerRadius=new CornerRadius(6),Padding=new Thickness(6),Child=biaoge},HorizontalScrollBarVisibility=Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled});
        Grid.SetColumn(zhuti.Children[^1],0);
        var bianjiqi=new ScrollViewer{Content=gjyjbjq(mcu),HorizontalScrollBarVisibility=Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled};
        Grid.SetColumn(bianjiqi,2);zhuti.Children.Add(bianjiqi);
        return yemian;
    }

    private Control gjyjbjq(Stm32Mcu mcu)
    {
        var yinjiao=mcu.FindPin(selectedPin)??mcu.FindPin("PA9")!;selectedPin=yinjiao.Name;
        var mianban=new StackPanel{Spacing=9};
        mianban.Children.Add(Heading($"{yinjiao.Name} · 焊盘 {yinjiao.Number}"));
        if(!yinjiao.IsIo)
        {
            mianban.Children.Add(Notice($"{yinjiao.Name} 是{TypeLabel(yinjiao.Type)}引脚，不是可配置 I/O。请在左侧选择 I/O 引脚。"));
            return new Border{Background=Ui.Panel,BorderBrush=Ui.Edge,BorderThickness=new Thickness(1),CornerRadius=new CornerRadius(6),Padding=new Thickness(14),Child=mianban};
        }
        var yiyouXiang=project.Pins.FirstOrDefault(p=>p.Pin==yinjiao.Name);
        var funcs=Stm32Catalog.Functions(mcu,yinjiao).Select(f=>f.Name).Prepend("未配置").ToArray();
        var gongneng=new ComboBox{ItemsSource=funcs,SelectedItem=yiyouXiang?.Function??"未配置",HorizontalAlignment=HorizontalAlignment.Stretch};
        var biaoqian=new TextBox{Text=yiyouXiang?.Label??"",Watermark="用户标签",HorizontalAlignment=HorizontalAlignment.Stretch};
        var pullUp=new CheckBox{Content="内部上拉",IsChecked=yiyouXiang?.PullUp??false};var pullDown=new CheckBox{Content="内部下拉",IsChecked=yiyouXiang?.PullDown??false};
        var initialHigh=new CheckBox{Content="上电初始高电平（输出）",IsChecked=yiyouXiang?.InitialHigh??false};
        var interrupt=new ComboBox{ItemsSource=new[]{"Both","Rising","Falling"},SelectedItem=yiyouXiang?.InterruptMode??"Both",HorizontalAlignment=HorizontalAlignment.Stretch};
        mianban.Children.Add(Field("复用功能 / GPIO 模式",gongneng));
        mianban.Children.Add(Field("标签",biaoqian));
        var checks=new WrapPanel();checks.Children.Add(pullUp);checks.Children.Add(pullDown);mianban.Children.Add(checks);
        mianban.Children.Add(initialHigh);
        mianban.Children.Add(Field("GPIO_Interrupt 触发方式",interrupt));
        if(pinNotice.Length>0)mianban.Children.Add(Notice(pinNotice));
        var caozuoJi=new StackPanel{Orientation=Orientation.Horizontal,Spacing=8};
        caozuoJi.Children.Add(ActionButton("应用该引脚",()=>{
            string xuanzeXiang=gongneng.SelectedItem as string??"未配置";
            if(xuanzeXiang=="未配置")project.Pins.RemoveAll(p=>p.Pin==yinjiao.Name);
            else
            {
                var xiangmuXiang=project.Pins.FirstOrDefault(p=>p.Pin==yinjiao.Name);
                if(xiangmuXiang is null){xiangmuXiang=new Stm32PinAssignment{Pin=yinjiao.Name};project.Pins.Add(xiangmuXiang);}
                xiangmuXiang.Function=xuanzeXiang;xiangmuXiang.Label=(biaoqian.Text??"").Trim();xiangmuXiang.PullUp=pullUp.IsChecked==true;xiangmuXiang.PullDown=pullDown.IsChecked==true;xiangmuXiang.InitialHigh=initialHigh.IsChecked==true;xiangmuXiang.InterruptMode=interrupt.SelectedItem as string??"Both";
            }
            Stm32ProjectRules.SynchronizePeripherals(project);
            var cuowuJi=Stm32ProjectRules.Validate(project).Where(d=>d.Severity=="错误").ToArray();
            pinNotice=cuowuJi.Length==0?"":cuowuJi[0].Message;bjybg();sxqb();szzt(cuowuJi.Length==0?"已应用 "+yinjiao.Name+" 的配置":"已应用，但仍有校验问题："+cuowuJi[0].Message);return Task.CompletedTask;
        }));
        caozuoJi.Children.Add(ActionButton("清除该引脚",()=>{project.Pins.RemoveAll(p=>p.Pin==yinjiao.Name);Stm32ProjectRules.SynchronizePeripherals(project);pinNotice="";bjybg();sxqb();return Task.CompletedTask;}));
        mianban.Children.Add(caozuoJi);
        mianban.Children.Add(Sub("可用功能来自 STM32CubeMX 官方数据库的 Alternate Function 映射。选用外设信号后，会自动建立对应外设参数页。"));
        return new Border{Background=Ui.Panel,BorderBrush=Ui.Edge,BorderThickness=new Thickness(1),CornerRadius=new CornerRadius(6),Padding=new Thickness(14),Child=mianban};
    }
    private static Control Field(string label,Control editor)=>new StackPanel{Spacing=4,Children={Sub(label),editor}};
    private static string TypeLabel(string type)=>type switch{"Power"=>"电源","Reset"=>"复位","Boot"=>"启动","I/O"=>"I/O",_=>type};

    private Control gjwsym(Stm32Mcu mcu)
    {
        var mianban=new StackPanel{Spacing=12};
        mianban.Children.Add(Heading("外设参数"));
        mianban.Children.Add(DiagnosticBanner());
        mianban.Children.Add(Sub("在“引脚配置”中把引脚设为外设复用功能（例如 PA9=USART1_TX、PA10=USART1_RX）后，对应实例会出现在这里。参数会写入生成的 HAL 初始化代码。"));
        var uses=Stm32ProjectRules.EffectivePeripherals(project).OrderBy(u=>KindOrder(u.Kind)).ThenBy(u=>u.Instance,StringComparer.Ordinal).ToArray();
        if(peripheralNotice.Length>0)mianban.Children.Add(Notice(peripheralNotice));
        if(uses.Length==0)mianban.Children.Add(Sub("当前还没有启用外设。也可以使用下面的“一键添加常用外设”快速创建可运行示例。"));
        foreach(var use in uses)mianban.Children.Add(gjwskp(use));
        mianban.Children.Add(Heading("一键添加常用外设"));
        mianban.Children.Add(Sub("仅在相关引脚空闲且功能不冲突时生效。STM32F407G-Discovery 风格的常用引脚：USART1(PA9/PA10)、I2C1(PB6/PB7)、SPI1(PA5/PA6/PA7)、TIM1_CH1(PA8)、ADC1_IN0(PA0)。"));
        var quick=new WrapPanel();
        AddQuick(quick,"USART1 · PA9/PA10",[("PA9","USART1_TX"),("PA10","USART1_RX")]);
        AddQuick(quick,"I2C1 · PB6/PB7",[("PB6","I2C1_SCL"),("PB7","I2C1_SDA")]);
        AddQuick(quick,"SPI1 · PA5/PA6/PA7",[("PA5","SPI1_SCK"),("PA6","SPI1_MISO"),("PA7","SPI1_MOSI")]);
        AddQuick(quick,"TIM1 PWM · PA8",[("PA8","TIM1_CH1")]);
        AddQuick(quick,"ADC1 · PA0",[("PA0-WKUP","ADC1_IN0")]);
        mianban.Children.Add(quick);
        return PageScroll(mianban);
    }
    private static int KindOrder(string kind)=>kind switch{"UART"=>1,"I2C"=>2,"SPI"=>3,"TIM"=>4,"ADC"=>5,_=>9};

    private void AddQuick(Panel parent,string title,(string Pin,string Function)[] signals)
    {
        var anniu=ActionButton(title,()=>{
            foreach(var (yinjiaoMingcheng,gongneng) in signals)
            {
                var yiyouXiang=project.Pins.FirstOrDefault(p=>p.Function==gongneng);
                if(yiyouXiang is not null)continue;
                var yinjiao=Stm32Catalog.Get(project.Target).FindPin(yinjiaoMingcheng);
                if(yinjiao is null||!Stm32Catalog.IsAllowed(Stm32Catalog.Get(project.Target),yinjiao,gongneng)){peripheralNotice=$"无法分配 {yinjiaoMingcheng} → {gongneng}。";return Task.CompletedTask;}
                var yishiyongXiang=project.Pins.FirstOrDefault(p=>p.Pin==yinjiao.Name);
                if(yishiyongXiang is not null){peripheralNotice=$"{yinjiao.Name} 已用于 {yishiyongXiang.Function}，不能同时分配给 {gongneng}。";return Task.CompletedTask;}
                project.Pins.Add(new Stm32PinAssignment{Pin=yinjiao.Name,Function=gongneng});
            }
            Stm32ProjectRules.SynchronizePeripherals(project);peripheralNotice="";bjybg();sxqb();szzt("已添加 "+title);return Task.CompletedTask;
        },10,6);anniu.Margin=new Thickness(0,0,8,8);parent.Children.Add(anniu);
    }

    private Control gjwskp(Stm32PeripheralUse use)
    {
        var card=new StackPanel{Spacing=7};
        var head=new StackPanel{Orientation=Orientation.Horizontal,Spacing=10};
        head.Children.Add(new TextBlock{Text=use.Instance,FontSize=15,FontWeight=FontWeight.SemiBold,Foreground=Ui.Ink});
        head.Children.Add(new Border{Background=Ui.Subtle,BorderBrush=Ui.Edge,BorderThickness=new Thickness(1),CornerRadius=new CornerRadius(5),Padding=new Thickness(6,1),Child=new TextBlock{Text=use.Kind,FontSize=11,Foreground=Ui.Muted}});
        card.Children.Add(head);
        card.Children.Add(Sub("引脚："+string.Join(" · ",use.Pins.Select(p=>p.Pin+" → "+p.Function))));
        var shezhi=use.Settings;
        StackPanel Param(string label,string key,int fallback) {var rongqiKuang=new TextBox{Text=shezhi.Parameters.GetValueOrDefault(key)??fallback.ToString(),Width=150,HorizontalAlignment=HorizontalAlignment.Left};var mianban=new StackPanel{Spacing=3};mianban.Children.Add(Sub(label));mianban.Children.Add(rongqiKuang);return mianban;}
        void Apply(params (string Key,TextBox Box)[] fields){foreach(var f in fields){if(!int.TryParse(f.Box.Text,out int zhi)){peripheralNotice=f.Key+" 必须是整数。";sxqb();return;}shezhi.Parameters[f.Key]=zhi.ToString();}peripheralNotice="";bjybg();sxqb();szzt(use.Instance+" 参数已更新");}
        void Remove(){project.Pins.RemoveAll(p=>Stm32ProjectRules.Split(p.Function).Instance==use.Instance);Stm32ProjectRules.SynchronizePeripherals(project);peripheralNotice="";bjybg();sxqb();}
        if(use.Kind=="UART")
        {
            var baud=Param("波特率 (bps)","BaudRate",115200);var word=Param("数据位 (8/9)","WordLength",8);var stop=Param("停止位 (1/2)","StopBits",1);var parity=Param("校验 (0 无 / 1 偶 / 2 奇)","Parity",0);
            var row=new WrapPanel();foreach(var f in new[]{baud,word,stop,parity})row.Children.Add(f);card.Children.Add(row);
            var button=ActionButton("应用参数",()=>{Apply(("BaudRate",(TextBox)baud.Children[1]),("WordLength",(TextBox)word.Children[1]),("StopBits",(TextBox)stop.Children[1]),("Parity",(TextBox)parity.Children[1]));return Task.CompletedTask;});card.Children.Add(button);
        }
        else if(use.Kind is "I2C" or "SPI")
        {
            string jian=use.Kind=="I2C"?"ClockHz":"ClockHz";var clock=Param(use.Kind=="I2C"?"I²C 时钟 (Hz)":"SPI 时钟 (Hz)",jian,use.Kind=="I2C"?100000:1000000);
            if(use.Kind=="SPI"){var mode=Param("SPI 模式 (0–3)","Mode",0);var row=new WrapPanel();row.Children.Add(clock);row.Children.Add(mode);card.Children.Add(row);var button=ActionButton("应用参数",()=>{Apply(("ClockHz",(TextBox)clock.Children[1]),("Mode",(TextBox)mode.Children[1]));return Task.CompletedTask;});card.Children.Add(button);}
            else{card.Children.Add(clock);var button=ActionButton("应用参数",()=>{Apply(("ClockHz",(TextBox)clock.Children[1]));return Task.CompletedTask;});card.Children.Add(button);}
        }
        else if(use.Kind=="TIM")
        {
            var freq=Param("PWM 频率 (Hz)","FrequencyHz",1000);var duty=Param("占空比 (%)","DutyPercent",50);var row=new WrapPanel();row.Children.Add(freq);row.Children.Add(duty);card.Children.Add(row);
            var button=ActionButton("应用参数",()=>{Apply(("FrequencyHz",(TextBox)freq.Children[1]),("DutyPercent",(TextBox)duty.Children[1]));return Task.CompletedTask;});card.Children.Add(button);
        }
        else if(use.Kind=="ADC")card.Children.Add(Sub("ADC1 单通道：上电只初始化该通道，读数由用户代码通过 HAL_ADC_Start / HAL_ADC_PollForConversion / HAL_ADC_GetValue 完成。"));
        card.Children.Add(ActionButton("移除此外设引脚",()=>{Remove();return Task.CompletedTask;},10,5));
        return new Border{Background=Ui.Panel,BorderBrush=Ui.Edge,BorderThickness=new Thickness(1),CornerRadius=new CornerRadius(6),Padding=new Thickness(12),Child=card};
    }

    private Control gjszym(Stm32Mcu mcu)
    {
        var mianban=new StackPanel{Spacing=10};
        mianban.Children.Add(Heading("STM32 时钟配置 · 完整交互式时钟树"));
        mianban.Children.Add(DiagnosticBanner());
        var shizhong=Stm32Clock.Calculate(project.Clock);
        if(_shizhongTishi.Length>0)mianban.Children.Add(Notice(_shizhongTishi));
        var shu=new Stm32ClockTree(project,next=>
        {
            var jieguo=Stm32Clock.Calculate(next);project.Clock=next;
            _shizhongTishi=jieguo.Valid?"":string.Join("；",jieguo.Errors);bjybg();sxqb();
            szzt(jieguo.Valid?$"时钟已更新：SYSCLK {jieguo.Rate(jieguo.SysClkHz)} · HCLK {jieguo.Rate(jieguo.HclkHz)} · APB1 {jieguo.Rate(jieguo.Apb1Hz)} · APB2 {jieguo.Rate(jieguo.Apb2Hz)} · RTC {jieguo.Rate(Stm32Clock.RtcHz(next)??0)}":"时钟配置已更新但存在错误："+_shizhongTishi);
        });
        mianban.Children.Add(shu);
        if(!shizhong.Valid)mianban.Children.Add(Notice("当前时钟配置无效："+string.Join("；",shizhong.Errors)));
        mianban.Children.Add(Sub("上图是 STM32F407 的完整主时钟树：HSI/HSE/LSE/LSI、PLL 输入选择与 M/N/P/Q、SYSCLK 选择、AHB→HCLK→APB1/APB2、定时器倍频、ADC 预分频、PLL48CLK、RTC 时钟源和 IWDG。每个数值框都可以直接填写，不再使用 CPU 目标频率预设下拉框。"));
        mianban.Children.Add(Sub($"当前：{Stm32Clock.Describe(shizhong)}；Flash 等待周期 {shizhong.FlashWaitStates}。约束：HSE 4–26 MHz；PLLM 2–63、PLLN 50–432、PLLP 只能 2/4/6/8、PLLQ 2–15；VCO 输入 0.95–2.10 MHz、VCO 输出 {Stm32Clock.MinVcoMHz}–{Stm32Clock.MaxVcoMHz} MHz，启用时 PLLP 输出最低 {Stm32Clock.MinPllOutMHz} MHz（Flash 等待周期按 HCLK、3.3 V 计算）；SYSCLK/HCLK ≤168 MHz；APB1 ≤42 MHz；APB2 ≤84 MHz；ADC ≤36 MHz；AHB/APB 分频只能取 1/2/4/8/16（AHB 还可 64/128/256/512）。"));
        mianban.Children.Add(Sub("时钟源来自 STM32F407 数据手册 RCC 规则与 STM32CubeMX 的时钟配置模型；HSE 通过 HAL 的 HSE_VALUE 传给驱动。RTC 选择 HSE÷N 时会启用 HSE 并写入 RCC 外设时钟配置。"));
        return PageScroll(mianban);
    }
    private Control gjgcym(Stm32Mcu mcu)
    {
        var mianban=new StackPanel{Spacing=12};
        mianban.Children.Add(Heading("工程管理"));
        mianban.Children.Add(DiagnosticBanner());
        mianban.Children.Add(new Border{Background=Ui.Subtle,BorderBrush=Ui.Edge,BorderThickness=new Thickness(1),CornerRadius=new CornerRadius(6),Padding=new Thickness(12),Child=new StackPanel{Spacing=4,Children={
            new TextBlock{Text=mcu.Name+"  ·  "+mcu.Package,FontSize=15,FontWeight=FontWeight.SemiBold},Sub($"{mcu.Core} · 最高 {mcu.MaxCpuMHz} MHz · {mcu.FlashKb} KB Flash · {mcu.RamKb} KB SRAM + {mcu.CcmRamKb} KB CCM"),Sub("芯片数据："+mcu.Source+" · SHA-256 "+mcu.SourceSha256[..16]+"…")}}});
        var mingcheng=new TextBox{Text=project.Name,Width=350};var pathBox=new TextBox{Text=project.CubeF4Path,Width=650};var cmake=new CheckBox{Content="CMake + arm-none-eabi-gcc",IsChecked=project.GenerateCMake};var keil=new CheckBox{Content="Keil MDK-ARM (.uvprojx)",IsChecked=project.GenerateKeil};
        mianban.Children.Add(Field("工程名称（C 标识符，字母/数字/下划线）",mingcheng));
        var lujingHang=new StackPanel{Orientation=Orientation.Horizontal,Spacing=8};lujingHang.Children.Add(pathBox);
        lujingHang.Children.Add(ActionButton("自动查找 STM32CubeF4",()=>{string zhaodaoXiang=Stm32ProjectRules.FindCubeF4Path()??"";if(zhaodaoXiang.Length==0){projectNotice="没有找到 STM32CubeF4 固件包，请手动填写路径或设置 STM32_CUBE_F4_PATH。";sxqb();return Task.CompletedTask;}pathBox.Text=zhaodaoXiang;return Task.CompletedTask;}));
        mianban.Children.Add(Field("STM32CubeF4 固件包目录",lujingHang));
        mianban.Children.Add(cmake);mianban.Children.Add(keil);
        if(projectNotice.Length>0)mianban.Children.Add(Notice(projectNotice));
        mianban.Children.Add(ActionButton("应用工程设置",()=>{project.Name=(mingcheng.Text??"").Trim();project.CubeF4Path=(pathBox.Text??"").Trim();project.GenerateCMake=cmake.IsChecked==true;project.GenerateKeil=keil.IsChecked==true;Stm32ProjectRules.SynchronizePeripherals(project);projectNotice=Stm32ProjectRules.Validate(project).All(d=>d.Severity!="错误")?"":"配置仍有错误，请查看页面顶部提示。";bjybg();sxqb();szzt("已应用 STM32 工程设置");return Task.CompletedTask;}));
        mianban.Children.Add(Sub("生成时写出 Core/Src/main.c、Core/Inc/main.h、HAL 配置头文件、CMakeLists.txt 与/或 <工程名>.uvprojx；同时写出工程根目录的 .stmx 以便继续编辑。"));
        mianban.Children.Add(Sub("当前内容：GPIO、UART/USART、I2C、SPI、TIM PWM、ADC1 单通道。CMake 需要 STM32CubeF4 与 Arm GNU 工具链，Keil 需要已安装 STM32F4 DFP 与 ARM Compiler。重新生成会保留 main.c 的 USER CODE 区块。"));
        mianban.Children.Add(Sub("工程文件："+(projectFile??"未保存（首次保存时选择 .stmx 路径）")));
        mianban.Children.Add(Sub("CMake 生成后在工程目录运行： cmake -S . -B build -G Ninja -DCMAKE_TOOLCHAIN_FILE=cmake/gcc-arm-none-eabi.cmake ; cmake --build build"));
        return PageScroll(mianban);
    }

    private async Task ybxjgc()
    {
        if(dirty&&!await ConfirmAsync("新建 STM32 工程","当前 STM32 工程有未保存的修改，继续新建？"))return;
        project=Stm32ProjectRules.NewProject();projectFile=null;dirty=false;selectedPin="PA9";pinNotice=_shizhongTishi=peripheralNotice=projectNotice="";sxqb();szzt("已新建 STM32F407VG 工程");
    }
    private async Task ybdkgc()
    {
        if(dirty&&!await ConfirmAsync("打开 STM32 工程","当前 STM32 工程有未保存的修改，继续打开其他工程？"))return;
        var wenjianJi=await StorageProvider.OpenFilePickerAsync(ProjectFileTypes.OpenStm32());
        if(wenjianJi.FirstOrDefault()?.TryGetLocalPath() is not string lujing)return;
        try{
            var geshi=Stm32ProjectRouting.Resolve(lujing);
            if(geshi==Stm32ProjectFormat.Hal2){await Stm32Hal2DeviceWindow.OpenSavedAsync(this,lujing);return;}
            if(geshi==Stm32ProjectFormat.Official)
            {
                var yianzhuangXiang=Stm32OfficialDatabase.DiscoverInstallation()??throw new InvalidDataException("当前缺少此 STM32 工程所需的器件资料。");
                var db=await Task.Run(()=>Stm32OfficialDatabase.Open(yianzhuangXiang));
                await new Stm32OfficialWindow(db,lujing).ShowDialog(this);return;
            }
            var loaded=Stm32ProjectStore.Load(lujing);project=loaded;projectFile=lujing;dirty=false;selectedPin=project.Pins.FirstOrDefault()?.Pin??"PA9";pinNotice=_shizhongTishi=peripheralNotice=projectNotice="";sxqb();RecentProjectStore.Default.Remember(lujing,ProjectHistoryKind.Stm32,project.Name);szzt("已打开 STM32 工程："+lujing);}catch(Exception yichang){await MessageAsync("打开 STM32 工程失败",yichang.Message);}
    }
    private Task<bool> ybbcgc()=>SaveProjectAsAsync(false);
    private async Task<bool> SaveProjectAsAsync(bool choosePath)
    {
        string? lujing=projectFile;
        if(lujing is null||choosePath)
        {
            lujing=await new Stm32SaveFormatDialog(project.Name,lujing,"此旧工程的专用配置尚未验证到 .ioc 的完整映射，请保存为 .stmx。").ShowDialog<string?>(this);
            if(lujing is null)return false;
        }
        try{Stm32ProjectStore.Save(project,lujing);projectFile=lujing;dirty=false;sxbt();RecentProjectStore.Default.Remember(lujing,ProjectHistoryKind.Stm32,project.Name);szzt("STM32 工程已保存："+lujing);return true;}
        catch(Exception yichang){await MessageAsync("保存失败",yichang.Message);return false;}
    }
    private async Task GenerateAsync()
    {
        var validation=Stm32ProjectRules.Validate(project).Where(d=>d.Severity=="错误").ToArray();
        if(validation.Length>0){await MessageAsync("STM32 配置尚不能生成","请先修复以下问题：\n\n"+string.Join("\n",validation.Take(8).Select(d=>"• "+d.Message)));return;}
        var dirs=await StorageProvider.OpenFolderPickerAsync(new(){Title="选择 STM32 工程输出目录"});
        if(dirs.FirstOrDefault()?.TryGetLocalPath() is not string mulu)return;
        try
        {
            Stm32ProjectGenerator.Generate(project,mulu);
            string stem=Path.GetFileNameWithoutExtension(Stm32ProjectGenerator.SafeName(project.Name));
            string gongchengLujing=Path.Combine(mulu,stem+".stmx");
            if(File.Exists(gongchengLujing)){projectFile=gongchengLujing;dirty=false;sxbt();RecentProjectStore.Default.Remember(gongchengLujing,ProjectHistoryKind.Stm32,project.Name);}
            szzt("STM32 工程已生成："+mulu);
            await MessageAsync("STM32 工程已生成",$"输出目录：\n{mulu}\n\n"+(project.GenerateCMake?"• CMake：使用 STM32CubeF4 与 arm-none-eabi-gcc\n":"")+(project.GenerateKeil?"• Keil：打开 "+stem+".uvprojx\n":"")+"\n请查看 README.md 中的构建命令。");
        }
        catch(Exception yichang){await MessageAsync("STM32 工程生成失败",yichang.Message);}
    }
    private Task<bool> ConfirmAsync(string title,string message) =>
        WorkspaceDialogs.ConfirmAsync(this,title,message,espLayout:false);

    private Task<Stm32SaveChoice> AskCloseChoiceAsync() =>
        WorkspaceDialogs.AskStm32SaveAsync(this);

    private Task MessageAsync(string title,string message) =>
        WorkspaceDialogs.MessageAsync(this,title,message);
}
