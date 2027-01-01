using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Templates;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.VisualTree;
using ESP32CubeMX.Core;

namespace ESP32CubeMX.Desktop;

internal sealed partial class Stm32OfficialWindow
{
    private Control gjwsbjq(string instance)
    {
        var ip = device!.Peripherals.FirstOrDefault(p =>
            string.Equals(p.Instance, instance, StringComparison.OrdinalIgnoreCase));
        if (ip is null)
        {
            return Card(Text($"外设 {instance} 不在当前芯片描述符中。", false));
        }

        if(ip.Name=="GPIO")
            return Stack(Text($"{ip.Name} · {ip.Instance}",true),BuildIpGpioTab(ip));

        var profile = database.LoadProfile(ip);
        var zhan = new StackPanel { Spacing = 6 };
        zhan.Children.Add(Text($"{ip.Name} · {ip.Instance}", true));
        zhan.Children.Add(Text($"版本 {ip.Version}", false));

        if (!string.IsNullOrWhiteSpace(profile.MissingReason))
        {
            zhan.Children.Add(Text($"资料不可用：{profile.MissingReason}", false));
            zhan.Children.Add(Text("未找到此型号的静态外设资料，不能可靠地显示配置。"));
            return Card(zhan);
        }

        if(sfxtip(ip))
        {
            var system=gjxtwsbjq(ip,profile);
            if(!HasPendingModes)return system;
            system.IsEnabled=false;
            return Card(Stack(Text("系统模式不加入批量；请先应用或清空普通外设待处理队列，再即时配置系统。"),system));
        }
        var moshiJi=Stm32OfficialPeripheralEditing.Modes(database,ip);
        var active=ConfirmedModes(ip.Instance);
        zhan.Children.Clear();
        zhan.Children.Add(Text($"{ip.Name} · {ip.Instance}",true));
        var summary=PinId(Text(ModeSummary(ip,active)),"Stm32PeripheralModeState");
        ToolTip.SetTip(summary,$"{ip.Version} · {profile.SourceFile.Split(System.IO.Path.DirectorySeparatorChar).Last()}");
        var moshiMianban=new StackPanel{Spacing=5};
        moshiMianban.Children.Add(summary);
        var picker=cjmsxzq(ip,moshiJi,active,"Stm32PeripheralMode");
        var captions=profile.ModeGroups?.SelectMany(g=>g.Options)
            .Where(o=>!string.IsNullOrWhiteSpace(o.Label)).GroupBy(o=>o.Name,StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g=>g.Key,g=>g.First().Label,StringComparer.OrdinalIgnoreCase);
        picker.ItemTemplate=new FuncDataTemplate<string>((name,_)=>Stm32ChineseUi.Caption(
            Stm32ChineseUi.Mode(name??"",captions?.GetValueOrDefault(name??"")),name??"",captions?.GetValueOrDefault(name??"")));
        var moshiHang=new Grid{ColumnDefinitions=new("*,Auto"),ColumnSpacing=5};
        if(moshiJi.Count>0)moshiHang.Children.Add(picker);
        else moshiHang.Children.Add(Text("此实例没有可直接选择的工作模式。"));
        var disable=cjmsjyx(ip,active,"Stm32PeripheralModeDisable");
        if(disable.IsEnabled){disable.Content="禁用";disable.Padding=new Thickness(7,2);Grid.SetColumn(disable,1);moshiHang.Children.Add(disable);}
        moshiMianban.Children.Add(moshiHang);
        xsmsts(moshiMianban,ip);
        zhan.Children.Add(SystemSection(Queueing(ip)?"工作模式 · 批量":"工作模式",moshiMianban));

        var tabs=PinId(new TabControl{IsEnabled=PendingMode(ip.Instance) is null},"Stm32ConfigurationTabs");
        var factories=new (string Name,Func<Control> Build)[]{
            ("参数",()=>BuildPeripheralSheet(ip,profile,active)),
            ("GPIO",()=>BuildIpGpioTab(ip)), ("DMA",()=>BuildIpDmaTab(ip)), ("NVIC",()=>BuildIpNvicTab(ip))};
        foreach(var x in factories)tabs.Items.Add(SmallTab(x.Name));
        void xsbqy()
        {
            if(tabs.SelectedIndex<0||tabs.SelectedItem is not TabItem tab)return;
            _configTabs[ip.Instance]=tabs.SelectedIndex;
            if(tab.Content==null)tab.Content=factories[tabs.SelectedIndex].Build();
        }
        tabs.SelectedIndex=Math.Clamp(_configTabs.GetValueOrDefault(ip.Instance),0,factories.Length-1);
        tabs.SelectionChanged+=(_,e)=>{if(ReferenceEquals(e.Source,tabs))xsbqy();};xsbqy();
        if(PendingMode(ip.Instance) is not null)zhan.Children.Add(Text("模式待统一校验；生效后才能编辑配置。"));
        zhan.Children.Add(tabs);
        return zhan;
    }

