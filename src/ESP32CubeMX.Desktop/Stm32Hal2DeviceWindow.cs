using System.Globalization;
using System.Text.Json;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Controls.Shapes;
using Avalonia.Platform.Storage;
using ESP32CubeMX.Core;

namespace ESP32CubeMX.Desktop;

/// <summary>Package-specific HAL2 data browser and bounded pin-route editor.</summary>
internal sealed partial class Stm32Hal2DeviceWindow : Window
{
    private readonly Stm32Hal2Catalog catalog;
    private readonly Stm32Hal2DeviceEntry entry;
    private readonly ComboBox orderCodes;
    private readonly TextBlock orderNote;
    private readonly TabControl tabs=new();
    private string? code;
    private Stm32Hal2Limitations? restrictions;
    private string limitationStatus="";
    private static T Id<T>(T c,string id) where T:Control {AutomationProperties.SetAutomationId(c,id);return c;}
    private static TextBlock Text(string text,bool title=false)=>Stm32CatalogPicker.Message(text,title);
    private static Border Card(Control child)=>Stm32CatalogPicker.Card(child);
    private static ScrollViewer Scroll(Control child)=>new(){Content=child};
    private static string Dash(string? value)=>string.IsNullOrWhiteSpace(value)?"未记录":value;
    private static string Freq(decimal? hz)=>hz.HasValue?hz.Value.ToString("0.###",CultureInfo.InvariantCulture)+" Hz":"未知";

