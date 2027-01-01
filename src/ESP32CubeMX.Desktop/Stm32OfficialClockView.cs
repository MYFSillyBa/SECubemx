using System.Globalization;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Shapes;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using Avalonia.VisualTree;
using ESP32CubeMX.Core;

namespace ESP32CubeMX.Desktop;

/// <summary>Paint installed CubeMX artwork in its native pixel coordinate system; place live editors over it.</summary>
internal sealed class Stm32OfficialClockView : UserControl
{
    // CubeMX ZoomPanel uses artwork zoom 0.75 at its native XML control layout; base and overlays use the same transform.
    private const double BaseArtScale = 0.75;
    private static readonly IBrush SourceFill = Brush.Parse("#39A9DC"), Ink = Brush.Parse("#233749"), Edge = Brush.Parse("#6C7780");
    private static readonly Geometry ClockPinInput=StreamGeometry.Parse("M1,1 H7 V7 H1 Z M7,4 H32 M19,1 L23,4 L19,7");
    private static readonly Geometry ClockPinOutput=StreamGeometry.Parse("M1,1 H7 V7 H1 Z M7,4 H32 M23,1 L19,4 L23,7");
    private readonly Stm32OfficialClockGraph graph;
    private readonly Dictionary<string, Stm32OfficialParameter> parameters;
    private readonly IReadOnlyList<Stm32OfficialParameter> parameterDefinitions;
    private readonly bool confirmedSnapshot;
    private readonly IReadOnlyDictionary<string,decimal?>? nativeReadbacks;
    private readonly IReadOnlyDictionary<string,decimal>? importedDerived;
    private bool Unresolved(Stm32OfficialClockNode n)=>nativeReadbacks!=null&&(!nativeReadbacks.TryGetValue(n.Id,out var v)||v==null);
    private readonly IReadOnlyDictionary<string,string> values;
    private readonly HashSet<string> rccModes;
    private readonly string model;
    private bool FourPixelVariant=>new[]{"STM32F427","STM32F429","STM32F437","STM32F439"}.Any(prefix=>model.StartsWith(prefix,StringComparison.OrdinalIgnoreCase));
    private readonly Action<Stm32OfficialAction,string?> commit;
    private readonly Action<Stm32OfficialClockNode,string,double,string?> resolve;
    private readonly Action<string> status;
    private readonly Dictionary<string, Bitmap> bitmaps = new(StringComparer.OrdinalIgnoreCase);
    private readonly Canvas canvas = new() { Background = Brushes.White, ClipToBounds = true };
    private readonly ScrollViewer viewport;
    private bool released;
    private readonly List<Control> editControls=[];
    private void gzkbj(Control field){if(!editControls.Contains(field))editControls.Add(field);}
    public void SetEditingEnabled(bool enabled)
    {
        foreach(var kongjian in editControls)kongjian.IsEnabled=enabled;
    }