    private (string Instance,Vector Offset)? _restoreParameterScroll;
    private readonly Dictionary<string,int> _configTabs=new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string,string> _canshuSousuo=new(StringComparer.OrdinalIgnoreCase);
    private static TabItem SmallTab(string title)
    {
        return new TabItem { Header=title,FontSize=12.5,MinHeight=29,Padding=new Thickness(7,3),
            HeaderTemplate=new FuncDataTemplate<object>((item,_)=>new TextBlock{Text=item?.ToString(),FontSize=12.5,
                FontWeight=FontWeight.SemiBold,VerticalAlignment=VerticalAlignment.Center}) };
    }

    private Control BuildPeripheralSheet(Stm32OfficialIp ip,Stm32OfficialIpProfile profile,IReadOnlyList<string> active)
    {
        if(project==null||device==null)return Text("尚未加载工程。");
        var mianban=new StackPanel{Spacing=5};
        if(active.Count==0&&ip.Name!="ADC"){mianban.Children.Add(Text("先在工作模式中启用外设，即可在此编辑各项参数。"));return mianban;}
        var iocGongcheng=Stm32IocDocument.Parse(string.IsNullOrWhiteSpace(project.VerifiedIoc)?project.InitialIoc:project.VerifiedIoc);
        var knownAdc=ip.Name=="ADC"?Stm32NativeAdc.Project(device,profile,active,iocGongcheng):null;
        Control? sequence=ip.Name=="ADC"&&knownAdc is null?AdcSequenceReadback(ip.Instance,iocGongcheng):null;
        if(sequence is not null)mianban.Children.Add(sequence);
        var search=PinId(new TextBox{Watermark="搜索参数、分组或字段名",Text=_canshuSousuo.GetValueOrDefault(ip.Instance)??""},"Stm32PeripheralParamSearch");
        mianban.Children.Add(search);
        if(active.Count==0){search.IsVisible=false;mianban.Children.Add(Text(sequence is null?"先在工作模式中启用外设，即可在此编辑各项参数。":"该实例的工作模式尚未确认；以上为文件原值。"));return mianban;}
        var hangJi=new StackPanel{Spacing=2};
        var projectAtBuild=project;
        var ziduanJi=(knownAdc??Stm32PeripheralParameters.Project(device,profile,active,iocGongcheng,project.Actions))
            .Where(f=>sequence is null || f.Parameter.Name is not ("Channel" or "SamplingTime" or "Rank" or "InjectedChannel" or "InjectedSamplingTime" or "InjectedRank")).ToArray();
        mianban.Children.Add(hangJi);
        void Submit(Stm32PeripheralField f,string value)
        {
            if(busy||!ReferenceEquals(projectAtBuild,project)||TopLevel.GetTopLevel(mianban)==null||PendingMode(ip.Instance)!=null)return;
            value=value.Trim();if(value==f.Value)return;
            if(!Stm32PeripheralParameters.Valid(f,value,out var problem)){szzt($"{ip.Instance}.{f.Parameter.Name}：{problem}");return;}
            var a=new Stm32OfficialAction(Stm32OfficialActionKind.IpParameter,ip.Instance,f.Parameter.Name,value);
            try{_=Stm32ActionRules.RenderAction(a);}catch(InvalidOperationException yichang){szzt(yichang.Message);return;}
            if(mianban.FindAncestorOfType<ScrollViewer>() is {} scroll)_restoreParameterScroll=(ip.Instance,scroll.Offset);
            if(!AddActions([a]))return;szzt($"{ip.Instance}.{f.Parameter.Name} = {value}（本地已确认）。");
        }
        void Fill()
        {
            string chaxun=search.Text?.Trim()??"";_canshuSousuo[ip.Instance]=chaxun;
            hangJi.Children.Clear();
            foreach(var fenzu in ziduanJi.Where(f=>Stm32ChineseUi.Matches(chaxun,f.Parameter,f.Value)).GroupBy(f=>f.Parameter.Group))
            {
                var biaoti=new TextBlock{Text=Stm32ChineseUi.Group(fenzu.Key),
                    Foreground=Ui.Accent,FontSize=12,FontWeight=FontWeight.SemiBold,TextWrapping=TextWrapping.Wrap};
                hangJi.Children.Add(new Border{Padding=new Thickness(5,4),Background=Ui.Subtle,Child=biaoti});
                foreach(var f in fenzu)
                {
                    var p=f.Parameter;
                    var hang=new Grid{ColumnDefinitions=new("0.95*,1.3*"),ColumnSpacing=6,Margin=new Thickness(2,1)};
                    var biaoqian=new TextBlock{Text=Stm32ChineseUi.Field(p.Name,p.Label),
                        TextWrapping=TextWrapping.Wrap,FontSize=12,Foreground=Ui.Ink,VerticalAlignment=VerticalAlignment.Center};
                    string tip=p.Name+(p.Label.Length>0&&p.Label!=p.Name?"\n"+p.Label:"")+(f.Value.Length>0?"\n当前原值："+f.Value:"")+(string.IsNullOrWhiteSpace(p.Description)?"":"\n"+p.Description)
                        +(p.Minimum.Length+p.Maximum.Length>0?$"\n{p.Minimum} ～ {p.Maximum} {p.Unit}":"")+(f.Reason.Length>0?"\n"+f.Reason:"");
                    ToolTip.SetTip(biaoqian,tip);hang.Children.Add(biaoqian);Control bianjiqi;
                    if(!f.Editable)
                    {
                        bianjiqi=new TextBlock{Text=string.IsNullOrWhiteSpace(f.Value)?"—":Stm32ChineseUi.Value(f.Value,f.Choices.FirstOrDefault(c=>c.Value==f.Value)?.Label),FontSize=12,Foreground=Ui.Muted,TextWrapping=TextWrapping.Wrap,
                            VerticalAlignment=VerticalAlignment.Center};
                    }
                    else if(p.Choices.Count>0)
                    {
                        var xuanzeXiangJi=f.Choices.ToList();
                        if(f.Recorded&&f.Value.Length!=0&&xuanzeXiangJi.All(x=>x.Value!=f.Value))xuanzeXiangJi.Add(new(f.Value,f.Value+"（当前）",""));
                        var zuhekuang=new ComboBox{ItemsSource=xuanzeXiangJi,SelectedItem=xuanzeXiangJi.FirstOrDefault(x=>x.Value==f.Value),
                            HorizontalAlignment=HorizontalAlignment.Stretch,FontSize=12,MinWidth=0,MinHeight=26,Padding=new Thickness(5,2),
                            PlaceholderText="选择",ItemTemplate=Stm32ChineseUi.EnumTemplate()};
                        zuhekuang.SelectionChanged+=(_,_)=>{if(zuhekuang.SelectedItem is Stm32OfficialChoice c)Submit(f,c.Value);};bianjiqi=zuhekuang;
                    } else {
                        var rongqiKuang=new TextBox{Text=f.Value,FontSize=12,MinWidth=0,MinHeight=26,Padding=new Thickness(5,2),
                            HorizontalAlignment=HorizontalAlignment.Stretch,Watermark=p.Unit.Length==0?"输入并回车":p.Unit};
                        rongqiKuang.KeyDown+=(_,e)=>{if(e.Key==Avalonia.Input.Key.Enter){Submit(f,rongqiKuang.Text??"");e.Handled=true;}
                            else if(e.Key==Avalonia.Input.Key.Escape){rongqiKuang.Text=f.Value;e.Handled=true;}};bianjiqi=rongqiKuang;
                    }
                    PinId(bianjiqi,"Stm32Field-"+ip.Instance+"-"+p.Name);
                    Avalonia.Automation.AutomationProperties.SetName(bianjiqi,ip.Instance+" "+biaoqian.Text);
                    ToolTip.SetTip(bianjiqi,tip);Grid.SetColumn(bianjiqi,1);hang.Children.Add(bianjiqi);hangJi.Children.Add(hang);
                }
            }
            if(hangJi.Children.Count==0)hangJi.Children.Add(Text("没有匹配的可显示参数。"));
        }
        search.TextChanged+=(_,_)=>Fill();Fill();return mianban;
    }

