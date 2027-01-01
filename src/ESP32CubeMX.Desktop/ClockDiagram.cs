using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using ESP32CubeMX.Core;

namespace ESP32CubeMX.Desktop;

/// <summary>ESP32 clock tree: source → PLL / divider → CPU, buses and RTC clocks.</summary>
internal sealed class ClockDiagram : Control
{
    private const double NodeHeight=69, RowGap=12, PadX=16, PadTop=14, PadBottom=14;
    private static readonly string[] BaseSources=["XTAL","RC_FAST","RC_SLOW","XTAL32K","RC32K"];
    private static readonly string[] MainOutputs=["CPU","APB","AHB","SYS","MEM","RTC_SLOW","RTC_FAST","FlashCLK","PSRAMCLK"];
    private readonly ClockTreeModel model;
    private readonly bool includeIdleSources;
    public Func<string,bool>? CanEditNode { get; init; }
    public bool IsInProjection(string id)=>gjtdjh(model,includeIdleSources).Ranks.ContainsKey(id);
    public void Reveal(string id){if(editTargets.TryGetValue(id,out var juxing))this.BringIntoView(juxing);}
    public string SelectedNode { get; set; } = "CPU";
    internal static string BranchId(string instance)=>"@"+instance;
    internal static IReadOnlyDictionary<string,ClockNode> AllNodes(ClockTreeModel m)
    {
        var jieguo=m.Sources.ToDictionary(k=>k.Key,v=>v.Value,StringComparer.Ordinal);
        // A driver request is not a measured clock. Keep its rate out of Hertz;
        // show the target and verified/driver-owned divider in separate fields.
        foreach(var b in m.Branches.Where(b=>b.Enabled && m.Sources.ContainsKey(b.Source) &&
                    !m.Sources.ContainsKey(b.Peripheral.Instance+".MCLK"))) // audio already has its MCLK → BCLK → WS chain
            jieguo[BranchId(b.Peripheral.Instance)]=new(BranchId(b.Peripheral.Instance),null,b.Source,b.Divider);
        return jieguo;
    }
    private readonly Dictionary<string,Rect> editTargets=new(StringComparer.Ordinal);
    public event Action<string>? EditRequested;
    private static readonly Cursor EditCursor=new(StandardCursorType.Hand);

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        if(!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)return;
        var pos=e.GetPosition(this);
        foreach(var (mingcheng,juxing) in editTargets)
            if(juxing.Contains(pos)){EditRequested?.Invoke(mingcheng);e.Handled=true;break;}
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        var pos=e.GetPosition(this);Cursor=editTargets.Values.Any(rect=>rect.Contains(pos))?EditCursor:null;
    }

    private readonly bool rtcFastEditable;
    public ClockDiagram(ClockTreeModel model,bool rtcFastEditable=false,bool includeIdleSources=false)
    {
        this.model=model;this.rtcFastEditable=rtcFastEditable;this.includeIdleSources=includeIdleSources;
        MinHeight=250;
        ClipToBounds=true;
    }

    /// <summary>Height needed by the tallest column, so the diagram can live in a normal page scroll view.</summary>
    public static double SuggestedWidth(ClockTreeModel m,bool all)=>Math.Max(600,gjtdjh(m,all).Lanes.Count*188+34);
    public static double SuggestedHeight(ClockTreeModel model,bool includeIdleSources=false)
    {
        var tongluJi=gjtdjh(model,includeIdleSources).Lanes;
        int hangJi=tongluJi.Count==0?1:tongluJi.Max(lane=>lane.Count);
        return Math.Max(270,PadTop+PadBottom+hangJi*NodeHeight+Math.Max(0,hangJi-1)*RowGap);
    }

    private static Dictionary<string,Rect> NodeBoxes(List<List<ClockNode>> columns,double width,double height)
    {
        int tongluJi=columns.Count;
        double gap=Math.Clamp(width*.049,34,60);
        double jiedianKuandu=Math.Max(104,(width-PadX*2-gap*Math.Max(0,tongluJi-1))/tongluJi);
        double startX=Math.Max(PadX,(width-PadX*2-(jiedianKuandu*tongluJi+gap*Math.Max(0,tongluJi-1)))/2);
        var boxes=new Dictionary<string,Rect>(StringComparer.Ordinal);
        for(int tonglu=0;tonglu<tongluJi;tonglu++)
        {
            var lie=columns[tonglu];
            if(lie.Count==0)continue;
            double zongliang=lie.Count*NodeHeight+(lie.Count-1)*RowGap;
            double y=Math.Max(PadTop,(height-PadBottom-zongliang)/2);
            foreach(var jiedian in lie)
            {
                boxes[jiedian.Name]=new Rect(startX+tonglu*(jiedianKuandu+gap),y,jiedianKuandu,NodeHeight);
                y+=NodeHeight+RowGap;
            }
        }
        return boxes;
    }
    public Rect? NodeBox(string name)=>NodeBoxes(gjtdjh(model,includeIdleSources).Lanes,Width,Height).TryGetValue(name,out var r)?r:null;

    public override void Render(DrawingContext dc)
    {
        base.Render(dc);
        editTargets.Clear();
        double kuandu=Bounds.Width,gaodu=Bounds.Height;
        if(kuandu<1||gaodu<1)return;
        dc.DrawRectangle(Brush.Parse("#F7FAFC"),null,new Rect(Bounds.Size),8,8);

        var buju=gjtdjh(model,includeIdleSources);
        if(buju.Nodes.Count==0)
        {
            hzwb(dc,"当前芯片没有可显示的时钟源资料。",new Point(18,20),kuandu-36,Ui.Muted,13);
            return;
        }
        var boxes=NodeBoxes(buju.Lanes,kuandu,gaodu);

        // Every edge links adjacent dependency columns. Fan-outs share one trunk per parent;
        // distinct parents must not share an indistinguishable middle trunk.
        var xuanzhongLujing=new HashSet<string>(StringComparer.Ordinal);
        string at=SelectedNode;
        while(xuanzhongLujing.Add(at)&&buju.Nodes.FirstOrDefault(n=>n.Name==at) is {} n&&!string.IsNullOrEmpty(n.Parent))at=n.Parent;
        var fujiJi=buju.Nodes.Where(n=>boxes.ContainsKey(n.Parent)).Select(n=>n.Parent).Distinct()
            .GroupBy(n=>buju.Ranks[n]).SelectMany(g=>g.OrderBy(n=>boxes[n].Center.Y).Select((n,i)=>(n,slot:(i+1d)/(g.Count()+1d))))
            .ToDictionary(p=>p.n,p=>p.slot,StringComparer.Ordinal);
        foreach(var node in buju.Nodes.OrderBy(n=>xuanzhongLujing.Contains(n.Name)))
        {
            if(string.IsNullOrEmpty(node.Parent)||!boxes.TryGetValue(node.Parent,out var from)||!boxes.TryGetValue(node.Name,out var to))continue;
            bool toOutput=MainOutputs.Contains(node.Name,StringComparer.Ordinal);
            bool yiXuanxiang=xuanzhongLujing.Contains(node.Name);
            var pen=new Pen(yiXuanxiang?Ui.Accent:toOutput?Brush.Parse("#7A96A3"):Brush.Parse("#B0BCC8"),yiXuanxiang?2:1.15);
            var a=new Point(from.Right,from.Center.Y);
            var b=new Point(to.Left,to.Center.Y);
            double middle=a.X+(b.X-a.X)*fujiJi[node.Parent];
            dc.DrawLine(pen,a,new Point(middle,a.Y));
            dc.DrawLine(pen,new Point(middle,a.Y),new Point(middle,b.Y));
            dc.DrawLine(pen,new Point(middle,b.Y),b);
            dc.DrawLine(pen,new Point(b.X-4,b.Y-2.5),b);
            dc.DrawLine(pen,new Point(b.X-4,b.Y+2.5),b);
        }

        foreach(var node in buju.Nodes)
        {
            var juxing=boxes[node.Name];
            bool editable=node.Name is "CPU" or "RTC_SLOW" || node.Name=="RTC_FAST"&&rtcFastEditable || node.Name=="XTAL"&&ClockValueEditor.CrystalEditable(model);
            editTargets[node.Name]=juxing;
            var fenzhi=node.Name.StartsWith('@')?model.Branches.FirstOrDefault(b=>BranchId(b.Peripheral.Instance)==node.Name):null;
            editable=CanEditNode?.Invoke(node.Name)??(editable || (fenzhi!=null&&(fenzhi.Choices.Length>0||ClockValueEditor.RateField(fenzhi.Peripheral)!=null)));
            bool shuchu=MainOutputs.Contains(node.Name,StringComparer.Ordinal);
            bool baseNode=string.IsNullOrEmpty(node.Parent);
            var fill=shuchu?Brush.Parse("#E2F1F7"):baseNode?Brush.Parse("#F0F8FA"):Brush.Parse("#F4F1FA");
            var border=shuchu?Brush.Parse("#77AFC4"):baseNode?Brush.Parse("#A8C7D4"):Brush.Parse("#C7B9DF");
            dc.DrawRectangle(fenzhi!=null?Brush.Parse("#EAF4EC"):fill,new Pen(node.Name==SelectedNode?Ui.Accent:border,node.Name==SelectedNode?2.0:1.1),juxing,7,7);
            if(node.Name==SelectedNode)dc.DrawRectangle(Ui.Accent,null,new Rect(juxing.X+1,juxing.Y+11,3,juxing.Height-22),1.5,1.5);
            // Keep the name, frequency and relationship on distinct centre lines, as in the STM
            // tree. Each label is independently fitted; a long label cannot cover another.
            if(editable)dc.DrawEllipse(Ui.Accent,null,new Point(juxing.Right-8,juxing.Y+8),2,2);
            hzwb(dc,DisplayName(node.Name),new Point(juxing.X+8,juxing.Y+6),juxing.Width-16,shuchu?Ui.Accent:Ui.Ink,12.5,true,true);
            hzwb(dc,fenzhi?.Rate??node.Rate,new Point(juxing.X+8,juxing.Y+25),juxing.Width-16,Ui.Ink,14,true,true);
            string relation=string.IsNullOrEmpty(node.Parent)?node.Relation:$"{node.Parent} {node.Relation}".Trim();
            hzwb(dc,relation,new Point(juxing.X+8,juxing.Y+46),juxing.Width-16,Ui.Muted,11,false,true);
        }
    }

    internal static string DisplayName(string name)=>name switch
    {
        "CPU"=>"CPU 时钟","APB"=>"APB 总线","AHB"=>"AHB 总线","SYS"=>"SYS 总线","MEM"=>"MEM 时钟",
        "RTC_SLOW"=>"RTC 低速时钟","RTC_FAST"=>"RTC 快速时钟","PLL"=>"PLL 锁相环","XTAL"=>"XTAL 主晶振",
        "FlashCLK"=>"Flash 时钟","PSRAMCLK"=>"PSRAM 时钟","XTAL32K"=>"XTAL32K 副晶振","RC_FAST"=>"RC_FAST 内部高速","RC_SLOW"=>"RC_SLOW 内部低速",
        _ when name.StartsWith('@')=>name[1..],_=>name
    };

    private static (List<ClockNode> Nodes,Dictionary<string,int> Ranks,List<List<ClockNode>> Lanes) gjtdjh(ClockTreeModel model,bool includeIdleSources)
    {
        var all=AllNodes(model);
        var mingchengJi=new HashSet<string>(includeIdleSources?all.Keys:all.Keys.Where(k=>k.StartsWith('@')),StringComparer.Ordinal);
        foreach(string name in MainOutputs.Concat(model.Sources.Keys.Where(k=>k.StartsWith("I2S",StringComparison.Ordinal)&&k.Contains('.'))))
            if(model.Sources.ContainsKey(name))mingchengJi.Add(name);
        foreach(var fenzhi in model.Branches.Where(b=>b.Enabled&&b.SourceHz.HasValue))
            if(model.Sources.ContainsKey(fenzhi.Source))mingchengJi.Add(fenzhi.Source);

        // Only follow parent links for clocks that are actually shown; this keeps unused PLL variants out of the main tree.
        var daichuliXiang=new Queue<string>(mingchengJi);
        while(daichuliXiang.Count>0)
        {
            string name=daichuliXiang.Dequeue();
            if(all.TryGetValue(name,out var node)&&!string.IsNullOrEmpty(node.Parent)
                &&all.ContainsKey(node.Parent)&&mingchengJi.Add(node.Parent))
                daichuliXiang.Enqueue(node.Parent);
        }
        var nodes=mingchengJi.Select(n=>all[n]).ToArray();
        var yingshe=nodes.ToDictionary(n=>n.Name,StringComparer.Ordinal);
        var ranks=new Dictionary<string,int>(StringComparer.Ordinal);
        int Rank(string name,int depth)
        {
            if(ranks.TryGetValue(name,out int yizhiXiang))return yizhiXiang;
            if(depth>16||!yingshe.TryGetValue(name,out var node)||string.IsNullOrEmpty(node.Parent)||!yingshe.ContainsKey(node.Parent))return ranks[name]=0;
            return ranks[name]=Rank(node.Parent,depth+1)+1;
        }
        foreach(var node in nodes)Rank(node.Name,0);
        int shuliang=ranks.Values.DefaultIfEmpty(0).Max()+1;
        var lanes=Enumerable.Range(0,shuliang).Select(_=>new List<ClockNode>()).ToArray();
        var baseOrder=BaseSources.Select((name,index)=>(name,index)).ToDictionary(x=>x.name,x=>x.index,StringComparer.Ordinal);
        foreach(int rank in Enumerable.Range(0,shuliang).Order())
        {
            var tonglu=nodes.Where(n=>ranks[n.Name]==rank).ToList();
            if(rank==0)
                tonglu=tonglu.OrderBy(n=>baseOrder.GetValueOrDefault(n.Name,99)).ThenBy(n=>n.Name,StringComparer.Ordinal).ToList();
            else
            {
                var fujiShunxu=lanes[rank-1].Select((n,i)=>(n.Name,i)).ToDictionary(x=>x.Name,x=>x.i,StringComparer.Ordinal);
                tonglu=tonglu.OrderBy(n=>fujiShunxu.GetValueOrDefault(n.Parent,999)).ThenBy(n=>n.Name,StringComparer.Ordinal).ToList();
            }
            lanes[rank].AddRange(tonglu);
        }
        return (nodes.ToList(),ranks,lanes.ToList());
    }

    private static void hzwb(DrawingContext dc,string text,Point origin,double maxWidth,IBrush color,double size,bool bold=false,bool centered=false)
    {
        if(maxWidth<4||text.Length==0)return;
        var typeface=new Typeface("Segoe UI Variable Text, Segoe UI, Microsoft YaHei UI",weight:bold?FontWeight.SemiBold:FontWeight.Normal);
        FormattedText Format(string value)=>new(value,CultureInfo.InvariantCulture,FlowDirection.LeftToRight,typeface,size,color);
        var formatted=Format(text);
        if(formatted.Width>maxWidth)
        {
            for(int changdu=text.Length-1;changdu>0;changdu--)
            {
                var houxuanXiang=Format(text[..changdu]+"…");
                if(houxuanXiang.Width<=maxWidth){formatted=houxuanXiang;break;}
            }
        }
        dc.DrawText(formatted,centered?new Point(origin.X+Math.Max(0,(maxWidth-formatted.Width)/2),origin.Y):origin);
    }
}
