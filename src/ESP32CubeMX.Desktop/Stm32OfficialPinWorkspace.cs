using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using ESP32CubeMX.Core;

namespace ESP32CubeMX.Desktop;

internal sealed partial class Stm32OfficialWindow
{
    private const string GpioIpName = "GPIO";
    private const string NoPin = "未分配";
    private readonly Stm32PackageCamera _fengzhuangShituxiangji = new();
    private string _ziyuanChaxun = "", _hanpanChaxun = "";
    private int _inspectorIndex;
    private readonly HashSet<int> _collapsedPeripheralCategories=[];
    private string? _inspectorDeviceId, _xuanzhongWeizhi;

    // Keep the same physical package/search/list controls for ordinary edits in this workspace.
    // On a page, device or project-context change explicitly drop the view.
    private Control? _yinjiaoGongzuoquGen;
    private Stm32OfficialDevice? _yinjiaoGongzuoquQijian;
    private string? _yinjiaoGongzuoquShangxiawen;
    private Action? _shuaxinYinjiaoGongzuoqu;
    private string PinViewContext()=>string.Join("|",projectFile??"",previewOriginalFile??"",project?.Name??"",project?.TrustZoneMode?.ToString()??"",project?.ContextProjectName??"");
    private void sfyjgzq()
    {
        _inspectAssignedPad=null;_shuaxinYinjiaoGongzuoqu=null;_shuaxinPiliangPaiduiShitu=null;_yinjiaoGongzuoquGen=null;_yinjiaoGongzuoquQijian=null;_yinjiaoGongzuoquShangxiawen=null;
    }
    private bool TryReusePinWorkspace()
    {
        if(busy||activePage!="pins"||!ReferenceEquals(pageHost.Content,_yinjiaoGongzuoquGen)||!ReferenceEquals(device,_yinjiaoGongzuoquQijian)||
            _yinjiaoGongzuoquShangxiawen!=PinViewContext()||_shuaxinYinjiaoGongzuoqu is null)return false;
        _shuaxinYinjiaoGongzuoqu();return true;
    }

    private static (int Order,string Label) ResourceCategory(Stm32OfficialIp ip)
    {
        string mingcheng=ip.Name.ToUpperInvariant();
        bool Starts(params string[] values)=>values.Any(v=>mingcheng.StartsWith(v,StringComparison.Ordinal));
        if(Starts("FREERTOS","THREADX","AZURE","USB_DEVICE","USB_HOST","USBX","FATFS","FILEX","LWIP","NETX","TOUCHGFX","MBEDTLS","OPENAMP","PDM2PCM","X-CUBE"))
            return (5,"中间件");
        if(Starts("DMA2D","MDIOS"))return (4,"多媒体 / 存储");
        if(Starts("GPIO","SYS","RCC","PWR","NVIC","DMA","BDMA","MDMA","GPDMA","LPDMA","CORTEX","EXTI","DBG","DEBUG","CACHE","ICACHE","DCACHE","GTZC","SAU","MPU","FLASH","HSEM","BSEC"))
            return (0,"系统核心 / GPIO");
        if(Starts("ADC","DAC","COMP","OPAMP","VREFBUF","DFSDM","DTS","TSC"))return (1,"模拟");
        if(Starts("TIM","LPTIM","HRTIM","RTC","IWDG","WWDG"))return (2,"定时器");
        if(Starts("USART","UART","LPUART","SPI","I2C","I3C","CAN","FDCAN","ETH","USB","UCPD","CEC","IPCC"))return (3,"通信");
        if(Starts("I2S","SAI","LTDC","DSI","DCMI","DMA2D","JPEG","LCD","SDMMC","SDIO","FMC","FSMC","OCTOSPI","QUADSPI","XSPI","OSPI","SPDIF","PSSI","MDIOS"))
            return (4,"多媒体 / 存储");

        return (6,"其他");
    }

    private static T PinId<T>(T control,string id) where T:Control
    {
        Avalonia.Automation.AutomationProperties.SetAutomationId(control,id);
        return control;
    }