    private static Grid SettingsRow(string caption,Control editor)
    {
        var hang=new Grid {ColumnDefinitions=new("0.95*,1.3*"),ColumnSpacing=6};
        hang.Children.Add(Text(caption));
        Grid.SetColumn(editor,1);hang.Children.Add(editor);return hang;
    }

    private static ComboBox ChoiceBox(IEnumerable<string> source,string hint,string? value=null)
    {
        var zhiJi=source.Where(s=>!string.IsNullOrWhiteSpace(s)).Distinct().ToList();
        return new ComboBox { ItemsSource=zhiJi,SelectedItem=value!=null&&zhiJi.Contains(value)?value:null,
            HorizontalAlignment=HorizontalAlignment.Stretch,PlaceholderText=hint,MinWidth=0,MinHeight=27,
            Padding=new Thickness(5,2),FontSize=12 };
    }

    private static bool OwnRequest(string request,string instance) =>
        request.Equals(instance,StringComparison.OrdinalIgnoreCase)||request.StartsWith(instance+"_",StringComparison.OrdinalIgnoreCase);

    private readonly Dictionary<string,string> _dmaQingqiuXuanze=new(StringComparer.OrdinalIgnoreCase);
    private Control BuildIpDmaTab(Stm32OfficialIp ip)
    {
        var mianban=new StackPanel{Spacing=6};
        if(project==null||device==null)return mianban;
        var captured=project;
        var iocGongcheng=Stm32IocDocument.Parse(string.IsNullOrWhiteSpace(project.VerifiedIoc)?project.InitialIoc:project.VerifiedIoc);
        int.TryParse(iocGongcheng.GetValueOrDefault("Dma.RequestsNb"),out int n);n=Math.Clamp(n,0,512);
        var yifenpeiXiang=Enumerable.Range(0,n).Select(i=>(Name:iocGongcheng.GetValueOrDefault("Dma.Request"+i,""),Index:i)).Where(x=>OwnRequest(x.Name,ip.Instance)).ToList();
        var profiles=device.Peripherals.Where(x=>x.Name is "DMA" or "BDMA" or "GPDMA" or "LPDMA").Select(database.LoadProfile).ToList();
        var yishengmingXiang=profiles.SelectMany(p=>p.Parameters).Where(p=>p.Name=="Request").SelectMany(p=>p.Choices).Select(c=>c.Label.Trim()).Where(x=>OwnRequest(x,ip.Instance))
            .Concat(profiles.SelectMany(p=>p.Modes).Select(m=>m.Name).Where(x=>OwnRequest(x,ip.Instance)));
        var houxuanJi=yishengmingXiang.Concat(yifenpeiXiang.Select(x=>x.Name)).Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(x=>x).ToList();
        if(houxuanJi.Count==0){mianban.Children.Add(Text("此型号的 DMA 描述没有列出该实例的可用请求。"));return mianban;}
        mianban.Children.Add(Text("DMA 请求 / Requests",true));
        var select=PinId(ChoiceBox(houxuanJi,"选择请求",_dmaQingqiuXuanze.GetValueOrDefault(ip.Instance)??yifenpeiXiang.FirstOrDefault().Name),"Stm32DmaRequest-"+ip.Instance);
        foreach(var q in yifenpeiXiang){
            var lane=iocGongcheng.GetValueOrDefault($"Dma.{q.Name}.{q.Index}.Instance","未记录");
            var b=cjan(q.Name+" · "+lane,()=>{select.SelectedItem=q.Name;return Task.CompletedTask;});
            b.Content=new TextBlock{Text=q.Name+" · "+lane,TextWrapping=TextWrapping.Wrap};b.HorizontalAlignment=HorizontalAlignment.Stretch;
            mianban.Children.Add(b);
        }
        mianban.Children.Add(SettingsRow("请求",select));
        var xinxi=new StackPanel{Spacing=5};mianban.Children.Add(xinxi);
        bool Submitting()=>busy||!ReferenceEquals(project,captured)||PendingMode(ip.Instance)!=null||TopLevel.GetTopLevel(mianban)==null;
        bool Commit(Stm32OfficialAction action)
        {
            if(Submitting())return false;
            if(mianban.FindAncestorOfType<ScrollViewer>() is {} scroll)_restoreParameterScroll=(ip.Instance,scroll.Offset);
            return AddActions([action]);
        }
        void Rebuild()
        {
            xinxi.Children.Clear();
            if(select.SelectedItem is not string req){xinxi.Children.Add(Text("从列表选取请求。已分配请求可直接修改通道与允许的参数。"));return;}
            _dmaQingqiuXuanze[ip.Instance]=req;
            var shitu=Stm32NativeAuxiliary.DescribeDma(database,device,iocGongcheng,req);
            if(!shitu.Allocated){
                var add=PinId(cjan("添加请求",()=>{Commit(new(Stm32OfficialActionKind.DmaAdd,req));return Task.CompletedTask;},true),"Stm32DmaAdd");
                add.IsEnabled=shitu.CanAdd;xinxi.Children.Add(add);
            }else{
                var hangWenben=new Grid{ColumnDefinitions=new("*,Auto"),ColumnSpacing=5};
                hangWenben.Children.Add(Text("已配置："+shitu.Lane,true));
                var remove=PinId(cjan("移除",()=>{Commit(new(Stm32OfficialActionKind.DmaDelete,req));return Task.CompletedTask;}),"Stm32DmaRemove");
                remove.IsEnabled=shitu.CanDelete;Grid.SetColumn(remove,1);hangWenben.Children.Add(remove);xinxi.Children.Add(hangWenben);
                var flow=PinId(ChoiceBox(shitu.Lanes,"未确定",shitu.Lane),"Stm32DmaLane-"+req);flow.IsEnabled=shitu.Lanes.Count>1;
                bool rolling=false;
                flow.SelectionChanged+=(_,_)=>{
                    if(rolling||flow.SelectedItem is not string lane||lane==shitu.Lane||Submitting())return;
                    if(!Commit(new(Stm32OfficialActionKind.DmaFlow,req,lane))){rolling=true;flow.SelectedItem=shitu.Lane;rolling=false;}
                };
                xinxi.Children.Add(SettingsRow("通道 / 数据流",flow));
                foreach(var ziduan in shitu.Fields){
                    Control bianjiqi;
                    if(ziduan.Choices.Count<2){
                        var shijiZhi=new TextBlock{Text=string.IsNullOrWhiteSpace(ziduan.Value)?"—":Stm32ChineseUi.Value(ziduan.Value,ziduan.DisplayValue),FontSize=12,Foreground=Ui.Muted,TextWrapping=TextWrapping.Wrap};
                        ToolTip.SetTip(shijiZhi,"当前已记录值，关联规则未完整支持，保留只读。");bianjiqi=shijiZhi;
                    }else{
                        var cb=new ComboBox{ItemsSource=ziduan.Choices,SelectedItem=ziduan.Choices.FirstOrDefault(x=>x.Value==ziduan.Value),HorizontalAlignment=HorizontalAlignment.Stretch,MinWidth=0,MinHeight=27,
                            Padding=new Thickness(5,2),FontSize=12,ItemTemplate=Stm32ChineseUi.EnumTemplate()};
                        bool reverting=false;
                        cb.SelectionChanged+=(_,_)=>{
                            if(reverting||cb.SelectedItem is not Stm32OfficialChoice zhi||zhi.Value==ziduan.Value||Submitting())return;
                            if(!Commit(new(Stm32OfficialActionKind.DmaParameter,req,ziduan.Name,zhi.Value,shitu.Lane))){
                                reverting=true;cb.SelectedItem=ziduan.Choices.FirstOrDefault(x=>x.Value==ziduan.Value);reverting=false;
                            }
                        };
                        bianjiqi=cb;
                    }
                    PinId(bianjiqi,"Stm32DmaField-"+req+"-"+ziduan.Name);var hang=SettingsRow(Stm32ChineseUi.Field(ziduan.Name,ziduan.Label),bianjiqi);ToolTip.SetTip(hang,ziduan.Name+" · "+ziduan.Label+" · "+ziduan.Value);xinxi.Children.Add(hang);
                }
            }
            if(shitu.Note.Length>0)xinxi.Children.Add(new TextBlock{Text=shitu.Note,TextWrapping=TextWrapping.Wrap,FontSize=12,Foreground=Ui.Muted});
            xinxi.Children.Add(new TextBlock{Text="以上原生配置写入 IOC；本机 HAL 源码生成对 DMA 及特殊外设中断仍有限制。",TextWrapping=TextWrapping.Wrap,FontSize=11,Foreground=Ui.Muted});
        }
        select.SelectionChanged+=(_,_)=>Rebuild();Rebuild();
        return mianban;
    }

