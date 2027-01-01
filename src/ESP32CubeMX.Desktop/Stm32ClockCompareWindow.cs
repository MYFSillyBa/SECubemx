using System.Globalization;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using ESP32CubeMX.Core;

namespace ESP32CubeMX.Desktop;

// The captured A lives only in the owning editor. The dialog compares detached read-only
// records, does not apply anything or update recently opened projects.
internal sealed class Stm32ClockCompareWindow : Window
{
    internal sealed record Kuaizhao(string Mingcheng,string Xinghao,string Fengzhuang,string Cpn,
        IReadOnlyDictionary<string,decimal?> Pinlv,IReadOnlyDictionary<string,string> Yuanshi,
        IReadOnlyDictionary<string,string> Jilu);
    private const string WeiJiLu="未记录";
    private static readonly StringComparer BijiaoQi=StringComparer.OrdinalIgnoreCase;
    internal static Kuaizhao Qy(Stm32OfficialDatabase database,Stm32OfficialDevice device,Stm32OfficialProject project,string ioc,string mingcheng)
    {
        if(string.IsNullOrWhiteSpace(ioc)||project.TrustZoneMode is not null||!string.IsNullOrWhiteSpace(project.ContextProjectName)||
           Stm32OfficialTrustZone.AvailableContexts(device).Count>0||
           Stm32LpbamClockSnapshot.Read(ioc,device.Entry.ReferenceName).IsMultiConfiguration)
            throw new InvalidDataException("仅支持普通单配置经典 STM32 时钟方案。");
        var zhiJi=Stm32IocDocument.Parse(ioc);
        if(!Stm32IocDocument.MatchesReference(zhiJi,device.Entry.ReferenceName))
            throw new InvalidDataException("IOC 具体型号不一致。");
        string fengzhuang=zhiJi.GetValueOrDefault("Mcu.Package",device.Entry.Package);
        if(!BijiaoQi.Equals(fengzhuang,device.Entry.Package))throw new InvalidDataException("IOC 封装不一致。");
        var yuanshi=new Dictionary<string,string>(BijiaoQi);
        var jilu=new Dictionary<string,string>(BijiaoQi);
        var pinlv=new Dictionary<string,decimal?>(BijiaoQi);
        var jiedianJi=Stm32NativeClock.Audit(database,device,ioc);
        var yilai=Stm32NativeClock.InspectFields(database,device,ioc);
        var paichu=new HashSet<string>(jiedianJi.Where(n=>n.Kind.Equals("output",StringComparison.OrdinalIgnoreCase)||n.Kind.Equals("activeOutput",StringComparison.OrdinalIgnoreCase)).Select(n=>n.Parameter),BijiaoQi);
        foreach(var jiedian in jiedianJi.Where(n=>n.Kind.Equals("output",StringComparison.OrdinalIgnoreCase)||n.Kind.Equals("activeOutput",StringComparison.OrdinalIgnoreCase)))
            pinlv[jiedian.Parameter.Length>0?jiedian.Parameter:jiedian.Id]=jiedian.Value;
        foreach(var (jian,zhi) in yilai)pinlv[jian]=zhi;
        foreach(var (jian,zhi) in Stm32ClockReadback.Fields(ioc))
        {
            if(!jian.StartsWith("RCC.",StringComparison.OrdinalIgnoreCase)||BijiaoQi.Equals(jian,"RCC.IPParameters"))continue;
            string mingzi=jian[4..];if(mingzi.EndsWith(".Ext",StringComparison.OrdinalIgnoreCase))mingzi=mingzi[..^4];
            if(pinlv.ContainsKey(mingzi)||paichu.Contains(mingzi)||mingzi.Contains("Freq",StringComparison.OrdinalIgnoreCase))
            {
                jilu[jian]=zhi;
                pinlv.TryAdd(mingzi,null); // A record alone never proves an evaluated frequency.
            }
            else yuanshi[jian]=zhi;
        }
        string cpn=zhiJi.GetValueOrDefault("Mcu.CPN","");
        // Native fresh projects use the catalog's short CPN (e.g. STM32F103C8).
        // It does not assert the temperature/package suffix has been recorded.
        if((BijiaoQi.Equals(cpn,device.Entry.Rpn)&&cpn.Length<device.Entry.ReferenceName.Length)||(BijiaoQi.Equals(cpn,device.Entry.ReferenceName)&&cpn.Contains('x')))cpn="";
        return new(mingcheng,device.Entry.ReferenceName,fengzhuang,cpn,pinlv,yuanshi,jilu);
    }