    private Control BuildPinConfiguration()
    {
        if (project is null || device is null) return Card(Text("尚未加载芯片。"));
        if (_inspectorDeviceId!=device.Entry.Id)
        {
            _inspectorDeviceId=device.Entry.Id; _quanjuGpioChaxun=""; _ziyuanChaxun=""; _hanpanChaxun=""; _xuanzhongWeizhi=null; _inspectorIndex=0;_collapsedPeripheralCategories.Clear();_canshuSousuo.Clear();_configTabs.Clear();_dmaQingqiuXuanze.Clear();_nvicChaxun.Clear();_nvicYemian.Clear();
        }
        czmssthc();
        var yingshe=PinAssignments;
        bool verifiedView=IsVerified;
        var wuliMingchengjihe=device.Pins.Where(p=>p.IsIo&&!p.IsVirtual).Select(p=>p.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var wuliXinhaojihe=yingshe.Where(k=>wuliMingchengjihe.Contains(k.Key)).Select(k=>k.Value).ToArray();
        var yinjiaoJi=device.Pins;
        string? drawnPin=selectedPin,drawnPosition=_xuanzhongWeizhi,lastResourceState=null;
        IReadOnlyDictionary<string,string>? drawnMap=null;
        IReadOnlyDictionary<string,string> DrawingMap()=>yingshe.Values.Any(x=>x.StartsWith("ADCx_IN",StringComparison.Ordinal))?yingshe.ToDictionary(k=>k.Key,k=>ViewSignal(k.Value),StringComparer.OrdinalIgnoreCase):yingshe;
        Stm32OfficialPin? czxz()=> yinjiaoJi.FirstOrDefault(p=>p.Name==selectedPin&&p.Position==_xuanzhongWeizhi)
            ?? yinjiaoJi.FirstOrDefault(p=>p.Name==selectedPin);
        if(czxz() is null)
        {
            var first=yinjiaoJi.FirstOrDefault(p=>p.IsIo&&yingshe.ContainsKey(p.Name))??yinjiaoJi.FirstOrDefault(p=>p.IsIo);
            selectedPin=first?.Name; _xuanzhongWeizhi=first?.Position;
        }
        var gen=new Grid{ColumnDefinitions=new("0.85*,5,1.65*,5,2.5*"),Margin=new Thickness(0,3,0,0)};
        var resourceViews=new Dictionary<string,(Button Button,IBrush Base)>(StringComparer.OrdinalIgnoreCase);
        var zuoce=new Grid{RowDefinitions=new("Auto,*,Auto"),RowSpacing=9};
        var ziyuanSousuo=PinId(new TextBox{Watermark="搜索外设资源或实例",Text=_ziyuanChaxun},"Stm32ResourceSearch");
        var stats=PinId(Text($"{wuliXinhaojihe.Length} 已分配 / {yinjiaoJi.Count(p=>p.IsIo&&!p.IsVirtual)} 引出 GPIO"),"Stm32ResourceStats");
        var batchHost=new ContentControl{Content=gjplmsmb()};
        zuoce.Children.Add(Stack(Text("目标设备"),Text(device.Entry.ReferenceName,true),
            Text($"{device.Entry.Family} · {device.Entry.Package}"),ziyuanSousuo,batchHost));
        var resources=new StackPanel{Spacing=2}; var resourceScroll=PinId(Scroll(resources),"Stm32ResourceScroll"); Grid.SetRow(resourceScroll,1);zuoce.Children.Add(resourceScroll);
        var statusBox=new Border{Background=Ui.Subtle,Padding=new Thickness(8),Child=stats}; Grid.SetRow(statusBox,2);zuoce.Children.Add(statusBox);
        gen.Children.Add(Card(zuoce));
        void Split(int col)
        {
            var splitter=new GridSplitter{ResizeDirection=GridResizeDirection.Columns, Background=Ui.Page,HorizontalAlignment=HorizontalAlignment.Stretch};
            Grid.SetColumn(splitter,col);gen.Children.Add(splitter);
        }
        Split(1);Split(3);

        var pinHost=new ContentControl();
        var ipHost=new ContentControl();
        var inspector=PinId(new TabControl(),"Stm32PinInspector");
        var yinjiaoBiaoqianye=SmallTab("引脚属性");yinjiaoBiaoqianye.Content=Scroll(pinHost);
        var ipBiaoqianye=SmallTab("外设配置");var ipScroll=Scroll(ipHost);ipBiaoqianye.Content=ipScroll;
        inspector.Items.Add(yinjiaoBiaoqianye);inspector.Items.Add(ipBiaoqianye);
        // Middleware follows the same left resource -> central panel route; do not build an unrelated FreeRTOS editor on every load.
        inspector.SelectedIndex=Math.Clamp(_inspectorIndex,0,inspector.Items.Count-1);
        inspector.SelectionChanged+=(_,_)=>{if(inspector.SelectedIndex>=0)_inspectorIndex=inspector.SelectedIndex;};
        var inspectorCard=Card(inspector);Grid.SetColumn(inspectorCard,2);gen.Children.Add(inspectorCard);

        var preview=new Grid{RowDefinitions=new("Auto,Auto,*,Auto"),RowSpacing=4};
        var head=new Grid{ColumnDefinitions=new("*,195"),ColumnSpacing=8};
        head.Children.Add(Stack(Text(device.Entry.Package,true),Text("物理封装 · 点焊盘设置功能")));
        var search=PinId(new TextBox{Watermark="搜索引脚、信号或标签",Text=_hanpanChaxun,VerticalAlignment=VerticalAlignment.Center},"Stm32PinSearch");
        Grid.SetColumn(search,1);head.Children.Add(search);preview.Children.Add(head);
        var hits=PinId(new ListBox{MaxHeight=125,IsVisible=false},"Stm32PinSearchResults");
        Grid.SetRow(hits,1);preview.Children.Add(hits);
        Stm32OfficialPackageView? fengzhuang=null;
        bool SameMap(IReadOnlyDictionary<string,string>? a,IReadOnlyDictionary<string,string> b)=>a is not null&&a.Count==b.Count&&a.All(k=>b.TryGetValue(k.Key,out var v)&&k.Value==v);
        void sxht()
        {
            var visual=DrawingMap();if(drawnPin==selectedPin&&drawnPosition==_xuanzhongWeizhi&&SameMap(drawnMap,visual))return;
            fengzhuang?.UpdatePins(visual,selectedPin,_xuanzhongWeizhi);drawnMap=visual;drawnPin=selectedPin;drawnPosition=_xuanzhongWeizhi;
        }
        fengzhuang=new Stm32OfficialPackageView(device,DrawingMap(),selectedPin,xdwlhp,camera:_fengzhuangShituxiangji,context:OpenQuickMenu,selectedPosition:_xuanzhongWeizhi);
        Grid.SetRow(fengzhuang,2);preview.Children.Add(fengzhuang);drawnMap=DrawingMap();drawnPin=selectedPin;drawnPosition=_xuanzhongWeizhi;
        var help=Text("单击焊盘选中 · 右击选择功能 · 按住左键或右键拖动 · 滚轮缩放");
        Grid.SetRow(help,3);preview.Children.Add(help);
        var fengzhuangKapian=Card(preview); fengzhuangKapian.ClipToBounds=true;Grid.SetColumn(fengzhuangKapian,4);gen.Children.Add(fengzhuangKapian);

        void xdwlhp(Stm32OfficialPin pin)=>InspectPin(pin,true);
        // The table already identifies the peripheral: do not rebuild it just to inspect a pad.
        _inspectAssignedPad=pin=>InspectPin(pin,false);
        void InspectPin(Stm32OfficialPin pin,bool followOwner)
        {
            if(busy)return; // hover and package camera remain available until confirmation
            selectedPin=pin.Name; _xuanzhongWeizhi=pin.Position; inspector.SelectedIndex=0;
            pinHost.Content=gjyjbjq(pin);
            if(followOwner&&yingshe.TryGetValue(pin.Name,out var xinhao))
            {
                var related=device.Peripherals.FirstOrDefault(ip=>sfwsxh(ip.Instance,xinhao))
                    ?? (xinhao.StartsWith("GPXTI",StringComparison.OrdinalIgnoreCase)||xinhao=="EVENTOUT"?device.Peripherals.FirstOrDefault(ip=>ip.Name=="GPIO"):null);
                if(related is not null)
                {
                    if(selectedIp!=related.Instance){selectedIp=related.Instance;ipHost.Content=gjwsbjq(related.Instance);FillResources();}
                }
            }

            sxht();
        }
        void OpenQuickMenu(Stm32OfficialPin pin,Control anchor)
        {
            if(busy)return;
            selectedPin=pin.Name; _xuanzhongWeizhi=pin.Position; inspector.SelectedIndex=0;
            pinHost.Content=gjyjbjq(pin);
            // Keep the pressed visual alive while the context menu is open.
            if ((!pin.IsIo && pin.Signals.Count==0)||!Stm32OfficialPinAliases.Addressable(device,pin.Name))
            {sxht();szzt("此焊盘只读；可在引脚属性中查看官方名称和说明。");return;}
            if(Stm32OfficialPinEditing.Locked(project,pin.Name)){szzt("该引脚已锁定，请在引脚属性中取消锁定。");return;}
            var dangqianZhi=yingshe.GetValueOrDefault(pin.Name)??"";
            var xuanzeXiangJi=Stm32OfficialPinEditing.Choices(pin,dangqianZhi);
            var menu=new ContextMenu();
            void Append(ItemsControl owner,Stm32PinChoice choice)
            {
                var tiaomu=new MenuItem{Header=choice.Value.Length==0?"取消分配":Stm32ChineseUi.Pin(choice),IsEnabled=Stm32OfficialPinAliases.Addressable(device,pin.Name,choice.Value)&&Stm32OfficialPinEditing.OwnerOf(yingshe,pin.Name,choice) is null};
                tiaomu.Click+=(_,_)=>{if(!Stm32OfficialPinEditing.Same(dangqianZhi,choice.Value))
                    tjyj(pin,choice,Stm32OfficialPinEditing.Parameter(project,pin.Name,"GPIO_Label"),false,[]);
                    else sxht();};
                owner.Items.Add(tiaomu);
            }
            Append(menu,xuanzeXiangJi[0]);
            foreach(var xilie in xuanzeXiangJi.Skip(1).GroupBy(c=>c.Family))
            {
                var fenzhi=new MenuItem{Header=xilie.Key};foreach(var xiangmuXiang in xilie)Append(fenzhi,xiangmuXiang);menu.Items.Add(fenzhi);
            }
            menu.Closed+=(_,_)=>{yingshe=PinAssignments;sxht();};
            menu.Open(anchor);
        }

        void xsws(Stm32OfficialIp ip)
        {
            if(selectedIp is {} shangyiZhi && resourceViews.TryGetValue(shangyiZhi,out var jiuHang))jiuHang.Button.Background=jiuHang.Base;
            selectedIp=ip.Instance;
            if(resourceViews.TryGetValue(selectedIp,out var xuanzhongHang))xuanzhongHang.Button.Background=Brush.Parse("#DDEEF3");
            // Keep the peripheral tab bound to the highlighted resource even when another tab opens.
            ipHost.Content=gjwsbjq(ip.Instance);
            inspector.SelectedIndex=1;
            ipScroll.Offset=default;lastResourceState=ResourceState();
        }
        string ResourceState()=>string.Join(";",device!.Peripherals.Select(ip=>ip.Instance+"="+string.Join(",",ConfirmedModes(ip.Instance))+"|"+
            (wuliXinhaojihe.Any(sig=>sfwsxh(ip.Instance,sig))?"1":"0")+"|"+PendingMode(ip.Instance)))+"#"+selectedIp+"#"+verifiedView;
        void FillResources()
        {
            lastResourceState=ResourceState();
            resourceViews.Clear();resources.Children.Clear();resources.Children.Add(Text("外设资源",true));
            Button? xuanzhongZiyuan=null;
            // Categories are navigation aids based on official IP names, not routing rules.
            var fenzuJi=device.Peripherals.Where(i=>i.Name.Contains(_ziyuanChaxun,StringComparison.OrdinalIgnoreCase)||i.Instance.Contains(_ziyuanChaxun,StringComparison.OrdinalIgnoreCase))
                .GroupBy(ResourceCategory).OrderBy(g=>g.Key.Order);
            foreach(var fenzu in fenzuJi)
            {
                bool collapsed=_collapsedPeripheralCategories.Contains(fenzu.Key.Order)&&string.IsNullOrWhiteSpace(_ziyuanChaxun);
                var category=new StackPanel{Orientation=Orientation.Horizontal,Spacing=5};
                category.Children.Add(new TextBlock{Text=collapsed?"▸":"▾",FontSize=12,Foreground=Ui.Muted});
                category.Children.Add(new TextBlock{Text=fenzu.Key.Label,FontSize=12,FontWeight=FontWeight.SemiBold,Foreground=Ui.Muted});
                var qiehuanXiang=PinId(new Button{Content=category,HorizontalAlignment=HorizontalAlignment.Stretch,
                    HorizontalContentAlignment=HorizontalAlignment.Left,Padding=new Thickness(4,3),MinHeight=25,
                    Margin=new Thickness(0,4,0,0),Background=Ui.Subtle,BorderThickness=new Thickness(0)},"Stm32Category-"+fenzu.Key.Order);
                qiehuanXiang.Click+=(_,_)=>{if(!string.IsNullOrWhiteSpace(_ziyuanChaxun))return;
                    if(!_collapsedPeripheralCategories.Add(fenzu.Key.Order))_collapsedPeripheralCategories.Remove(fenzu.Key.Order);FillResources();};
                resources.Children.Add(qiehuanXiang);
                if(collapsed)continue;
                foreach(var ip in fenzu.OrderBy(i=>i.Name=="GPIO"?0:1).ThenBy(i=>System.Text.RegularExpressions.Regex.Replace(i.Instance,@"\d+",m=>m.Value.PadLeft(5,'0')),StringComparer.OrdinalIgnoreCase))
                {
                var huodongXiang=ConfirmedModes(ip.Instance);
                bool yifenpeiXiang=wuliXinhaojihe.Any(sig=>sfwsxh(ip.Instance,sig));
                bool enabled=huodongXiang.Count>0;
                bool selected=Stm32OfficialPinEditing.Same(ip.Instance,selectedIp);
                var pending=PendingMode(ip.Instance);
                var hang=new Grid{ColumnDefinitions=new("*,Auto")};
                hang.Children.Add(new TextBlock{Text=ip.Name==ip.Instance?ip.Instance:$"{ip.Instance} · {ip.Name}",TextTrimming=TextTrimming.CharacterEllipsis});
                var biaoji=Text(pending is not null?"待":enabled?"●":yifenpeiXiang?"◐":"○");
                var yiyouXiang=enabled?(verifiedView?"本地已确认 ":"当前 IOC 记录（待校验） ")+string.Join(" / ",huodongXiang):yifenpeiXiang?"有已分配引脚，模式待确认":"未启用";
                if(pending is not null)
                {
                    PinId(biaoji,"Stm32ResourcePending-"+ip.Instance);biaoji.Foreground=Brush.Parse("#8A6416");
                    ToolTip.SetTip(biaoji,"待处理："+pending+"（未生效）；现状："+yiyouXiang);
                }
                else ToolTip.SetTip(biaoji,yiyouXiang);
                Grid.SetColumn(biaoji,1);hang.Children.Add(biaoji);
                var b=new Button{Content=hang,HorizontalAlignment=HorizontalAlignment.Stretch, HorizontalContentAlignment=HorizontalAlignment.Stretch,
                    Background=pending is not null?Brush.Parse("#FFF2D5"):selected?Brush.Parse("#DDEEF3"):enabled?Brush.Parse("#E9F5F0"):Brushes.Transparent,
                    BorderThickness=new Thickness(0),Padding=new Thickness(7,3),MinHeight=25};
                PinId(b,"Stm32Resource-"+ip.Instance);
                resourceViews[ip.Instance]=(b,pending is not null?Brush.Parse("#FFF2D5"):enabled?Brush.Parse("#E9F5F0"):Brushes.Transparent);
                b.Click+=(_,_)=>xsws(ip);resources.Children.Add(b);
                if(selected)xuanzhongZiyuan=b;

                }
            }
            // Preserve the selected resource in view when the official transaction rebuilds the page.
            if(xuanzhongZiyuan is {} xuanzhongAnniu)
                Dispatcher.UIThread.Post(()=>{if(TopLevel.GetTopLevel(xuanzhongAnniu) is not null)xuanzhongAnniu.BringIntoView();},DispatcherPriority.Loaded);
        }
        var padHits=new List<Stm32OfficialPin>();
        void pphpjh()
        {
            padHits.Clear();var q=_hanpanChaxun.Trim();
            if(q.Length==0){hits.ItemsSource=null;hits.IsVisible=false;return;}
            var byPin=PinAssignments;
            // Parse the IOC once per search, not once per pad on large BGA packages.
            var biaoqianJi=Stm32OfficialPinEditing.Labels(project);
            padHits.AddRange(yinjiaoJi.Where(p=>p.Name.Contains(q,StringComparison.OrdinalIgnoreCase)||p.Position.Equals(q,StringComparison.OrdinalIgnoreCase)||
                p.Signals.Any(sig=>sig.Name.Contains(q,StringComparison.OrdinalIgnoreCase))||
                Stm32ChineseUi.Signal(byPin.GetValueOrDefault(p.Name)??"").Contains(q,StringComparison.OrdinalIgnoreCase)&&byPin.ContainsKey(p.Name)||
                (byPin.GetValueOrDefault(p.Name)??"").Contains(q,StringComparison.OrdinalIgnoreCase)||
                (biaoqianJi.GetValueOrDefault(p.Name)??"").Contains(q,StringComparison.OrdinalIgnoreCase))
                .OrderBy(p=>p.Name.Equals(q,StringComparison.OrdinalIgnoreCase)?0:p.Name.StartsWith(q,StringComparison.OrdinalIgnoreCase)?1:2));
            hits.ItemsSource=padHits.Select(p=>p.DisplayLabel+(byPin.TryGetValue(p.Name,out var f)?" · "+f:"")).ToArray();hits.IsVisible=padHits.Count>0;
        }
        search.TextChanged+=(_,_)=>{_hanpanChaxun=search.Text??"";pphpjh();};
        search.KeyDown+=(_,e)=>{if(e.Key==Avalonia.Input.Key.Enter&&padHits.Count>0){xdwlhp(padHits[0]);hits.IsVisible=false;e.Handled=true;}
            else if(e.Key==Avalonia.Input.Key.Escape){search.Text="";e.Handled=true;}};
        hits.SelectionChanged+=(_,_)=>{if(hits.SelectedIndex>=0&&hits.SelectedIndex<padHits.Count){xdwlhp(padHits[hits.SelectedIndex]);hits.IsVisible=false;}};
        ziyuanSousuo.TextChanged+=(_,_)=>{_ziyuanChaxun=ziyuanSousuo.Text??"";FillResources();};
        FillResources();
        if(!string.IsNullOrWhiteSpace(selectedIp))ipHost.Content=gjwsbjq(selectedIp);
        else ipHost.Content=Text("在左侧选择外设实例及工作模式；本地校验后立即显示分配引脚，或在这里配置参数、DMA 和 NVIC。");
        pinHost.Content=czxz() is {} selected?gjyjbjq(selected):Text("点击封装图上的焊盘查看属性。");
        // Queuing changes only the resource editor and queue; keep the physical package control
        // attached, camera, search field and user inspection state unchanged until actual readback.
        void RestoreScroll()
        {
            if(_restoreParameterScroll is {} saved&&saved.Instance==selectedIp){
                _restoreParameterScroll=null;
                Dispatcher.UIThread.Post(()=>{if(TopLevel.GetTopLevel(ipScroll)!=null)ipScroll.Offset=saved.Offset;},DispatcherPriority.Loaded);
            }
        }
        void RefreshEditors()
        {
            batchHost.Content=gjplmsmb();
            if(!string.IsNullOrWhiteSpace(selectedIp))ipHost.Content=gjwsbjq(selectedIp);
            else ipHost.Content=Text("在左侧选择外设实例及工作模式；本地校验后立即显示分配引脚，或在这里配置参数、DMA 和 NVIC。");
            pinHost.Content=czxz() is {} selected?gjyjbjq(selected):Text("点击封装图上的焊盘查看属性。");
            inspector.SelectedIndex=Math.Clamp(_inspectorIndex,0,inspector.Items.Count-1);
            RestoreScroll();
        }
        void sxpd()
        {
            batchHost.Content=gjplmsmb();
            if(ResourceState()!=lastResourceState)FillResources();
            if(!string.IsNullOrWhiteSpace(selectedIp))ipHost.Content=gjwsbjq(selectedIp);
        }
        _shuaxinPiliangPaiduiShitu=sxpd;
        _yinjiaoGongzuoquGen=gen;_yinjiaoGongzuoquQijian=device;_yinjiaoGongzuoquShangxiawen=PinViewContext();
        _shuaxinYinjiaoGongzuoqu=() =>
        {
            czmssthc();yingshe=PinAssignments;verifiedView=IsVerified;
            wuliXinhaojihe=yingshe.Where(k=>wuliMingchengjihe.Contains(k.Key)).Select(k=>k.Value).ToArray();
            stats.Text=$"{wuliXinhaojihe.Length} 已分配 / {yinjiaoJi.Count(p=>p.IsIo&&!p.IsVirtual)} 引出 GPIO";
            _shuaxinPiliangPaiduiShitu=sxpd;
            if(ResourceState()!=lastResourceState)FillResources();
            sxht();RefreshEditors();
            if(_hanpanChaxun.Length>0)pphpjh();
        };
        RestoreScroll();
        return gen;
    }
}