    public Stm32Hal2DeviceWindow(Stm32Hal2Catalog catalog,Stm32Hal2DeviceEntry entry,Stm32Hal2PinConfiguration? opened=null,string? openedPath=null,string? initialOrderCode=null)
    {
        this.catalog=catalog;this.entry=entry;config=opened;_gongchengLujing=openedPath;Title=WindowTitle;
        Icon=Ui.AppIcon;Width=1440;Height=900;MinWidth=1100;MinHeight=680;
        Background=Ui.Page;Foreground=Ui.Ink;FontFamily=new("Segoe UI Variable Text, Segoe UI, Microsoft YaHei UI");
        var toubu=new StackPanel{Spacing=4};
        toubu.Children.Add(Id(Text("SECubemx · "+entry.ReferenceName,true),"Hal2DeviceTitle"));
        toubu.Children.Add(Text($"{entry.Family} · {entry.Line} · {entry.Package} · 裸片 {entry.DieName}"));
        toubu.Children.Add(Id(new Border{Background=Ui.BrandYellowSoft,Padding=new Thickness(8,6),Child=Text("可配置引脚并保存 STM32 工程。外设、时钟和中断页面当前提供器件资料，不写入芯片。")},"Hal2ReadOnlyNotice"));
        orderCodes=Id(new ComboBox{ItemsSource=entry.OrderCodes,SelectedItem=opened?.OrderCode??initialOrderCode??(entry.OrderCodes.Count==1?entry.OrderCodes[0]:null),
            PlaceholderText="请选择完整型号",MinWidth=245},"Hal2OrderCode");
        code=orderCodes.SelectedItem as string;
        orderNote=Text("");toubu.Children.Add(EditorToolbar(opened));toubu.Children.Add(orderNote);
        var gen=new Grid{Margin=new Thickness(12),RowDefinitions=new("Auto,*,Auto"),RowSpacing=9};
        gen.Children.Add(Card(toubu));Grid.SetRow(tabs,1);gen.Children.Add(tabs);
        var dibu=Footer();Grid.SetRow(dibu,2);gen.Children.Add(dibu);
        Content=gen;Id(tabs,"Hal2DeviceTabs");
        var builders=new (string Caption,Func<Control> Build)[]{("引脚与封装",BuildPins),("外设资料",BuildPeripherals),("时钟树",BuildClock),("DMA / NVIC / EXTI",BuildAuxiliary),("来源与上下文",BuildSource)};
        foreach(var b in builders)tabs.Items.Add(new TabItem{Header=b.Caption});
        void xsbqy(){if(tabs.SelectedItem is TabItem t&&t.Content is null){
            try{t.Content=builders[tabs.SelectedIndex].Build();}
            catch(Exception ex){t.Content=Card(Text("该页静态描述不可用："+ex.Message));}}}
        orderCodes.SelectionChanged+=(_,_)=>{
            code=orderCodes.SelectedItem as string;gxwzxhts();gxgjl();
            // SKU-dependent view is rebuilt from the same source, not guessed from a die-wide capability.
            if(tabs.Items[1] is TabItem t)t.Content=null;xsbqy();
        };
        try{var lujing=catalog.ResolveDescriptor(entry,"limitations");if(lujing is not null)restrictions=Stm32Hal2Metadata.LoadLimitations(lujing);
            else limitationStatus="未匹配限制描述符。";}
        catch(Exception ex){limitationStatus="限制描述读取失败："+ex.Message;}
        gxwzxhts();gxgjl();tabs.SelectionChanged+=(_,e)=>{if(ReferenceEquals(e.Source,tabs))xsbqy();};tabs.SelectedIndex=0;xsbqy();
    }
    private void gxwzxhts()=>orderNote.Text=code is null?"尚未选择完整型号。以下显示该封装与裸片的资料，具体芯片可用的外设可能不同。":
        "已选择 "+code+"；"+(restrictions?.For(code) is {} cut?
            $"官方资料标明该型号不含 {cut.RemovedPeripherals.Count} 个外设、{cut.RemovedMiddlewares.Count} 个中间件、{cut.RemovedUtilities.Count} 个工具组件。":
            "官方资料未列出该型号的具体限制，不代表所有功能都可用。"+limitationStatus);
    private string Required(string kind)=>catalog.ResolveDescriptor(entry,kind)??throw new InvalidDataException("缺少经过匹配的 "+kind+" 描述符。");
    private Control BuildPins()
    {
        var shuju=Stm32Hal2Metadata.LoadPinout(Required("pinout"));
        var qijian=Stm32CatalogPicker.DiagramDevice(entry,shuju);
        var host=Id(new ContentControl(),"Hal2PinReadback");
        var liebiao=Id(new ListBox{ItemTemplate=new FuncDataTemplate<Stm32Hal2Position>((p,_)=>Text(p is null?"":PositionText(p)))},"Hal2PinList");
        string PositionText(Stm32Hal2Position p)=>p.Position+" · "+(p.Bonds.Count==0?"NC":string.Join(" / ",p.Bonds.Select(b=>b.DiePad)));
        var chaxun=Id(new TextBox{Watermark="搜索焊盘、引脚、信号或 AF"},"Hal2PinSearch");
        var zuoce=new Grid{RowDefinitions=new("Auto,Auto,*"),RowSpacing=5};
        zuoce.Children.Add(Text($"{shuju.PackageName} · {shuju.Positions.Count} 个封装位置"+(shuju.DeclaredIoCount is {} c?$" · 声明 I/O {c}":"")));
        Grid.SetRow(chaxun,1);zuoce.Children.Add(chaxun);Grid.SetRow(liebiao,2);zuoce.Children.Add(liebiao);
        Stm32OfficialPackageView? diagram=null;
        void Show(Stm32Hal2Position p)
        {
            var r=new StackPanel{Spacing=5};
            r.Children.Add(Text("物理焊盘 "+p.Position,true));
            if(p.Bonds.Count==0)r.Children.Add(Text("官方记录中未连接芯片内部焊盘 (NC)。"));
            if(p.Bonds.Count>1)r.Children.Add(Text("同一物理位置对应多个裸片焊盘；未代替用户选择共享模式。"));
            foreach(var bond in p.Bonds){
                var hanpan=shuju.DiePads[bond.DiePad];
                r.Children.Add(Text(hanpan.Name+" · "+(hanpan.IsGpio?"GPIO 输入/输出":Dash(hanpan.PinType)),true));
                r.Children.Add(Text($"类型：{hanpan.Type} · 功能：{Dash(hanpan.Function)} · 电源域：{Dash(hanpan.PowerSource)}"));
                if(bond.HasSharing)r.Children.Add(Text("此焊盘具共享/复用限制，需结合上下文。"));
                foreach(var s in shuju.SignalsForPad(hanpan.Name))r.Children.Add(Text(Stm32ChineseUi.Signal(s.Name)+(s.Alternate is {} fuyongGongneng?$" · AF{fuyongGongneng}":"")+
                    " · "+s.FunctionType+(s.Instance.Length>0?" · "+s.Instance:"")));
            }
            var xuanzeXiangJi=new Expander{Header="查看此脚的全部官方候选资料",Content=r};
            var bianjiqi=new StackPanel{Spacing=6};bianjiqi.Children.Add(Text("引脚 "+PositionText(p),true));
            scyjbjq(bianjiqi,p.Position);bianjiqi.Children.Add(xuanzeXiangJi);host.Content=Scroll(bianjiqi);
            var first=qijian.Pins.FirstOrDefault(x=>x.Position==p.Position);
            if(first is not null)diagram?.UpdatePins(PinMap(),first.Name,first.Position);
        }
        Stm32Hal2Position? lastPosition=null;
        refreshPins=()=>{if(lastPosition!=null)Show(lastPosition);else diagram?.UpdatePins(PinMap(),null,null);};
        diagram=new Stm32OfficialPackageView(qijian,PinMap(),null,p=>{
            var weizhi=shuju.Positions.FirstOrDefault(x=>x.Position==p.Position);if(weizhi is null)return;
            // A diagram click outside the search results restores the visible matching list.
            if(!liebiao.Items.Contains(weizhi))
            {
                lastPosition=weizhi;chaxun.Text="";Filter();
            }
            if(!ReferenceEquals(liebiao.SelectedItem,weizhi))liebiao.SelectedItem=weizhi;
            else{lastPosition=weizhi;Show(weizhi);}
        });
        void Filter(){
            string q=chaxun.Text?.Trim()??"";
            var pipeiXiang=shuju.Positions.Where(p=>PositionText(p).Contains(q,StringComparison.OrdinalIgnoreCase)||p.Bonds.Any(b=>
                shuju.SignalsForPad(b.DiePad).Any(s=>s.Name.Contains(q,StringComparison.OrdinalIgnoreCase)||
                    Stm32ChineseUi.Signal(s.Name).Contains(q,StringComparison.OrdinalIgnoreCase)||(s.Alternate is {} a&&("AF"+a).Contains(q,StringComparison.OrdinalIgnoreCase))))).ToArray();
            var previous=lastPosition;
            liebiao.ItemsSource=pipeiXiang;
            if(previous!=null&&pipeiXiang.Contains(previous))
            {
                liebiao.SelectedItem=previous;
                if(!ReferenceEquals(lastPosition,previous)){lastPosition=previous;Show(previous);}
            }
            else
            {
                lastPosition=null;liebiao.SelectedItem=null;
                diagram?.UpdatePins(PinMap(),null,null);
                host.Content=Text(pipeiXiang.Length==0?"没有符合搜索条件的焊盘。":"选择物理焊盘查看实际候选信号与复用功能。");
            }
        }
        chaxun.TextChanged+=(_,_)=>Filter();liebiao.SelectionChanged+=(_,_)=>{if(liebiao.SelectedItem is Stm32Hal2Position p){lastPosition=p;Show(p);}};
        Filter();
        var zhuti=new Grid{ColumnDefinitions=new("220,*,340"),ColumnSpacing=6};
        zhuti.Children.Add(Card(zuoce));var center=Card(diagram);Grid.SetColumn(center,1);zhuti.Children.Add(center);var xiangqing=Card(host);Grid.SetColumn(xiangqing,2);zhuti.Children.Add(xiangqing);return zhuti;
    }
    private Control BuildPeripherals()
    {
        var shuju=Stm32Hal2Metadata.LoadPeripherals(Required("peripherals"));
        var cut=code is null?null:restrictions?.For(code);
        var removed=cut?.RemovedPeripherals.ToHashSet(StringComparer.OrdinalIgnoreCase)??new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        bool Removed(Stm32Hal2Peripheral p)=>removed.Contains(p.Name)||removed.Contains(p.Id);
        var chaxun=Id(new TextBox{Watermark="搜索外设实例 / 类型 / 协议"},"Hal2PeripheralSearch");
        var liebiao=Id(new ListBox{ItemTemplate=new FuncDataTemplate<Stm32Hal2Peripheral>((p,_)=>Text(p is null?"":p.Name+" · "+p.Type+(Removed(p)?" · 该型号不提供":"")))},"Hal2PeripheralList");
        var host=Id(new ContentControl{Content=Text("选择外设实例查看裸片级官方静态描述。")},"Hal2PeripheralReadback");
        var side=new Grid{RowDefinitions=new("Auto,Auto,*"),RowSpacing=5};
        side.Children.Add(Text($"官方裸片外设描述：{shuju.Peripherals.Count} 个条目",true));Grid.SetRow(chaxun,1);side.Children.Add(chaxun);
        Grid.SetRow(liebiao,2);side.Children.Add(liebiao);
        bool Contains(string text,string q)=>text.Contains(q,StringComparison.OrdinalIgnoreCase);
        void Filter()
        {
            var q=chaxun.Text?.Trim()??"";
            var previous=liebiao.SelectedItem;
            var matches=shuju.Peripherals.Where(p=>Contains(p.Name,q)||Contains(p.Type,q)||p.Protocols.Any(r=>Contains(r.Type,q))).ToArray();
            liebiao.ItemsSource=matches;
            if(previous is Stm32Hal2Peripheral selected&&matches.Contains(selected))liebiao.SelectedItem=selected;
            else{liebiao.SelectedItem=null;host.Content=Text(matches.Length==0?"没有符合搜索条件的外设。":"选择外设实例查看裸片级官方静态描述。");}
        }
        chaxun.TextChanged+=(_,_)=>Filter();Filter();
        liebiao.SelectionChanged+=(_,_)=>{
            if(liebiao.SelectedItem is not Stm32Hal2Peripheral p)return;
            var r=new StackPanel{Spacing=5};r.Children.Add(Text(p.Name+" · "+p.Type,true));
            r.Children.Add(Text($"实体 {p.EntityType} · 版本 {Dash(p.Version)} · ID {p.Id}"));
            r.Children.Add(Text(Removed(p)?"该型号不提供此外设。以下裸片资料仅供对照。":"以下为裸片资料，不代表已启用的模式。实际支持情况取决于完整型号和配置。"));
            foreach(var pr in p.Protocols){r.Children.Add(Text("协议："+pr.Type+" "+pr.Version,true));
                foreach(var moshi in pr.Modes)r.Children.Add(Text(Stm32ChineseUi.WithToken(Stm32ChineseUi.Mode(moshi),moshi)));
                foreach(var xinhao in pr.Signals)r.Children.Add(Text("信号 "+xinhao.Signal+" · "+xinhao.Role));}
            if(p.PinSignals.Count>0){r.Children.Add(Text("外设级候选引脚信号",true));foreach(var s in p.PinSignals)r.Children.Add(Text(s.Signal+" · "+s.Role));}
            if(p.Connections.Count>0){r.Children.Add(Text("资源连接（只读）",true));foreach(var c in p.Connections)
                r.Children.Add(Text($"{c.Kind} · {c.Id} · {c.IpSignal} · {c.Source} → {string.Join(", ",c.Destinations)}"));}
            var yuanshiZhi=new Expander{Header="官方完整原始外设描述",Content=new TextBox{Text=p.Raw.GetRawText(),AcceptsReturn=true,IsReadOnly=true,TextWrapping=TextWrapping.Wrap,MaxHeight=260}};
            r.Children.Add(yuanshiZhi);host.Content=Scroll(r);
        };
        var zhuti=new Grid{ColumnDefinitions=new("300,*"),ColumnSpacing=6};zhuti.Children.Add(Card(side));var youce=Card(host);Grid.SetColumn(youce,1);zhuti.Children.Add(youce);return zhuti;
    }
    private Control BuildClock()
    {
        var shizhong=Stm32Hal2Clock.Load(Required("clock"));
        var mianban=new Grid{RowDefinitions=new("Auto,*"),RowSpacing=5};
        mianban.Children.Add(Text($"{shizhong.Nodes.Count} 个原始节点 · {shizhong.Edges.Count} 条拓扑关系 · {shizhong.Diagnostics.Count} 条诊断。默认值为描述符名义读回，不是已配置或实测频率；不提供编辑。图中包含共用描述的节点，实际可用外设取决于具体型号和启用条件。"));
        var moshiJi=new TabControl();moshiJi.Items.Add(new TabItem{Header="拓扑图（只读）"});moshiJi.Items.Add(new TabItem{Header="节点和诊断",Content=ClockList(shizhong)});
        ((TabItem)moshiJi.Items[0]!).Content=ClockGraph(shizhong);
        moshiJi.SelectedIndex=0;Grid.SetRow(moshiJi,1);mianban.Children.Add(moshiJi);return mianban;
    }
    private static string NodeText(Stm32Hal2ClockNode n)
    {
        string zhi=n.Kind is "multiplier" or "divider" or "fractionalValue" or "multiplexor"?
            (n.RawDefault.Length>0?"默认 "+n.RawDefault:"默认未知"):
            n.ComputedHz.HasValue?Freq(n.ComputedHz):n.DeclaredHz.HasValue?"声明 "+Freq(n.DeclaredHz):
            n.RawDefault.Length>0?"默认 "+n.RawDefault:"未知";
        if(n.MatchesDeclaredFrequency==false)zhi+=" / 声明 "+Freq(n.DeclaredHz);
        return zhi;
    }
    private static string msjd(Stm32Hal2ClockNode n)=>Stm32Hal2ClockUiText.Describe(n);
    private static Control ClockList(Stm32Hal2ClockSnapshot clock)
    {
        var q=Id(new TextBox{Watermark="搜索时钟节点 ID / 标签"},"Hal2ClockSearch");
        var liebiao=Id(new ListBox{ItemTemplate=new FuncDataTemplate<Stm32Hal2ClockNode>((n,_)=>Text(n is null?"":n.Id+" · "+NodeText(n)))},"Hal2ClockNodes");
        var youce=new ContentControl{Content=Text("选择节点读取默认值、声明值、计算值及约束。")};
        void Filter(){string s=q.Text??"";liebiao.ItemsSource=clock.Nodes.Where(n=>n.Id.Contains(s,StringComparison.OrdinalIgnoreCase)||n.Label.Contains(s,StringComparison.OrdinalIgnoreCase)).ToArray();}
        q.TextChanged+=(_,_)=>Filter();Filter();
        liebiao.SelectionChanged+=(_,_)=>{if(liebiao.SelectedItem is Stm32Hal2ClockNode n){var r=new StackPanel{Spacing=6,Children={Text(msjd(n))}};
            foreach(var d in clock.Diagnostics.Where(d=>d.NodeId==n.Id))r.Children.Add(Text(Stm32Hal2ClockUiText.Diagnostic(d)));youce.Content=Scroll(r);}};
        var zuoce=new Grid{RowDefinitions=new("Auto,*"),RowSpacing=4};zuoce.Children.Add(q);Grid.SetRow(liebiao,1);zuoce.Children.Add(liebiao);
        var zhuti=new Grid{ColumnDefinitions=new("*,*"),ColumnSpacing=6};zhuti.Children.Add(Card(zuoce));var card=Card(youce);Grid.SetColumn(card,1);zhuti.Children.Add(card);return zhuti;
    }
    private static Control ClockGraph(Stm32Hal2ClockSnapshot clock)
    {
        var jiedianJi=clock.Nodes.Where(n=>!n.IsDecoration&&double.IsFinite(n.X)&&double.IsFinite(n.Y)&&Math.Abs(n.X)<20000&&Math.Abs(n.Y)<20000).ToArray();
        if(jiedianJi.Length==0)return Text("该描述无可绘制的节点坐标；请使用节点列表。");
        double minX=jiedianJi.Min(n=>n.X),minY=jiedianJi.Min(n=>n.Y);
        var boxes=jiedianJi.ToDictionary(n=>n.Id,n=>new Rect(n.X-minX+12,n.Y-minY+12,Math.Clamp(n.Width,90,260),Math.Clamp(n.Height,47,96)));
        var huabu=new Canvas{Width=boxes.Values.Max(b=>b.Right)+12,Height=boxes.Values.Max(b=>b.Bottom)+12,Background=Ui.Subtle};
        foreach(var edge in clock.Edges)
        {
            if(!boxes.TryGetValue(edge.From,out var a)||!boxes.TryGetValue(edge.To,out var b))continue;
            huabu.Children.Add(new Line{StartPoint=new Point(a.Right,a.Center.Y),EndPoint=new Point(b.Left,b.Center.Y),
                Stroke=edge.DefaultSelected==true?Ui.Accent:Ui.Edge,StrokeThickness=edge.DefaultSelected==true?2:1,IsHitTestVisible=false});
        }
        var xiangqing=Id(Text("点击节点查看源描述、候选值、名义频率及诊断。"),"Hal2ClockDetail");
        foreach(var n in jiedianJi)
        {
            var juxing=boxes[n.Id];
            var cell=Id(new Button{Width=juxing.Width,Height=juxing.Height,Padding=new Thickness(2),Background=Ui.Panel,
                BorderBrush=n.MatchesDeclaredFrequency==false?Ui.BrandYellow:Ui.Edge,BorderThickness=new Thickness(1),
                Content=new StackPanel{Children={new TextBlock{Text=n.Label.Length==0?n.Id:n.Label,FontSize=11,TextTrimming=TextTrimming.CharacterEllipsis},new TextBlock{Text=NodeText(n),FontSize=10,TextWrapping=TextWrapping.Wrap}}}},"Hal2ClockNode-"+n.Id);
            ToolTip.SetTip(cell,msjd(n));cell.Click+=(_,_)=>xiangqing.Text=msjd(n)+"\n"+string.Join("\n",clock.Diagnostics.Where(d=>d.NodeId==n.Id).Select(Stm32Hal2ClockUiText.Diagnostic));
            Canvas.SetLeft(cell,juxing.X);Canvas.SetTop(cell,juxing.Y);huabu.Children.Add(cell);
        }
        var zhuti=new Grid{RowDefinitions=new("Auto,*,125"),RowSpacing=4};
        zhuti.Children.Add(Text("节点位置来自官方坐标；连线按实际拓扑直连，蓝线标记已知描述符默认源。"));
        var shitu=new ScrollViewer{Content=huabu,HorizontalScrollBarVisibility=Avalonia.Controls.Primitives.ScrollBarVisibility.Auto,VerticalScrollBarVisibility=Avalonia.Controls.Primitives.ScrollBarVisibility.Auto};
        Grid.SetRow(shitu,1);zhuti.Children.Add(shitu);var inspector=Card(Scroll(xiangqing));Grid.SetRow(inspector,2);zhuti.Children.Add(inspector);return zhuti;
    }
    private Control BuildAuxiliary()
    {
        var xuanzeXiang=Id(new ComboBox{ItemsSource=new[]{"DMA","NVIC","EXTI"},SelectedIndex=0},"Hal2AuxKind");
        var chaxun=Id(new TextBox{Watermark="搜索资源名称、信号、IRQ注释或连接"},"Hal2AuxSearch");
        var liebiao=Id(new ListBox{ItemTemplate=new FuncDataTemplate<string>((str,_)=>Text(str??""))},"Hal2AuxReadback");
        string[] hangJi=[];
        string Bool(bool? b)=>b.HasValue?(b.Value?"是":"否"):"未记录";
        void Filter(){string q=chaxun.Text??"";liebiao.ItemsSource=hangJi.Where(r=>r.Contains(q,StringComparison.OrdinalIgnoreCase)).ToArray();}
        void Load(){try{
            string leibie=xuanzeXiang.SelectedItem?.ToString()??"DMA";using var wendang=catalog.ReadDescriptor(entry,leibie);
            if(leibie=="DMA"){var zhijieCunchuqiFangwen=Stm32Hal2Metadata.ReadDma(wendang.RootElement);
                hangJi=zhijieCunchuqiFangwen.Instances.Select(i=>i.Name+" · 通道："+string.Join(", ",i.Channels.Select(c=>c.Name)))
                    .Concat(zhijieCunchuqiFangwen.Links.Select(x=>$"{x.DmaInstance} · {x.Event} ← {x.SourceInstance} / {x.SignalId} · {x.Type}")).ToArray();}
            else if(leibie=="NVIC"){var nvic=Stm32Hal2Metadata.ReadNvic(wendang.RootElement);
                hangJi=nvic.Instances.SelectMany(i=>i.Interrupts.Select(x=>$"{i.Instance} ({i.CpuInstance}) · {x.Name} · {x.Description} · Secure {Bool(x.Secure)} / NonSecure {Bool(x.NonSecure)} · 优先级位数 {i.PriorityBits}"+(x.DocumentedIrqNumber is {} n?$" · IRQ编号（官方注释）{n}":""))).ToArray();}
            else{var exti=Stm32Hal2Metadata.ReadExti(wendang.RootElement);
                hangJi=exti.Lines.Select(x=>$"{x.LineId} · 对应 NVIC {Dash(x.ConnectedNvic)} · 描述可配置 {Bool(x.Configurable)}\n"+string.Join(" / ",x.Sources.Select(s=>$"{s.Instance} {s.Pin} {s.Source}"))).ToArray();}
            }
            catch(Exception yichang){hangJi=["描述不可用："+yichang.Message];}Filter();}
        chaxun.TextChanged+=(_,_)=>Filter();xuanzeXiang.SelectionChanged+=(_,_)=>Load();Load();
        var mianban=new Grid{RowDefinitions=new("Auto,Auto,Auto,*"),RowSpacing=5};
        mianban.Children.Add(Text("官方 DMA/NVIC/EXTI 静态描述：不推断请求号、映射、共享、安全域或中断是否可启用，不进入 HAL1 编辑器。"));
        Grid.SetRow(xuanzeXiang,1);mianban.Children.Add(xuanzeXiang);Grid.SetRow(chaxun,2);mianban.Children.Add(chaxun);Grid.SetRow(liebiao,3);mianban.Children.Add(liebiao);return mianban;
    }
    private Control BuildSource()
    {
        var p=new StackPanel{Spacing=8};p.Children.Add(Text("官方来源与执行上下文",true));
        p.Children.Add(Text(entry.ReferenceName+" · "+entry.PackName+" "+entry.PackVersion));
        p.Children.Add(Text("可选完整型号："+string.Join(" / ",entry.OrderCodes)));
        p.Children.Add(Text("上下文（只读，不自动选择 TrustZone）",true));
        foreach(var e in entry.ExecutionEngines)p.Children.Add(Text($"{e.Name} · TrustZone {Dash(e.TrustZone)} · Security {Dash(e.Security)}"+(e.IsDefault?" · 默认声明":"")));
        p.Children.Add(Text("描述符匹配结果",true));
        foreach(var d in entry.Descriptors.Values.OrderBy(d=>d.Kind))
            p.Children.Add(Text($"{d.Kind} · {(d.Available?"已匹配":"不可用")} · {d.RelativePath} · schema {d.ActualSchemaVersion} · 版本 {d.ActualVersion}"+(d.Diagnostic is {} shuoming?" · "+shuoming:"")));
        p.Children.Add(Text("引脚分配遵循 HAL2 的封装、复用和具体型号限制，与其他 STM32 工程一样保存在 .stmx 文件。仅显示时钟和外设的官方描述，不等于支持全部硬件配置、信号电气属性或模式。"));
        return Scroll(Card(p));
    }
}