    private Kuaizhao? fanganA;
    private static T Id<T>(T kongjian,string id) where T:Control{AutomationProperties.SetAutomationId(kongjian,id);return kongjian;}
    private static TextBlock Wb(string text, bool bold=false)=>new(){Text=text,TextWrapping=TextWrapping.Wrap,
        FontSize=13,Foreground=bold?Ui.Ink:Ui.Muted,FontWeight=bold?FontWeight.SemiBold:FontWeight.Normal};
    private static string Hz(decimal? hz)=>hz is decimal zhi?zhi.ToString("0.######",CultureInfo.InvariantCulture)+" Hz":"未算出";
    private static bool TongXinghao(Kuaizhao a,Kuaizhao b)=>BijiaoQi.Equals(a.Xinghao,b.Xinghao)&&BijiaoQi.Equals(a.Fengzhuang,b.Fengzhuang)&&
        (string.IsNullOrWhiteSpace(a.Cpn)||string.IsNullOrWhiteSpace(b.Cpn)||BijiaoQi.Equals(a.Cpn,b.Cpn));

    internal Stm32ClockCompareWindow(Kuaizhao fanganB,Kuaizhao? yiCun,Func<string,Kuaizhao> load,bool youCaogao)
    {
        Title="时钟 A/B 方案对比";Width=1020;Height=740;MinWidth=740;MinHeight=500;
        Background=Ui.Page;Foreground=Ui.Ink;FontFamily=new("Segoe UI Variable Text, Segoe UI, Microsoft YaHei UI");
        WindowStartupLocation=WindowStartupLocation.CenterOwner;
        fanganA=yiCun is not null&&TongXinghao(yiCun,fanganB)?yiCun:null;
        var zhuti=new DockPanel{Margin=new Thickness(20),LastChildFill=true};
        var dingbu=new StackPanel{Spacing=8,Margin=new Thickness(0,0,0,12)};
        dingbu.Children.Add(Wb(fanganB.Xinghao+" · "+fanganB.Fengzhuang,true));
        dingbu.Children.Add(Id(Wb("仅比较已应用 B 与参考 A；未回车的输入、未应用设置不计入。"+(youCaogao?"当前另有未应用工程管理草稿。":"")+" 频率为本地模型计算，非硬件实测。"),"Stm32ClockCompareNote"));
        var mingcheng=Id(Wb("",true),"Stm32ClockCompareIdentity");dingbu.Children.Add(mingcheng);
        var path=Id(new TextBox{Watermark="选择同型号 .ioc / .stmx 文件作为参考 A",MinWidth=240},"Stm32ClockComparePath");
        var browse=new Button{Content="浏览…"};var zairu=new Button{Content="读取为 A"};
        var lujingHang=new Grid{ColumnDefinitions=new("*,Auto,Auto"),ColumnSpacing=6};
        lujingHang.Children.Add(path);Grid.SetColumn(browse,1);lujingHang.Children.Add(browse);Grid.SetColumn(zairu,2);lujingHang.Children.Add(zairu);
        dingbu.Children.Add(lujingHang);
        var baocun=new Button{Content="保留 A 并关闭",Background=Ui.Accent,Foreground=Brushes.White};
        var caozuoHang=new WrapPanel{Orientation=Orientation.Horizontal,};
        var cang=new Button{Content="以当前 B 捕获 A"};var all=Id(new CheckBox{Content="显示未变化项目",IsChecked=false},"Stm32ClockCompareAll");
        caozuoHang.Children.Add(cang);caozuoHang.Children.Add(all);dingbu.Children.Add(caozuoHang);
        var zhuangtai=Id(Wb(""),"Stm32ClockCompareStatus");dingbu.Children.Add(zhuangtai);
        DockPanel.SetDock(dingbu,Dock.Top);zhuti.Children.Add(dingbu);
        var dibu=new StackPanel{Orientation=Orientation.Horizontal,Spacing=8,HorizontalAlignment=HorizontalAlignment.Right,Margin=new Thickness(0,12,0,0)};
        var quxiao=new Button{Content="取消",IsCancel=true};quxiao.Click+=(_,_)=>Close(null);
        baocun.Click+=(_,_)=>Close(fanganA);
        dibu.Children.Add(quxiao);dibu.Children.Add(baocun);DockPanel.SetDock(dibu,Dock.Bottom);zhuti.Children.Add(dibu);
        var liebiao=new StackPanel{Spacing=6};zhuti.Children.Add(new ScrollViewer{Content=liebiao});
        Content=zhuti;

        void Xs()
        {
            liebiao.Children.Clear();baocun.IsEnabled=fanganA is not null;
            mingcheng.Text="A："+(fanganA is null?"尚未捕获":fanganA.Mingcheng+"（"+(fanganA.Cpn.Length==0?"未记录完整后缀":fanganA.Cpn)+"）")+"    B："+fanganB.Mingcheng+"（"+(fanganB.Cpn.Length==0?"未记录完整后缀":fanganB.Cpn)+"）";
            if(fanganA is not {} a){liebiao.Children.Add(Wb("先捕获当前方案为 A 并保留，然后返回时钟树编辑 B；也可以读取另存的方案。"));return;}
            var jianJi=a.Pinlv.Keys.Union(fanganB.Pinlv.Keys,BijiaoQi).OrderBy(x=>x,BijiaoQi).ToArray();
            int bian=0,wei=0;
            var pinlvJi=new List<Control>();
            foreach(var jian in jianJi)
            {
                bool youA=a.Pinlv.TryGetValue(jian,out var av),youB=fanganB.Pinlv.TryGetValue(jian,out var bv);
                bool unknown=!youA||!youB||av is null||bv is null;
                if(unknown)wei++;
                else if(av!=bv)bian++;
                if(!unknown&&av==bv&&all.IsChecked!=true)continue;
                string delta=unknown?"不可比较":(bv!.Value-av!.Value).ToString("+0.######;-0.######;0",CultureInfo.InvariantCulture)+" Hz";
                pinlvJi.Add(Hang(jian,youA?Hz(av):"不在计算图",youB?Hz(bv):"不在计算图",delta));
            }
            var canshuJi=a.Yuanshi.Keys.Union(fanganB.Yuanshi.Keys,BijiaoQi).OrderBy(x=>x,BijiaoQi).ToArray();
            int canshuBian=canshuJi.Count(j=>a.Yuanshi.GetValueOrDefault(j)!=fanganB.Yuanshi.GetValueOrDefault(j));
            liebiao.Children.Add(Id(Wb($"{bian} 项已计算频率变化 · {wei} 项无法比较 · {canshuBian} 项原始配置变化",true),"Stm32ClockCompareSummary"));
            liebiao.Children.Add(Hang("计算节点/字段","A","B","B − A",true));
            foreach(var x in pinlvJi)liebiao.Children.Add(x);
            liebiao.Children.Add(Wb("原始 RCC 输入/配置（未记录不等于关闭；仅比较明确记录）",true));
            foreach(var jian in canshuJi)
            {
                var av=a.Yuanshi.GetValueOrDefault(jian,WeiJiLu);var bv=fanganB.Yuanshi.GetValueOrDefault(jian,WeiJiLu);
                if(av!=bv||all.IsChecked==true)liebiao.Children.Add(Hang(jian,av,bv,av==bv?"未变化":"记录有差异"));
            }
            liebiao.Children.Add(Wb("未算出频率的 IOC 记录（只读信息，不作为计算结果）",true));
            foreach(var jian in a.Jilu.Keys.Union(fanganB.Jilu.Keys,BijiaoQi).OrderBy(x=>x,BijiaoQi))
            {
                string key=jian[4..];if(key.EndsWith(".Ext",StringComparison.OrdinalIgnoreCase))key=key[..^4];
                if(a.Pinlv.GetValueOrDefault(key) is not null&&fanganB.Pinlv.GetValueOrDefault(key) is not null)continue;
                liebiao.Children.Add(Hang(jian,a.Jilu.GetValueOrDefault(jian,WeiJiLu),fanganB.Jilu.GetValueOrDefault(jian,WeiJiLu),"仅原始记录"));
            }
        }
        cang.Click+=(_,_)=>{fanganA=fanganB;zhuangtai.Text="已捕获到临时 A；保留后可返回编辑其他方案。";Xs();};
        all.IsCheckedChanged+=(_,_)=>Xs();
        zairu.Click+=(_,_)=>{
            try{
                string file=(path.Text??"").Trim();
                if(!System.IO.Path.IsPathFullyQualified(file)||!System.IO.File.Exists(file))throw new InvalidDataException("请选择存在的完整工程文件路径。");
                string ext=System.IO.Path.GetExtension(file);
                if(!BijiaoQi.Equals(ext,".ioc")&&!BijiaoQi.Equals(ext,".stmx"))throw new InvalidDataException("仅支持经典 .ioc / .stmx 方案。");
                if(new System.IO.FileInfo(file).Length>16L*1024*1024)throw new InvalidDataException("参考工程超过 16 MiB，暂不读取。");
                var houxuan=load(file);
                if(!TongXinghao(houxuan,fanganB))throw new InvalidDataException("不同具体型号、封装或完整型号记录，不能比较。");
                fanganA=houxuan;zhuangtai.Text="参考 A 已读取并进行独立计算；原文件未修改。";Xs();
            }catch(Exception ex)when(ex is InvalidDataException or IOException or UnauthorizedAccessException or ArgumentException or InvalidOperationException or System.Text.Json.JsonException){zhuangtai.Text="未更改 A："+ex.Message;}
        };
        browse.Click+=async (_,_)=>{var files=await StorageProvider.OpenFilePickerAsync(ProjectFileTypes.OpenStm32());if(files.FirstOrDefault()?.TryGetLocalPath() is string f)path.Text=f;};
        Xs();
    }

    private static Control Hang(string jian,string a,string b,string delta,bool header=false)
    {
        var grid=new Grid {ColumnDefinitions=new("1.3*,*,*,*"),ColumnSpacing=10,Margin=new Thickness(0,3)};
        var text=new[]{jian,a,b,delta};
        for(int i=0;i<4;i++){var t=Wb(text[i],header);Grid.SetColumn(t,i);grid.Children.Add(t);}
        return new Border{Background=header?Ui.Subtle:Ui.Panel,Padding=new Thickness(8,4),CornerRadius=new CornerRadius(4),Child=grid};
    }
}