    public Stm32OfficialClockView(Stm32OfficialClockGraph graph, IEnumerable<Stm32OfficialParameter> parameters,
        IReadOnlyDictionary<string,string> values, Action<Stm32OfficialAction,string?> commit, Action<Stm32OfficialClockNode,string,double,string?> resolve, Action<string> status,
        Vector offset, Action<Vector> offsetChanged, IEnumerable<string> modes, string model, bool readOnly=false,string? restoreFocusId=null,bool confirmedSnapshot=false,IReadOnlyDictionary<string,decimal?>? nativeReadbacks=null,IReadOnlyDictionary<string,decimal>? importedDerived=null)
    {
        this.graph = graph; this.values = values; this.commit = commit; this.resolve=resolve; this.status = status;
        rccModes=modes.ToHashSet(StringComparer.OrdinalIgnoreCase);this.model=model;
        this.confirmedSnapshot=confirmedSnapshot;this.nativeReadbacks=nativeReadbacks;this.importedDerived=importedDerived;
        parameterDefinitions=parameters.ToArray();
        this.parameters = parameterDefinitions.GroupBy(p=>p.Name,StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g=>g.Key,g=>g.FirstOrDefault(p=>p.Conditions.Count>0&&p.Conditions.All(ConfirmedCondition))??g.FirstOrDefault(p=>p.Conditions.Count==0)??g.First(),StringComparer.OrdinalIgnoreCase);
        viewport = new ScrollViewer { Content = canvas, Background = Brushes.White,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Auto, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        AutomationProperties.SetAutomationId(viewport,"stm32-clock-scroll");
        // Disable all child edit controls in a scoped IOC preview, but not its scroll viewer.
        canvas.IsEnabled=!readOnly;
        Content = viewport;
        Build();
        bool restored = false;
        AttachedToVisualTree += (_,_) =>
        {
            if(released) { released=false; Build(); }
            Dispatcher.UIThread.Post(() =>
            {
                if(released)return;
                viewport.Offset=offset;
                if(!readOnly&&restoreFocusId is not null)
                {
                    var mubiao=canvas.GetVisualDescendants().OfType<Control>()
                        .FirstOrDefault(c=>AutomationProperties.GetAutomationId(c)==restoreFocusId);
                    if(mubiao is {IsEffectivelyEnabled:true,Focusable:true})
                    {
                        mubiao.Focus();
                        // Focus restoration must not pan the chart to a different position.
                        viewport.Offset=offset;
                    }
                    restoreFocusId=null;
                }
                restored=true;
            }, DispatcherPriority.Loaded);
        };
        viewport.ScrollChanged += (_,_) => { if(restored && !released) offsetChanged(viewport.Offset); };
        DetachedFromVisualTree += (_,_) =>
        {
            restored=false; released=true;
            canvas.Children.Clear();
            editControls.Clear();
            foreach(var image in bitmaps.Values) image.Dispose();
            bitmaps.Clear();
        };
    }

    private void Build()
    {
        editControls.Clear();
        double kuandu=0,gaodu=0;
        void Place(Control c,double x,double y,double w,double h)
        {
            Canvas.SetLeft(c,x); Canvas.SetTop(c,y);
            c.Width=w; c.Height=h; canvas.Children.Add(c);
            kuandu=Math.Max(kuandu,x+w); gaodu=Math.Max(gaodu,y+h);
        }
        bool Artwork(string? path,int x,int y,string id)
        {
            if(string.IsNullOrWhiteSpace(path)||!File.Exists(path))return false;
            try
            {
                if(!bitmaps.TryGetValue(path,out var bitmap))
                {
                    using var shujuliu=File.OpenRead(path);
                    bitmap=new Bitmap(shujuliu); bitmaps[path]=bitmap;
                }
                var image=new Image {Source=bitmap,Stretch=Stretch.Fill,IsHitTestVisible=false};
                AutomationProperties.SetAutomationId(image,id);
                RenderOptions.SetBitmapInterpolationMode(image,BitmapInterpolationMode.LowQuality);
                Place(image,x*BaseArtScale,y*BaseArtScale,bitmap.PixelSize.Width*BaseArtScale,bitmap.PixelSize.Height*BaseArtScale); return true;
            }
            catch(Exception yichang) when(yichang is IOException or UnauthorizedAccessException or ArgumentException or InvalidOperationException or NotSupportedException)
            { return false; }
        }
        bool hasBase=Artwork(graph.BackgroundImagePath,0,0,"stm32-clock-artwork");
        foreach(var layer in graph.Backgrounds??[])
            Artwork(layer.ImagePath,layer.X,layer.Y,"stm32-clock-layer-"+layer.Name);
        // The base and the optional opaque masks already contain the exact routes. A generic
        // orthogonal connector would double-draw or add non-existent connections.
        void Caption(string value,double x,double y,double w,double h,IBrush color,bool bold=false)
        {
            if(string.IsNullOrWhiteSpace(value))return;
            TextBlock Line(string line)=>new() {Text=line,FontSize=9,FontFamily=new("Arial, Microsoft YaHei UI"),
                FontWeight=bold?FontWeight.Bold:FontWeight.Normal,Foreground=color,VerticalAlignment=VerticalAlignment.Center,
                IsHitTestVisible=false,TextWrapping=TextWrapping.NoWrap};
            var duohangWenben=value.Split('\n');
            if(duohangWenben.Length>1)
            {
                // Separate controls keep Avalonia's no-wrap paragraph formatter from
                // dropping text after the line break in ST's two-line AHB bus label.
                var zhan=new StackPanel {VerticalAlignment=VerticalAlignment.Center,Spacing=0,IsHitTestVisible=false};
                foreach(var hangWenben in duohangWenben)zhan.Children.Add(Line(hangWenben));
                Place(new Border{Child=zhan,IsHitTestVisible=false},x,y-2,w,Math.Max(h,duohangWenben.Length*12));
            }
            else Place(new Border{Child=Line(value),IsHitTestVisible=false},x,y,w,h);
        }
        // Draw the small physical clock-pin marker at the artwork's 33 x 9 logical size.
        // The chevron points towards the oscillator for an input and away for an output.
        void PinMarker(bool input,string id,double x,double y)
        {
            var yinjiao=new Avalonia.Controls.Shapes.Path
            {
                Data=input?ClockPinInput:ClockPinOutput,Stroke=Edge,StrokeThickness=1,
                Fill=null,Stretch=Stretch.None,IsHitTestVisible=false
            };
            AutomationProperties.SetAutomationId(yinjiao,id);
            Place(yinjiao,x,y,33,9);
        }
        foreach(var jiedian in graph.Nodes)
        {
            var rect=NodeRect(jiedian);
            var c=jiedian.Kind.Equals("multiplexor",StringComparison.OrdinalIgnoreCase)?BuildMux(jiedian,rect):gjzd(jiedian);
            Place(c,rect.X,rect.Y,rect.Width,rect.Height);
            if(jiedian.Kind.Equals("variedsource",StringComparison.OrdinalIgnoreCase))
            {
                var (mingcheng,p,_)=Binding(jiedian);if(p is null)continue;
                var jian=p.Label.Split(' ',StringSplitOptions.RemoveEmptyEntries).FirstOrDefault()??"";
                bool inside=InternalSource(jiedian);
                bool jingzhen=mingcheng.Equals("HSE_VALUE",StringComparison.OrdinalIgnoreCase)||mingcheng.Equals("LSE_VALUE",StringComparison.OrdinalIgnoreCase);
                string caption=inside?jian:jingzhen?"Input frequency":p.Label;
                Caption(caption,rect.X,rect.Y-19,115,25,Ink);
                string danwei=p.Unit,range=danwei;
                if(Number(p.Minimum,out var low)&&Number(p.Maximum,out var high)&&high>low)
                    range=Format(low/Scale(p))+"–"+Format(high/Scale(p))+" "+danwei;
                Caption(range,rect.X+2,rect.Y+25,95,20,SourceFill);
                var zhuangtaiJian=jian+"State";var zhuangtai=Raw(zhuangtaiJian)??czcs(zhuangtaiJian)?.DefaultValue;
                if(!inside&&zhuangtai is not null)
                {
                    var mingchengBiaoqian=new TextBlock {Text=jian,FontSize=12,Foreground=Ink,HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Center};
                    var stateBox=new Border {Child=mingchengBiaoqian,BorderThickness=new Thickness(1),BorderBrush=Edge,
                        Background=zhuangtai.EndsWith("_OFF",StringComparison.OrdinalIgnoreCase)?Brush.Parse("#E5E6E8"):Brushes.White};
                    AutomationProperties.SetAutomationId(stateBox,Id(jiedian)+"-source"); ToolTip.SetTip(stateBox,zhuangtai);
                    Place(stateBox,rect.X+95,rect.Y,50,25);
                    if(zhuangtai.EndsWith("_ON",StringComparison.OrdinalIgnoreCase)||zhuangtai.Contains("BYPASS",StringComparison.OrdinalIgnoreCase))
                    {
                        PinMarker(true,Id(jiedian)+"-xtal-input-pin",rect.X+55,rect.Y+1);
                        if(zhuangtai.EndsWith("_ON",StringComparison.OrdinalIgnoreCase)) PinMarker(false,Id(jiedian)+"-xtal-output-pin",rect.X+55,rect.Y+15);
                    }
                }
            }
        }
        foreach(var biaoqian in graph.Labels??[])
        {
            if(string.IsNullOrWhiteSpace(biaoqian.Text))continue;
            var labelInk=!sfky(biaoqian.Enable)?Edge:biaoqian.Kind.Contains("constraint",StringComparison.OrdinalIgnoreCase)?SourceFill:Ink;
            string caption=biaoqian.Text.Replace("AHB bus, core, memory and DMA (MHz)","AHB bus, core,\nmemory and DMA (MHz)",StringComparison.Ordinal);
            // The STM32H723 PLL captions and F407 PLLI2S captions are anchored too
            // close to the bottom border when the vendor's pixel layout is rendered at
            // 0.75 scale. Re-anchor only these confirmed labels at their own box, rather
            // than shifting unrelated mux/arrow labels with a global offset.
            string? suoyouzheBiaoshi=null;
            if(model.StartsWith("STM32H723",StringComparison.OrdinalIgnoreCase)||model.StartsWith("STM32H733",StringComparison.OrdinalIgnoreCase))
                if(System.Text.RegularExpressions.Regex.IsMatch(caption,@"^DIV[NPQR][123]$"))suoyouzheBiaoshi=caption;
            if((FourPixelVariant||model.StartsWith("STM32F407",StringComparison.OrdinalIgnoreCase)||model.StartsWith("STM32F405",StringComparison.OrdinalIgnoreCase))&&biaoqian.Id is "PLLI2SNLabel" or "PLLI2SRLabel")suoyouzheBiaoshi=biaoqian.Id[..^5];
            if(suoyouzheBiaoshi is not null&&graph.Nodes.FirstOrDefault(n=>n.Id.Equals(suoyouzheBiaoshi,StringComparison.OrdinalIgnoreCase)) is {} suoyouzhe)
            {
                var rect=NodeRect(suoyouzhe);
                var biaoti=new TextBlock{Text=caption,FontSize=9,FontFamily=new("Arial, Microsoft YaHei UI"),Foreground=labelInk,
                    HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Center,IsHitTestVisible=false};
                double biaoqianKuandu=Math.Max(rect.Width,caption.Length*5.4+4);
                Place(new Border{Child=biaoti,IsHitTestVisible=false},rect.Center.X-biaoqianKuandu/2,rect.Bottom+1,biaoqianKuandu,12);
            }
            else Caption(caption,biaoqian.X-188,biaoqian.Y-(FourPixelVariant?144:140),Math.Max(45,caption.Length*6.0+4),20,labelInk,
                biaoqian.Kind.Contains("muxLabel",StringComparison.OrdinalIgnoreCase)||biaoqian.Kind.Contains("SpecialInfo",StringComparison.OrdinalIgnoreCase));
        }
        foreach(var anniu in graph.Buttons??[])
        {
            var canshu=czcs(anniu.Parameter);
            var dangqianZhi=Raw(anniu.Parameter)??canshu?.DefaultValue;
            var check=new CheckBox {Content=anniu.Text,FontSize=11,Padding=new Thickness(0),MinHeight=0,MinWidth=0,IsChecked=Truth(dangqianZhi)};
            AutomationProperties.SetAutomationId(check,"stm32-clock-check-"+anniu.Id);
            var yes=canshu?.Choices.FirstOrDefault(c=>Truth(c.Value))?.Value;
            var no=canshu?.Choices.FirstOrDefault(c=>IsFalse(c.Value))?.Value;
            bool boolean=Truth(dangqianZhi)||IsFalse(dangqianZhi)||canshu?.Type.Equals("boolean",StringComparison.OrdinalIgnoreCase)==true;
            bool securityLock=graph.Nodes.Any(n=>n.LockParameter.Split(',',StringSplitOptions.TrimEntries|StringSplitOptions.RemoveEmptyEntries)
                .Contains(anniu.Parameter,StringComparer.OrdinalIgnoreCase));
            check.IsEnabled=!securityLock&&canshu is not null&&(boolean||(yes is not null&&no is not null));
            if(securityLock)ToolTip.SetTip(check,"原厂安全锁字段不通过普通时钟配置修改。");
            check.Click += (_,_)=> { if(canshu is not null){var edited=check.IsChecked;check.IsChecked=Truth(dangqianZhi);Apply(canshu.Name,edited==true?(yes??"true"):(no??"false"),"stm32-clock-check-"+anniu.Id);} };
            if(check.IsEnabled)gzkbj(check);
            Place(check,anniu.X-190,anniu.Y-137,Math.Max(80,anniu.Text.Length*7+24),21);
        }
        if(!hasBase)
        {
            var xinxi=new TextBlock {Text=graph.MissingReason??"未找到本机该型号的官方底图。下方仅显示 XML 控件，不补画推测连线。",Foreground=Ui.Muted};
            Place(xinxi,4,Math.Max(4,gaodu+8),600,22);
        }
        canvas.Width=Math.Max(1,kuandu); canvas.Height=Math.Max(1,gaodu);
    }

    private static bool Truth(string? value)=>value is not null && (value=="1"||value.Equals("true",StringComparison.OrdinalIgnoreCase)||value.Equals("ENABLE",StringComparison.OrdinalIgnoreCase));
    private static bool IsFalse(string? value)=>value is not null && (value=="0"||value.Equals("false",StringComparison.OrdinalIgnoreCase)||value.Equals("DISABLE",StringComparison.OrdinalIgnoreCase));
    private void Apply(string parameter,string value,string? focusId)=>commit(new(Stm32OfficialActionKind.IpParameter,"RCC",parameter,value),focusId);
    private string? Raw(string key)=>Stm32ClockReadback.Raw(values,key);
    private Stm32OfficialParameter? czcs(string name)=>parameters.TryGetValue(name,out var p)?p:null;
    private (string Name,Stm32OfficialParameter? Parameter,string? Raw) Binding(Stm32OfficialClockNode node)
    {
        // Some MP2 graphs reference a true composite of multiple RCC parameters rather than one
        // numeric numerator. Without a verified raw binding, do not display a guessed quotient
        // or write one half of that expression as if it were the complete editor.
        var names=node.Parameter.Split(',',StringSplitOptions.RemoveEmptyEntries|StringSplitOptions.TrimEntries)
            .Where(SingleRawReference).Select(n=>n.Split('/')[0].Trim()).ToArray();
        foreach(var n in names) if(czcs(n) is {} known && Raw(n) is {} raw)return(n,known,raw);
        foreach(var n in names) if(Raw(n) is {} raw)return(n,null,raw);
        bool derived=node.Kind.Equals("output",StringComparison.OrdinalIgnoreCase)||
            node.Kind.Equals("activeoutput",StringComparison.OrdinalIgnoreCase);
        foreach(var n in names) if(czcs(n) is {} known)
            return(n,known,derived?null:known.DefaultValue);
        return(names.FirstOrDefault()??"",null,null);
    }
    private static bool SingleRawReference(string value)
    {
        var zuchengBufen=value.Split('/');
        return zuchengBufen.Length==1||zuchengBufen.Length==2&&Number(zuchengBufen[1],out var fenmu)&&fenmu>0;
    }
    private static double Scale(Stm32OfficialParameter? p)
    {
        if(p is null)return 1;
        string expression=(p.Display??"").Replace(" ","",StringComparison.Ordinal);
        if(expression.StartsWith("value/",StringComparison.OrdinalIgnoreCase)&&
           double.TryParse(expression[6..],NumberStyles.Float,CultureInfo.InvariantCulture,out var chushu)&&chushu>0)return chushu;
        return 1;
    }
    private bool ConfirmedCondition(string expression)
    {
        // Prefer an active official profile variant only when the IOC establishes
        // its condition. Device capability by itself never means an oscillator is on.
        var jian=expression.Trim().Trim('(',')');
        string? jingquePipei=Raw(jian);
        if(jingquePipei is not null)return Truth(jingquePipei);
        foreach(var zhendangqi in new[]{"HSE","LSE"})
        {
            var zhuangtai=Raw(zhendangqi+"State");
            if(zhuangtai is null)continue;
            if(jian.Equals(zhendangqi+"Bypass",StringComparison.OrdinalIgnoreCase))return zhuangtai.Contains("BYPASS",StringComparison.OrdinalIgnoreCase);
            if(jian.Equals(zhendangqi+"Oscillator",StringComparison.OrdinalIgnoreCase))return zhuangtai.Equals("RCC_"+zhendangqi+"_ON",StringComparison.OrdinalIgnoreCase);
        }
        return false;
    }
    private bool sfky(string enable)
    {
        var mingchengJi=enable.Split(',',StringSplitOptions.TrimEntries|StringSplitOptions.RemoveEmptyEntries);
        return mingchengJi.Length==0||mingchengJi.Any(n=>!IsFalse(Raw(n)??czcs(n)?.DefaultValue));
    }
    private static bool Number(string? text,out double value)=>double.TryParse(text,NumberStyles.Float,CultureInfo.InvariantCulture,out value)&&double.IsFinite(value);
    private static string Format(double v)=>v.ToString("0.#########",CultureInfo.InvariantCulture);
    private static string CurrentText(Stm32OfficialParameter? p,string? raw)
    {
        if(string.IsNullOrWhiteSpace(raw))return "—";
        var xuanzeXiang=p?.Choices.FirstOrDefault(c=>string.Equals(c.Value,raw,StringComparison.OrdinalIgnoreCase));
        if(xuanzeXiang is not null&&!string.IsNullOrWhiteSpace(xuanzeXiang.Label))return xuanzeXiang.Label;
        return Number(raw,out var n)?Format(n/Scale(p)):raw;
    }
    private static string Id(Stm32OfficialClockNode n)=>"stm32-clock-"+n.Id;

    private Control gjzd(Stm32OfficialClockNode node)
    {
        var (mingcheng,p,yuanshiZhi)=Binding(node);
        string leibie=node.Kind.ToLowerInvariant(), displayed=CurrentText(p,yuanshiZhi);
        bool keyongXiang=sfky(node.Enable);
        bool suodingXiang=Stm32ClockReadback.IsEditLocked(node,values,parameterDefinitions,confirmedSnapshot,out var lockReason)||
            (leibie=="activeoutput"&&Stm32ClockReadback.IsTargetLocked(graph,node,values,parameterDefinitions,confirmedSnapshot,out lockReason));
        var unresolved=Unresolved(node);
        if(unresolved){
            suodingXiang=true;lockReason="本地尚未独立算出此节点，当前只读。"+(yuanshiZhi==null?"":" 导入文件保存值："+yuanshiZhi+"（未重新计算）");
            displayed="—";keyongXiang=false;
        }
        // Missing exported fields from a verified topology can be shown as explicitly
        // local readbacks. Do not insert them into values or turn a local readback
        // into an editable vendor field.
        bool derivedLocally=false;
        if(yuanshiZhi is null&&!unresolved&&importedDerived?.TryGetValue(node.Id,out var computed)==true)
        {
            derivedLocally=true;displayed=Format((double)computed/Scale(p));
            suodingXiang=true;lockReason="本地推导（非所导入 IOC 的原始字段）；只读显示，不写入原文件。";
        }
        bool editable=!suodingXiang&&!Stm32ClockReadback.HasUnverifiedCompositeWrite(node,mingcheng)&&keyongXiang&&p is not null&&leibie!="fixedsource"&&leibie!="output"&&!(Number(p.Minimum,out var mn)&&Number(p.Maximum,out var mx)&&mn==mx);
        bool shuziXingshi=p is not null && (p.Type.Contains("int",StringComparison.OrdinalIgnoreCase)||p.Type.Equals("float",StringComparison.OrdinalIgnoreCase)||
            p.Type.Equals("double",StringComparison.OrdinalIgnoreCase)||Number(yuanshiZhi,out _));
        var tooltip=node.Id+(p is null?"":" · "+p.Label)+"\nRCC."+mingcheng+
            (p is not null&&!string.IsNullOrWhiteSpace(p.Unit)?" ("+p.Unit+")":"")+
            (editable?"\n点击修改并按回车；在可调输出框中输入目标频率会逆向匹配时钟源和分频。Esc 取消。":"\n固定值或派生结果。")+(derivedLocally?"\n根据当前 IOC 的已确认上游参数计算。":yuanshiZhi is null?"\n未读取到此值，不显示推测频率。":Raw(mingcheng) is null?"\n官方参数默认值（不是当前派生快照）。":"\n当前工程保存的时钟值。");
        if(suodingXiang)tooltip+="\n"+lockReason;
        var yinyong=node.Parameter.Split(',',StringSplitOptions.TrimEntries|StringSplitOptions.RemoveEmptyEntries)
            .FirstOrDefault(r=>r.StartsWith(mingcheng+"/",StringComparison.OrdinalIgnoreCase));
        if(yinyong is not null&&Number(yinyong.Split('/').LastOrDefault(),out var fenmu)&&fenmu>0&&yuanshiZhi is not null)
            tooltip+="\n原厂分数引用："+yuanshiZhi+" / "+Format(fenmu);
        if(Stm32ClockReadback.HasUnverifiedCompositeWrite(node,mingcheng))
            tooltip+="\n此特殊复合/宽分数字段只读原厂分子，完整写入规则未经验证。";
        if(mingcheng.Length==0&&node.Parameter.Length>0)
            tooltip+="\n原厂复合参数绑定尚未确认，仅只读显示，不猜测或部分写入。";
        Control ziduan;
        if(editable && p!.Choices.Count>0)
        {
            var menu = new ContextMenu();
            var xuanxiang = new List<MenuItem>();
            foreach(var xuanzeXiang in p.Choices.DistinctBy(c=>c.Value))
            {
                var captured=xuanzeXiang;
                var item = new MenuItem { Header=string.IsNullOrWhiteSpace(xuanzeXiang.Label)?xuanzeXiang.Value:xuanzeXiang.Label,
                    ToggleType=MenuItemToggleType.Radio, IsChecked=string.Equals(yuanshiZhi,xuanzeXiang.Value,StringComparison.OrdinalIgnoreCase) };
                AutomationProperties.SetAutomationId(item,Id(node)+"-choice-"+xuanzeXiang.Value);
                item.Click+=(_,_)=>{if(!string.Equals(captured.Value,yuanshiZhi,StringComparison.OrdinalIgnoreCase))
                    {
                        if((leibie=="devisor"||leibie=="multiplicator")&&Number(captured.Label,out var chushu))
                            commit(new(Stm32OfficialActionKind.Clock,mingcheng,mingcheng,Format(chushu),captured.Value),Id(node));
                        else Apply(mingcheng,captured.Value,Id(node));
                    }};
                xuanxiang.Add(item);
            }
            menu.ItemsSource=xuanxiang;
            var anniu=new Button { Content=displayed, MinWidth=0,MinHeight=0,Padding=new Thickness(0),
                HorizontalContentAlignment=HorizontalAlignment.Center, CornerRadius=new CornerRadius(0),
                BorderThickness=new Thickness(1),BorderBrush=Edge, Background=Brushes.White, Foreground=Ink,FontSize=13,
                ContextMenu=menu };
            anniu.Click+=(_,_)=>menu.Open(anniu); ziduan=anniu;gzkbj(anniu);
        }
        else
        {
            var rongqiKuang=new TextBox { Text=displayed, IsReadOnly=!editable||!shuziXingshi, MinWidth=0,MinHeight=0,
                Padding=new Thickness(1,0), CornerRadius=new CornerRadius(0),BorderThickness=new Thickness(1),
                BorderBrush=Edge, FontSize=14, Foreground=derivedLocally?Ui.Accent:Ink, FontFamily=new("Arial, Microsoft YaHei UI"),
                VerticalContentAlignment=VerticalAlignment.Center, HorizontalContentAlignment=HorizontalAlignment.Center,
                TextAlignment=TextAlignment.Center, Background=!keyongXiang?Brush.Parse("#E3E4E5"):leibie.Contains("source",StringComparison.OrdinalIgnoreCase)?SourceFill:Brushes.White };
            if(!rongqiKuang.IsReadOnly&&p is not null)
            {
                gzkbj(rongqiKuang);bool consumed=false;
                void Accept(bool restoreFocus)
                {
                    if(released||consumed)return;
                    var txt=(rongqiKuang.Text??"").Trim();
                    if(txt==displayed)return;
                    if(!Number(txt,out var entered)&&(!double.TryParse(txt,NumberStyles.Float,CultureInfo.CurrentCulture,out entered)||!double.IsFinite(entered)))
                    {status(node.Id+"：请输入有效数字。");rongqiKuang.Text=displayed;return;}
                    double shijiZhi; string encoded;
                    if(p.Type.Contains("int",StringComparison.OrdinalIgnoreCase))
                    {
                        if(!Stm32RccIntegerInput.TryIntegerRaw(txt,p.Display,CultureInfo.CurrentCulture,out var jingquePipei))
                        {status(node.Id+"：数值不在官方 RCC 参数允许的范围内。");rongqiKuang.Text=displayed;return;}
                        shijiZhi=(double)jingquePipei; encoded=jingquePipei.ToString("0",CultureInfo.InvariantCulture);
                    }
                    else {shijiZhi=entered*Scale(p); encoded=Format(shijiZhi);}
                    if(!double.IsFinite(shijiZhi)||(leibie=="activeoutput"&&shijiZhi<=0)||
                        (Number(p.Minimum,out var zuixiaoZhi)&&shijiZhi<zuixiaoZhi)||(Number(p.Maximum,out var zuidaZhi)&&shijiZhi>zuidaZhi))
                    {status(node.Id+"：数值不在官方 RCC 参数允许的范围内。");rongqiKuang.Text=displayed;return;}
                    if(Number(yuanshiZhi,out var jiuXiang)&&shijiZhi.Equals(jiuXiang)){rongqiKuang.Text=displayed;return;}
                    consumed=true;
                    rongqiKuang.Text=displayed; // old confirmed value stays visible until a new complete snapshot arrives
                    string? focusId=restoreFocus?Id(node):null;
                    if(leibie=="activeoutput")resolve(node,mingcheng,shijiZhi,focusId);
                    else if(leibie is "devisor" or "multiplicator" or "multiplicatorfrac" or "fractional")
                        commit(new(Stm32OfficialActionKind.Clock,mingcheng,mingcheng,encoded,encoded),focusId);
                    else Apply(mingcheng,encoded,focusId);
                }
                rongqiKuang.GotFocus+=(_,_)=>rongqiKuang.SelectAll();
                rongqiKuang.KeyDown+=(_,e)=>{if(e.Key==Key.Enter){Accept(true);e.Handled=true;}else if(e.Key==Key.Escape){rongqiKuang.Text=displayed;rongqiKuang.SelectAll();e.Handled=true;}};
                rongqiKuang.LostFocus+=(_,_)=>Accept(false);
            }
            ziduan=rongqiKuang;
        }
        if(!keyongXiang&&!suodingXiang)
        {
            var zhendangqi=mingcheng.Equals("HSE_VALUE",StringComparison.OrdinalIgnoreCase)?"HSE":mingcheng.Equals("LSE_VALUE",StringComparison.OrdinalIgnoreCase)?"LSE":null;
            string tishi=zhendangqi is null?"需先满足本机 CubeMX 条件："+node.Enable+"。可在「引脚与配置」启用对应外设。":
                $"当前 RCC 的 {zhendangqi} 未启用。点此框选择外部晶振或外部时钟源，校验通过后再改频率。";
            tooltip+="\n"+tishi;
            var yizhichiXiang=zhendangqi is null?Array.Empty<string>():new[]{zhendangqi+"-External-Oscillator",zhendangqi+"-External-Clock-Source"}.Where(rccModes.Contains).ToArray();
            ContextMenu? menu=null;
            if(yizhichiXiang.Length>0)
            {
                menu=new ContextMenu();
                menu.ItemsSource=yizhichiXiang.Select(mode=>
                {
                    var item=new MenuItem {Header=mode.EndsWith("Oscillator",StringComparison.Ordinal)?"启用 "+zhendangqi+" 外部晶体/陶瓷谐振器":"启用 "+zhendangqi+" 外部时钟旁路（有源输入）"};
                    AutomationProperties.SetAutomationId(item,Id(node)+"-enable-"+mode);
                    item.Click+=(_,_)=>commit(new(Stm32OfficialActionKind.Mode,"RCC",mode),Id(node));return item;
                }).ToArray();
                ziduan.ContextMenu=menu;gzkbj(ziduan);
            }
            ziduan.AddHandler(PointerPressedEvent,(_,e)=>
            {
                if(!e.GetCurrentPoint(ziduan).Properties.IsLeftButtonPressed)return;
                status(tishi);
                if(menu is not null){menu.Open(ziduan);e.Handled=true;}
            },Avalonia.Interactivity.RoutingStrategies.Tunnel,handledEventsToo:true);
            AutomationProperties.SetHelpText(ziduan,tishi);
        }
        if(derivedLocally)AutomationProperties.SetHelpText(ziduan,lockReason);
        ziduan.Tag=node.Id; AutomationProperties.SetAutomationId(ziduan,Id(node));
        AutomationProperties.SetName(ziduan,"STM32CubeMX 时钟节点 "+node.Id);ToolTip.SetTip(ziduan,tooltip+(keyongXiang?"":"\n启用此分支所需的 RCC 条件："+node.Enable));
        return ziduan;
    }

    private Control BuildMux(Stm32OfficialClockNode node,Rect rect)
    {
        var host=new Canvas {Background=Brushes.Transparent,Tag=node.Id};AutomationProperties.SetAutomationId(host,Id(node));
        var (mingcheng,p,yuanshiZhi)=Binding(node); var shuruJi=node.Inputs.Where(i=>!string.IsNullOrWhiteSpace(i.From)).ToArray();
        bool suodingXiang=Stm32ClockReadback.IsEditLocked(node,values,parameterDefinitions,confirmedSnapshot,out var lockReason);
        if(Unresolved(node)){suodingXiang=true;lockReason="本地未能确认此选择器的当前路径，只读。";yuanshiZhi=null;}
        for(int xunhuanSuoyin=0;xunhuanSuoyin<shuruJi.Length;xunhuanSuoyin++)
        {
            var shuru=shuruJi[xunhuanSuoyin];var pipeiJieguo=p?.Choices.FirstOrDefault(c=>string.Equals(c.Label,shuru.Signal,StringComparison.OrdinalIgnoreCase));
            string yiyingsheXiang=string.IsNullOrEmpty(shuru.RefValue)?pipeiJieguo?.Value??"":shuru.RefValue;
            int shuruSuoyin=xunhuanSuoyin;
            bool yixuanzeXiang=yiyingsheXiang.Length>0&&string.Equals(yiyingsheXiang,yuanshiZhi,StringComparison.OrdinalIgnoreCase);
            var ring=new Ellipse {Width=11,Height=11,Stroke=Edge,StrokeThickness=1.2,Fill=yixuanzeXiang?Ink:Brushes.White,IsHitTestVisible=false};
            var b=new Button { MinWidth=0,MinHeight=0,Width=17,Height=17,Padding=new Thickness(0),BorderThickness=new Thickness(0),
                Background=Brushes.Transparent,CornerRadius=new CornerRadius(0),HorizontalContentAlignment=HorizontalAlignment.Center,
                VerticalContentAlignment=VerticalAlignment.Center,Content=ring,IsEnabled=!suodingXiang&&shuruJi.Length>1 };
            AutomationProperties.SetAutomationId(b,Id(node)+"-"+shuru.Signal);AutomationProperties.SetName(b,node.Id+" / "+shuru.Signal);
            ToolTip.SetTip(b,shuru.Signal+" ← "+shuru.From+(suodingXiang?"\n"+lockReason:""));
            b.Click+=(_,_)=>{ if(!suodingXiang&&!yixuanzeXiang)commit(new(Stm32OfficialActionKind.Clock,node.Id,mingcheng,shuruSuoyin.ToString(CultureInfo.InvariantCulture),yiyingsheXiang),Id(node)+"-"+shuru.Signal); };
            Canvas.SetTop(b,shuruJi.Length<=1?(rect.Height-17)/2:(rect.Height-17)*xunhuanSuoyin/(shuruJi.Length-1));
            host.Children.Add(b);if(b.IsEnabled)gzkbj(b);
        }
        return host;
    }

    private bool InternalSource(Stm32OfficialClockNode node)=>Truth(Raw(node.Id+"isInternal")??czcs(node.Id+"isInternal")?.DefaultValue);
    private Rect NodeRect(Stm32OfficialClockNode node)
    {
        int shuliang=node.Inputs.Count(i=>!string.IsNullOrWhiteSpace(i.From));
        if(node.Id.Equals("CortexPrescaler",StringComparison.OrdinalIgnoreCase))return new(node.X-190,node.Y-136,55,20);
        var bianjie=node.Kind.ToLowerInvariant() switch
        {
            "multiplexor"=>new(node.X-(shuliang>=4?192:shuliang==3?189:190),node.Y-(shuliang==2?135:shuliang is 3 or 4 or 6?138:137),17,
                shuliang switch{<=1=>17,2=>50,3 or 4=>90,5=>120,6=>140,7=>170,8=>190,9=>213,_=>24*shuliang}),
            "fixedsource"=>new(node.X-190,node.Y-136,55,25),
            "variedsource"=>new Rect(node.X-190+(InternalSource(node)?95:0),node.Y-135,55,27),
            "devisor" or "multiplicator" or "multiplicatorfrac"=>new(node.X-190,node.Y-136,34,24),
            "distinctvalssource" or "pixelclocksource"=>new(node.X-190,node.Y-136,70,25),
            "xbar"=>new(node.X-190,node.Y-136,140,25),
            "fractional"=>new Rect(node.X-190,node.Y-135,node.Parameter.Split('/').LastOrDefault() is {} chushu && int.TryParse(chushu,out var den)&&den>9999?60:30,25),
            _=>new Rect(node.X-190,node.Y-136,60,24)
        };
        return FourPixelVariant&&!node.Kind.Equals("multiplexor",StringComparison.OrdinalIgnoreCase)?
            new Rect(bianjie.X,bianjie.Y-4,bianjie.Width,bianjie.Height):bianjie;
    }
}