    private readonly Dictionary<string,string> _nvicChaxun=new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string,int> _nvicYemian=new(StringComparer.OrdinalIgnoreCase);
    private Control BuildIpNvicTab(Stm32OfficialIp ip)
    {
        var mianban=new StackPanel{Spacing=6};
        if(project==null||device==null)return mianban;
        var captured=project;
        var iocGongcheng=Stm32IocDocument.Parse(string.IsNullOrWhiteSpace(project.VerifiedIoc)?project.InitialIoc:project.VerifiedIoc);
        bool global=ip.Name=="NVIC";
        var view=Stm32NativeAuxiliary.DescribeNvic(database,device,iocGongcheng,global?null:ip.Instance);
        bool Commit(Stm32OfficialAction a)
        {
            if(busy||!ReferenceEquals(captured,project)||TopLevel.GetTopLevel(mianban)==null)return false;
            if(mianban.FindAncestorOfType<ScrollViewer>() is {} scroll)_restoreParameterScroll=(ip.Instance,scroll.Offset);
            return AddActions([a]);
        }
        if(global){
            var fenzuJi=view.Groups.ToList();
            if(view.Group.Length!=0&&!fenzuJi.Any(c=>c.Value==view.Group))fenzuJi.Insert(0,new(view.Group,view.Group+"（当前）",""));
            var fenzu=PinId(new ComboBox{ItemsSource=fenzuJi,SelectedItem=fenzuJi.FirstOrDefault(c=>c.Value==view.Group),PlaceholderText="分组未确认",IsEnabled=fenzuJi.Count>1,FontSize=12,HorizontalAlignment=HorizontalAlignment.Stretch,
                ItemTemplate=Stm32ChineseUi.EnumTemplate()},"Stm32NvicPriorityGroup");
            bool rolling=false;fenzu.SelectionChanged+=(_,_)=>{
                if(rolling||fenzu.SelectedItem is not Stm32OfficialChoice c||c.Value==view.Group)return;
                if(!Commit(new(Stm32OfficialActionKind.NvicPriorityGroup,c.Value))){rolling=true;fenzu.SelectedItem=fenzuJi.FirstOrDefault(x=>x.Value==view.Group);rolling=false;}
            };
            mianban.Children.Add(SystemSection("优先级分组 / Priority group",fenzu));
            mianban.Children.Add(new TextBlock{Text="仅列出能够保留已有优先级的分组；SysTick 默认最低优先级会随分组迁移。",FontSize=11,TextWrapping=TextWrapping.Wrap,Foreground=Ui.Muted});
        }else mianban.Children.Add(Text("优先级组："+(view.Group.Length==0?"未确认":view.Group)));
        if(view.Note.Length>0)mianban.Children.Add(Text(view.Note));
        if(view.Items.Count==0){mianban.Children.Add(Text("本型号的 NVIC 描述没有列出该实例的中断。"));return mianban;}
        var xiangmuXiangJi=view.Items.OrderByDescending(x=>x.Recorded).ThenByDescending(x=>x.CanToggle).ThenBy(x=>x.Id).ToList();
        var search=PinId(new TextBox{Watermark="筛选中断名或说明",Text=_nvicChaxun.GetValueOrDefault(ip.Instance)??"",IsVisible=xiangmuXiangJi.Count>5},"Stm32NvicSearch");mianban.Children.Add(search);
        var nav=new StackPanel{Orientation=Orientation.Horizontal,Spacing=6};int daxiao=32,yemian=_nvicYemian.GetValueOrDefault(ip.Instance);
        var shangyiZhi=new Button{Content="上一页"};var xiayiXiang=new Button{Content="下一页"};var counter=Text("");
        nav.Children.Add(shangyiZhi);nav.Children.Add(counter);nav.Children.Add(xiayiXiang);
        var hangJi=new StackPanel{Spacing=5};mianban.Children.Add(nav);mianban.Children.Add(hangJi);
        void Show()
        {
            hangJi.Children.Clear();string q=search.Text?.Trim()??"";_nvicChaxun[ip.Instance]=q;
            var visible=xiangmuXiangJi.Where(x=>x.Id.Contains(q,StringComparison.OrdinalIgnoreCase)||x.Label.Contains(q,StringComparison.OrdinalIgnoreCase)||Stm32ChineseUi.Interrupt(x.Id,x.Label).Contains(q,StringComparison.OrdinalIgnoreCase)).ToList();
            int zongliang=Math.Max(1,(visible.Count+daxiao-1)/daxiao);yemian=Math.Clamp(yemian,0,zongliang-1);_nvicYemian[ip.Instance]=yemian;
            counter.Text=$"{yemian+1} / {zongliang}";shangyiZhi.IsEnabled=yemian>0;xiayiXiang.IsEnabled=yemian+1<zongliang;nav.IsVisible=zongliang>1;
            foreach(var row in visible.Skip(yemian*daxiao).Take(daxiao)){
                var wenben=Stm32ChineseUi.Interrupt(row.Id,row.Label);
                var qiehuanXiang=PinId(new CheckBox{Content=new TextBlock{Text=wenben,TextWrapping=TextWrapping.Wrap},IsChecked=row.Enabled,IsEnabled=row.CanToggle,FontSize=12,MinHeight=25},"Stm32Irq-"+row.Id);
                ToolTip.SetTip(qiehuanXiang,row.Id+"\n"+row.Label+(row.Reason.Length>0?"\n"+row.Reason:""));
                qiehuanXiang.Click+=(_,_)=>{if(!Commit(new(qiehuanXiang.IsChecked==true?Stm32OfficialActionKind.NvicEnable:Stm32OfficialActionKind.NvicDisable,row.Id)))qiehuanXiang.IsChecked=row.Enabled;};
                var cell=new StackPanel{Spacing=2};cell.Children.Add(qiehuanXiang);
                if(row.Enabled){
                    foreach(var (shuomingWenzi,limit,jiuXiang,leibie) in new[]{("抢占优先级",view.PreMaximum,row.Pre,Stm32OfficialActionKind.NvicPriority),("子优先级",view.SubMaximum,row.Sub,Stm32OfficialActionKind.NvicSubpriority)}){
                        Control bianjiqi;
                        if(row.CanEditPriority&&limit is {} zuidaZhi&&zuidaZhi>0){
                            var cb=PinId(ChoiceBox(Enumerable.Range(0,zuidaZhi+1).Select(i=>i.ToString(CultureInfo.InvariantCulture)),"选择",jiuXiang),"Stm32Irq-"+row.Id+"-"+leibie);
                            bool restore=false;
                            cb.SelectionChanged+=(_,_)=>{if(!restore&&cb.SelectedItem is string v&&v!=jiuXiang&&!Commit(new(leibie,row.Id,"",v))){restore=true;cb.SelectedItem=jiuXiang;restore=false;}};
                            bianjiqi=cb;
                        }else bianjiqi=Text(jiuXiang.Length==0?"未记录":jiuXiang+"（只读）");
                        cell.Children.Add(SettingsRow(shuomingWenzi,bianjiqi));
                    }
                }
                hangJi.Children.Add(cell);
            }
            if(visible.Count==0)hangJi.Children.Add(Text("没有匹配的中断。"));
        }
        shangyiZhi.Click+=(_,_)=>{yemian=Math.Max(0,yemian-1);Show();};xiayiXiang.Click+=(_,_)=>{yemian++;Show();};search.TextChanged+=(_,_)=>{yemian=0;Show();};Show();
        return mianban;
    }

    private Action<Stm32OfficialPin>? _inspectAssignedPad;
    private string _quanjuGpioChaxun="";
    private Control BuildIpGpioTab(Stm32OfficialIp ip)
    {
        var mianban=new StackPanel{Spacing=5};
        if(device is null||project is null)return mianban;
        bool global=ip.Name=="GPIO";
        var yingshe=PinAssignments;
        var biaoqianJi=Stm32OfficialPinEditing.Labels(project);
        var yifenpeiXiang=device.Pins.Where(pin=>pin.IsIo&&!pin.IsVirtual&&yingshe.TryGetValue(pin.Name,out var signal)&&
            (global||sfwsxh(ip.Instance,signal)))
            .DistinctBy(pin=>(pin.Name,pin.Position))
            .Select(pin=>(Pin:pin,Signal:ViewSignal(yingshe[pin.Name]),Label:biaoqianJi.GetValueOrDefault(pin.Name)??"")).ToArray();
        mianban.Children.Add(Text(global?"已分配引脚 · 全部外设":"本实例的已分配引脚",true));
        if(yifenpeiXiang.Length==0){mianban.Children.Add(Text("还没有已分配的物理引脚。可在右侧芯片图中选择焊盘。"));return mianban;}
        var filter=PinId(new TextBox{Watermark="按引脚、信号、焊盘号或用户标签筛选",Text=global?_quanjuGpioChaxun:""},"Stm32AssignedPinSearch");
        if(global)mianban.Children.Add(filter);
        var liebiao=new StackPanel{Spacing=2};mianban.Children.Add(liebiao);
        // Large packages can have hundreds of active pads; only build the current page of controls.
        int yemian=0;const int daxiao=24;
        var nav=new StackPanel{Orientation=Orientation.Horizontal,Spacing=4};
        var shangyiZhi=new Button{Content="上一页"};var xiayiXiang=new Button{Content="下一页"};var counter=Text("");
        nav.Children.Add(shangyiZhi);nav.Children.Add(counter);nav.Children.Add(xiayiXiang);mianban.Children.Add(nav);
        void Draw()
        {
            liebiao.Children.Clear();
            var q=filter.Text?.Trim()??"";
            var pipeiJieguoJi=yifenpeiXiang.Where(x=>q.Length==0||x.Pin.DisplayLabel.Contains(q,StringComparison.OrdinalIgnoreCase)||
                x.Pin.Position.Equals(q,StringComparison.OrdinalIgnoreCase)||Stm32ChineseUi.Signal(x.Signal).Contains(q,StringComparison.OrdinalIgnoreCase)||
                x.Label.Contains(q,StringComparison.OrdinalIgnoreCase)).ToArray();
            int pages=Math.Max(1,(pipeiJieguoJi.Length+daxiao-1)/daxiao);yemian=Math.Clamp(yemian,0,pages-1);
            foreach(var (yinjiao,signal,biaoqian) in pipeiJieguoJi.Skip(yemian*daxiao).Take(daxiao))
            {
                var shuomingWenzi=yinjiao.DisplayLabel+" · "+Stm32ChineseUi.Signal(signal)+(biaoqian.Length==0?"":" · "+biaoqian);
                var b=PinId(cjan(shuomingWenzi,()=>{_inspectAssignedPad?.Invoke(yinjiao);return Task.CompletedTask;}),"Stm32AssignedPin-"+yinjiao.Name+"-"+yinjiao.Position);
                b.HorizontalAlignment=HorizontalAlignment.Stretch;b.HorizontalContentAlignment=HorizontalAlignment.Left;
                ToolTip.SetTip(b,shuomingWenzi+" · PAD "+yinjiao.Position);liebiao.Children.Add(b);
            }
            if(pipeiJieguoJi.Length==0)liebiao.Children.Add(Text("没有匹配的引脚。"));
            nav.IsVisible=pages>1;shangyiZhi.IsEnabled=yemian>0;xiayiXiang.IsEnabled=yemian+1<pages;counter.Text=$"{yemian+1} / {pages}";
        }
        filter.TextChanged+=(_,_)=>{if(global)_quanjuGpioChaxun=filter.Text??"";yemian=0;Draw();};
        shangyiZhi.Click+=(_,_)=>{yemian--;Draw();};xiayiXiang.Click+=(_,_)=>{yemian++;Draw();};Draw();return mianban;
    }


    private Stm32OfficialIpProfile? jzgpiopzzl()
    {
        if (device is null) return null;
        var tongyongYinjiao = device.Peripherals.FirstOrDefault(p =>
            string.Equals(p.Name, GpioIpName, StringComparison.OrdinalIgnoreCase));
        return tongyongYinjiao is null ? null : database.LoadProfile(tongyongYinjiao);
    }

}
