using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Layout;
using Avalonia.Media;
using ESP32CubeMX.Core;

namespace ESP32CubeMX.Desktop;

// The configuration forms use the workspace palette and a compact two-column hierarchy.
// UI Moments Leaf Tabs informs the selected-page treatment; controls remain native Avalonia controls.
public sealed partial class MainWindow
{
    private readonly StackPanel powerSettings=new(){Spacing=16}, componentSettings=new(){Spacing=16}, wirelessSettings=new(){Spacing=16}, sdkSettings=new(){Spacing=12}, hardwareDetails=new(){Spacing=12}, resourceSettings=new(){Spacing=12};

    private void hzyjxq()
    {
        hardwareDetails.Children.Clear();var soc=HardwareDatabase.Get(project.Target);var qijian=PackageCatalog.ForProject(project);
        hardwareDetails.Children.Add(Heading($"{qijian.Name} 硬件数据库"));
        hardwareDetails.Children.Add(Sub($"SoC 数据 ESP-IDF {soc.Source} · {soc.Pins.Length} GPIO · {soc.Matrix.Count} Matrix 信号 · {soc.IoMux.Count} IO MUX 定义"));
        hardwareDetails.Children.Add(Sub($"当前封装 {qijian.PackageType} · {qijian.Pins.Count} 焊盘 · {qijian.Source}"));
        hardwareDetails.Children.Add(Button("查阅官方资料",()=>{Ui.OpenUrl(qijian.Documentation.Length>0?qijian.Documentation:ChipCatalog.Get(project.Target).Documentation);return Task.CompletedTask;}));
        var laiyuanJi=new StackPanel{Spacing=6,Children={Heading("资料来源与校验值"),Sub(qijian.HasVerifiedPinout?"封装数据库具有可用引脚映射。":"封装引脚仍待核实。")}};
        foreach(var laiyuan in DatabaseProvenance.Describe(project))
        {
            var link=QuietButton(laiyuan.Name+" ↗",()=>{Ui.OpenUrl(laiyuan.Url);return Task.CompletedTask;});
            var hang=new StackPanel{Spacing=3,Children={link,Sub(laiyuan.Revision+(laiyuan.Sha256.Length>0?" · SHA-256 "+laiyuan.Sha256:""))}};
            laiyuanJi.Children.Add(hang);
        }
        hardwareDetails.Children.Add(new Expander{Header="展开资料来源",Content=Card(laiyuanJi),IsExpanded=false});
        var leibie=Choice(["外设实例","硬件能力 (SOC)","GPIO Matrix","IO MUX","ADC 通道","触摸通道"],"外设实例",240);
        var chaxun=new TextBox{Watermark="能力 / 信号名称",Width=320};
        var liebiao=new ListBox{Height=440};var tishi=Sub("");
        void Render()
        {
            IEnumerable<string> zhiJi=leibie.SelectedIndex switch
            {
                1=>soc.Caps.OrderBy(p=>p.Key).Select(p=>$"{p.Key} = {p.Value}"),
                2=>soc.Matrix.OrderBy(p=>p.Value).Select(p=>$"{p.Key} = {p.Value}"),
                3=>soc.IoMux.OrderBy(p=>p.Key).Select(p=>$"{p.Key} = {p.Value}"),
                4=>soc.Adc.Select(p=>$"ADC{p.Unit} CH{p.Channel} · GPIO{p.Gpio}"),
                5=>soc.Touch.Select(p=>$"Touch CH{p.Channel} · GPIO{p.Gpio}"),
                _=>PeripheralCatalog.Instances(project.Target).Select(p=>$"{p.Key} · {p.Value} 个实例 · {(IdfVersionSupport.TryResolve(project,out var kaifabao,out _)&&PeripheralCatalog.CanGenerate(project.Target,p.Key,kaifabao)?"支持生成":"资料 / SDK 适配待完善")}")
            };
            var filtered=zhiJi.Where(s=>s.Contains(chaxun.Text??"",StringComparison.OrdinalIgnoreCase)).ToArray();liebiao.ItemsSource=filtered;tishi.Text=$"{filtered.Length} 项";
        }
        leibie.SelectionChanged+=(_,_)=>Render();chaxun.TextChanged+=(_,_)=>Render();
        hardwareDetails.Children.Add(new StackPanel{Orientation=Orientation.Horizontal,Spacing=10,Children={leibie,chaxun}});hardwareDetails.Children.Add(tishi);hardwareDetails.Children.Add(liebiao);Render();
    }

    private static TextBox Field(string value,double width=200)=>new(){Text=value,Width=width};
    private static ComboBox Choice(IEnumerable<string> values,string selected,double width=200)=>new(){ItemsSource=values.ToArray(),SelectedItem=selected,Width=width};

    private void hzzy()
    {
        resourceSettings.Children.Clear();
        var soc=HardwareDatabase.Get(project.Target);
        int fenzuJi=soc.Count("GDMA_NUM_GROUPS_MAX"),pairs=soc.Count("GDMA_PAIRS_PER_GROUP_MAX");
        resourceSettings.Children.Add(Heading("DMA 与中断资源"));
        var summary=new StackPanel{Spacing=8,Children={Heading("芯片硬件"),Sub(fenzuJi>0&&pairs>0?$"GDMA 硬件最多 {fenzuJi} 组，每组最多 {pairs} 通道对。":"当前资料未给出统一 GDMA 通道对数量。"),Sub("驱动在初始化时分配 DMA 通道和 CPU 中断。下表列出当前工程的配置需求。")}};
        var demand=ResourceAllocation.GdmaDemand(project);
        if(demand.MaximumPairs>0)
        {
            summary.Children.Add(Sub($"已知通用 DMA 需求估算 · TX {demand.Tx} / RX {demand.Rx}，最多 {demand.MaximumPairs} 对"));
            foreach(var (biaoqian,value) in new[]{("TX",demand.Tx),("RX",demand.Rx)})
            {
                var bar=new ProgressBar{Minimum=0,Maximum=demand.MaximumPairs,Value=Math.Min(value,demand.MaximumPairs),Height=7,Foreground=value>demand.MaximumPairs?Brush.Parse("#D26358"):Accent};
                summary.Children.Add(new Grid{ColumnDefinitions=new("30,*"),ColumnSpacing=8,Children={Sub(biaoqian),bar}});Grid.SetColumn(bar,1);
            }
        }
        var youxianji=new ComboBox{ItemsSource=new[]{0,1,2,3},SelectedItem=project.GpioInterruptPriority,Width=130};
        summary.Children.Add(Labeled("GPIO ISR 优先级 (0 自动)",youxianji));
        summary.Children.Add(Button("应用中断配置",()=>{project.GpioInterruptPriority=youxianji.SelectedItem is int n?n:0;bjybg();Validate();return Task.CompletedTask;}));
        var ziyuanWangge=new Grid{ColumnDefinitions=new("*,*"),ColumnSpacing=14};
        ziyuanWangge.Children.Add(Card(summary));
        var w=project.Watchdog;
        var yiQiyong=new CheckBox{Content="覆盖 SDK 默认看门狗配置",IsChecked=w.Configure};
        var interrupt=new CheckBox{Content="中断看门狗",IsChecked=w.InterruptEnabled};
        var renwu=new CheckBox{Content="任务看门狗（启动时初始化）",IsChecked=w.TaskEnabled};
        var panic=new CheckBox{Content="任务超时时触发 Panic",IsChecked=w.TaskPanic};
        var interruptMs=new NumericUpDown{Value=w.InterruptTimeoutMs,Minimum=10,Maximum=10000,Increment=10,Width=140};
        var taskSeconds=new NumericUpDown{Value=w.TaskTimeoutSeconds,Minimum=1,Maximum=60,Width=140};
        void WatchdogFields(){bool e=yiQiyong.IsChecked==true;interrupt.IsEnabled=renwu.IsEnabled=e;interruptMs.IsEnabled=e&&interrupt.IsChecked==true;taskSeconds.IsEnabled=panic.IsEnabled=e&&renwu.IsChecked==true;}
        yiQiyong.IsCheckedChanged+=(_,_)=>WatchdogFields();interrupt.IsCheckedChanged+=(_,_)=>WatchdogFields();renwu.IsCheckedChanged+=(_,_)=>WatchdogFields();WatchdogFields();
        var watchdogCard=Card(new StackPanel{Spacing=9,Children={Heading("看门狗"),yiQiyong,new WrapPanel{Children={new StackPanel{Spacing=5,Margin=new Thickness(0,0,16,0),Children={interrupt,Labeled("中断超时 (ms)",interruptMs)}},new StackPanel{Spacing=5,Children={renwu,Labeled("任务超时 (s)",taskSeconds)}}}},panic,Button("应用看门狗配置",()=>{w.Configure=yiQiyong.IsChecked==true;w.InterruptEnabled=interrupt.IsChecked==true;w.InterruptTimeoutMs=(int)(interruptMs.Value??300);w.TaskEnabled=renwu.IsChecked==true;w.TaskTimeoutSeconds=(int)(taskSeconds.Value??5);w.TaskPanic=panic.IsChecked==true;bjybg();Validate();return Task.CompletedTask;})}});
        Grid.SetColumn(watchdogCard,1);ziyuanWangge.Children.Add(watchdogCard);resourceSettings.Children.Add(ziyuanWangge);
        var tiaomuJi=ResourceAllocation.Describe(project);
        if(tiaomuJi.Count==0){resourceSettings.Children.Add(Sub("请先配置外设或 GPIO 中断。"));return;}
        Grid Row(string a,string b,string c,string d,bool header=false)
        {
            var wangge=new Grid{ColumnDefinitions=new("140,170,150,*"),ColumnSpacing=12};
            foreach(var (value,suoyin) in new[]{a,b,c,d}.Select((value,index)=>(value,index)))
            {
                var cell=new TextBlock{Text=value,Foreground=header?Muted:Ink,FontWeight=header?FontWeight.SemiBold:FontWeight.Normal,TextWrapping=TextWrapping.Wrap};
                Grid.SetColumn(cell,suoyin);wangge.Children.Add(cell);
            }
            return wangge;
        }
        resourceSettings.Children.Add(Card(Row("外设实例","DMA 需求","中断优先级","缓冲与资源",true)));
        foreach(var tiaomu in tiaomuJi)resourceSettings.Children.Add(Card(Row(tiaomu.Instance,tiaomu.Dma,tiaomu.Interrupt,tiaomu.Detail)));
    }

    private void hzdy()
    {
        powerSettings.Children.Clear();
        var p=project.Power;
        powerSettings.Children.Add(Heading("电源管理与低功耗"));
        var dynamic=new CheckBox{Content="启用动态 CPU 频率调整 (DFS)",IsChecked=p.DynamicFrequency};
        var automatic=new CheckBox{Content="允许自动 Light Sleep / Tickless Idle",IsChecked=p.AutomaticLightSleep};
        var xinpian=ChipCatalog.Get(project.Target);
        var dfsFrequencies=EspClockEngineering.DfsFrequencies(project);
        bool dfsSupported=EspClockEngineering.DfsSupported(project);
        var minFreq=new ComboBox{ItemsSource=dfsFrequencies,SelectedItem=dfsFrequencies.Contains(p.MinimumMHz)?(object)p.MinimumMHz:null,Width=180};
        dynamic.IsEnabled=dfsSupported||p.DynamicFrequency;
        AutomationProperties.SetName(minFreq,"DFS 最低 CPU 频率");
        var sleepMode=Choice(["None","Light","Deep"],p.SleepMode);
        var wakeTime=Field(p.WakeupMicroseconds.ToString());
        var wakeGpio=new ComboBox{ItemsSource=new[]{-1}.Concat(SystemConfiguration.WakePins(project,p.SleepMode)).ToArray(),SelectedItem=p.WakeupGpio,Width=180};
        var level=Choice(["Low","High"],p.WakeOnHigh?"High":"Low");
        var general=new StackPanel{Spacing=12,Children={Heading("运行模式"),dynamic,Labeled("最低 CPU 频率 (MHz)",minFreq),automatic,Heading("应用主动休眠"),Labeled("休眠类型",sleepMode),Labeled("定时唤醒 (μs，0 禁用)",wakeTime),Labeled("唤醒 GPIO (-1 禁用)",wakeGpio),Labeled("GPIO 唤醒电平",level),Sub("生成的 esp32mx_enter_sleep() 由应用程序在允许休眠时调用。")}};
        var ldo=new ComboBox{ItemsSource=new[]{-1,1,2,3,4},SelectedItem=p.MipiLdoChannel,Width=160};var voltage=new NumericUpDown{Value=p.MipiLdoVoltageMv,Minimum=1800,Maximum=3300,Increment=100,Width=160};
        if(xinpian.Target=="esp32p4")
        {
            general.Children.Add(Heading("MIPI DPHY 电源"));general.Children.Add(Labeled("内部 LDO 通道 (-1 外部供电)",ldo));general.Children.Add(Labeled("输出电压 (mV，按开发板原理图)",voltage));
        }
        void Update(){minFreq.IsEnabled=dynamic.IsChecked==true&&dfsSupported;automatic.IsEnabled=dynamic.IsChecked==true&&dfsSupported;wakeTime.IsEnabled=sleepMode.SelectedIndex>0;wakeGpio.IsEnabled=sleepMode.SelectedIndex>0;level.IsEnabled=wakeGpio.IsEnabled&&wakeGpio.SelectedItem is int n&&n>=0;}
        dynamic.IsCheckedChanged+=(_,_)=>Update();sleepMode.SelectionChanged+=(_,_)=>{int shangyiZhi=wakeGpio.SelectedItem is int n?n:-1;var xuanxiang=new[]{-1}.Concat(SystemConfiguration.WakePins(project,sleepMode.SelectedItem?.ToString()??"None")).ToArray();wakeGpio.ItemsSource=xuanxiang;wakeGpio.SelectedItem=xuanxiang.Contains(shangyiZhi)?shangyiZhi:-1;Update();};wakeGpio.SelectionChanged+=(_,_)=>Update();Update();
        general.Children.Add(Button("应用电源配置",()=>
        {
            bool enableDfs=dynamic.IsChecked==true;
            if(!long.TryParse(wakeTime.Text,out long time)){SetStatus("电源参数格式无效。");return Task.CompletedTask;}
            if(enableDfs&&(!dfsSupported||minFreq.SelectedItem is not int minimum||!dfsFrequencies.Contains(minimum)))
            {SetStatus("请选择当前时钟树支持的最低 CPU 频率。");return Task.CompletedTask;}
            p.DynamicFrequency=enableDfs;p.AutomaticLightSleep=enableDfs&&automatic.IsChecked==true;
            if(enableDfs)p.MinimumMHz=(int)minFreq.SelectedItem!;
            p.SleepMode=sleepMode.SelectedItem?.ToString()??"None";p.WakeupMicroseconds=time;p.WakeupGpio=wakeGpio.IsEnabled&&wakeGpio.SelectedItem is int n?n:-1;p.WakeOnHigh=level.SelectedIndex==1;
            if(xinpian.Target=="esp32p4"){p.MipiLdoChannel=ldo.SelectedItem is int l?l:-1;p.MipiLdoVoltageMv=(int)(voltage.Value??2500);}
            bjybg();Validate();return Task.CompletedTask;
        }));
        var huodongXiang=Field(p.ActiveMa.ToString());var sleep=Field(p.SleepMa.ToString());var zhankongbi=Field(p.DutyPercent.ToString());var capacity=Field(p.BatteryMah.ToString());
        var avgText=new TextBlock{FontSize=26,FontWeight=FontWeight.SemiBold,Foreground=Accent};
        var shijianWenben=Sub("");
        void Calculate(){double avg=(p.ActiveMa*p.DutyPercent+p.SleepMa*(100-p.DutyPercent))/100;avgText.Text=$"{avg:F3} mA";shijianWenben.Text=avg>0?$"理想续航约 {p.BatteryMah/avg:F1} 小时 / {p.BatteryMah/avg/24:F1} 天":"平均电流为零";}
        Calculate();
        var estimate=new StackPanel{Spacing=12,Children={Heading("功耗计算"),Sub("按具体供电及实测电流估算。"),Labeled("运行电流 (mA)",huodongXiang),Labeled("休眠电流 (mA)",sleep),Labeled("运行占比 (%)",zhankongbi),Labeled("电池容量 (mAh)",capacity),new Border{Background=Subtle,Padding=new Thickness(18),CornerRadius=new CornerRadius(6),Child=new StackPanel{Spacing=5,Children={Sub("平均电流"),avgText,shijianWenben}}}}};
        estimate.Children.Add(Button("计算并保存",()=>
        {
            if(!double.TryParse(huodongXiang.Text,out var a)||!double.TryParse(sleep.Text,out var s)||!double.TryParse(zhankongbi.Text,out var d)||!double.TryParse(capacity.Text,out var c)||!double.IsFinite(a+s+d+c)||a<0||s<0||d is <0 or >100||c<=0){SetStatus("功耗输入无效。");return Task.CompletedTask;}
            p.ActiveMa=a;p.SleepMa=s;p.DutyPercent=d;p.BatteryMah=c;Calculate();bjybg();Validate();return Task.CompletedTask;
        }));
        var wangge=new Grid{ColumnDefinitions=new("*,*"),ColumnSpacing=16};wangge.Children.Add(Card(general));var youce=Card(estimate);Grid.SetColumn(youce,1);wangge.Children.Add(youce);powerSettings.Children.Add(wangge);
    }

    // Each page reconstruction and user search invalidates superseded network responses.
    private long componentPageRevision;
    private Func<string,string,Task<IReadOnlyList<RegistryComponent>>> componentSearch=
        (query,target)=>ComponentRegistry.SearchAsync(query,target);

    private void hzzj()
    {
        componentSettings.Children.Clear();componentSettings.Children.Add(Heading("ESP Component Registry"));
        long pageRevision=++componentPageRevision,requestRevision=0;
        bool IsCurrent(long revision)=>pageRevision==componentPageRevision&&revision==requestRevision;
        componentSettings.Children.Add(Sub("按命名空间/组件名添加依赖，生成 idf_component.yml，由 ESP-IDF Component Manager 解析和下载。"));
        var mingcheng=Field("",320);mingcheng.Watermark="espressif/组件名称";var banben=Field("*",160);
        var chaxun=Field("",300);chaxun.Watermark="搜索组件名称或功能";
        var zhuangtaiXinxi=Sub($"离线精选 · 当前芯片 {project.Target}");
        var jieguoJi=new ListBox{Height=190};
        // Avalonia clears the selection box while replacing ItemsSource and may render a null item.
        var banbenJi=new ComboBox{Width=180,ItemTemplate=new FuncDataTemplate<RegistryComponent>((item,_)=>new TextBlock{Text=item?.Version??""})};
        AutomationProperties.SetName(jieguoJi,"组件搜索结果");
        AutomationProperties.SetName(banbenJi,"组件可选版本");
        AutomationProperties.SetName(chaxun,"搜索组件名称或功能");
        AutomationProperties.SetName(mingcheng,"组件名称");
        AutomationProperties.SetName(banben,"版本约束");
        var xiangqing=Sub("");var sousuoMubiao=project.Target;
        chaxun.TextChanged+=(_,_)=>{requestRevision++;zhuangtaiXinxi.Text="查询条件已变化，请重新搜索。";};
        void xsjgjh(IReadOnlyList<RegistryComponent> items){jieguoJi.ItemsSource=items;jieguoJi.SelectedIndex=items.Count>0?0:-1;}
        void DisplayVersion(RegistryComponent item)
        {
            mingcheng.Text=item.Name;banben.Text=item.Version;
            xiangqing.Text=$"{item.Name} · {(item.Targets.Length==0?"Registry 未限定芯片":string.Join(" / ",item.Targets))} · ESP-IDF {(item.IdfConstraint.Length==0?"由构建时解析":item.IdfConstraint)}";
        }
        void xzzj()
        {
            if(jieguoJi.SelectedItem is not RegistryComponent xiangmuXiang){banbenJi.ItemsSource=null;xiangqing.Text="";return;}
            banbenJi.ItemsSource=new[]{xiangmuXiang};banbenJi.SelectedIndex=0;DisplayVersion(xiangmuXiang);
        }
        jieguoJi.SelectionChanged+=(_,_)=>{requestRevision++;xzzj();};
        banbenJi.SelectionChanged+=(_,_)=>{requestRevision++;if(banbenJi.SelectedItem is RegistryComponent selected)DisplayVersion(selected);};
        var offline=QuietButton("离线搜索",()=>
        {
            requestRevision++;xsjgjh(ComponentRegistry.SearchOffline(chaxun.Text??"",sousuoMubiao));
            zhuangtaiXinxi.Text="离线精选 · 版本由构建工具解析";return Task.CompletedTask;
        });
        var online=Button("在线搜索",async ()=>
        {
            long ticket=++requestRevision;
            zhuangtaiXinxi.Text="正在查询 Espressif 组件库…";
            try
            {
                var results=await componentSearch(chaxun.Text??"",sousuoMubiao);
                if(!IsCurrent(ticket))return;
                xsjgjh(results);zhuangtaiXinxi.Text=$"在线结果 · {results.Count} 项，已按组件声明过滤目标芯片";
            }
            catch(Exception e){if(IsCurrent(ticket))zhuangtaiXinxi.Text="在线查询失败 · "+e.Message;}
        });
        var fetch=QuietButton("读取可选版本",async ()=>
        {
            if(jieguoJi.SelectedItem is not RegistryComponent selected)return;
            long ticket=++requestRevision;
            zhuangtaiXinxi.Text="正在读取版本…";
            try
            {
                var available=await ComponentRegistry.VersionsAsync(selected.Name,sousuoMubiao);
                if(!IsCurrent(ticket)||!ReferenceEquals(jieguoJi.SelectedItem,selected))return;
                banbenJi.ItemsSource=available;banbenJi.SelectedIndex=available.Count>0?0:-1;
                zhuangtaiXinxi.Text=$"可选版本 · {available.Count} 项";
            }
            catch(Exception e){if(IsCurrent(ticket))zhuangtaiXinxi.Text="读取版本失败 · "+e.Message;}
        });
        var browse=QuietButton("组件详情 ↗",()=>{if(jieguoJi.SelectedItem is RegistryComponent selected)Ui.OpenUrl(selected.Url);return Task.CompletedTask;});
        componentSettings.Children.Add(Card(new StackPanel{Spacing=8,Children={new WrapPanel{Children={chaxun,offline,online}},zhuangtaiXinxi,jieguoJi,new WrapPanel{Children={fetch,banbenJi,browse}},xiangqing}}));
        xsjgjh(ComponentRegistry.SearchOffline("",sousuoMubiao));
        var add=new StackPanel{Orientation=Orientation.Horizontal,Spacing=12,Children={Labeled("组件名称",mingcheng),Labeled("版本约束",banben)}};
        add.Children.Add(Button("添加依赖",()=>
        {
            string dependencyName=mingcheng.Text?.Trim()??"",constraint=banben.Text?.Trim()??"";
            if(!SystemConfiguration.IsValidComponentDependency(dependencyName,constraint)||
                project.Components.Any(c=>string.Equals(c.Name?.Trim(),dependencyName,StringComparison.Ordinal)))
            {SetStatus("请输入唯一且有效的组件名称（namespace/name）和版本约束。");return Task.CompletedTask;}
            project.Components.Add(new(){Name=dependencyName,Version=constraint});bjybg();hzzj();Validate();return Task.CompletedTask;
        }));
        add.Children.Add(Button("浏览组件库",()=>{Ui.OpenUrl("https://components.espressif.com/");return Task.CompletedTask;}));componentSettings.Children.Add(add);
        var presets=new Dictionary<string,string[]>{["MQTT"]=["espressif/mqtt"],["LittleFS"]=["joltwallet/littlefs"],["LVGL"]=["lvgl/lvgl"],["TinyUSB"]=["espressif/esp_tinyusb"],["Zigbee"]=["espressif/esp-zigbee-lib","espressif/esp-zboss-lib"]};
        var preset=Choice(presets.Keys,"MQTT",240);
        componentSettings.Children.Add(new StackPanel{Orientation=Orientation.Horizontal,Spacing=12,Children={preset,QuietButton("添加中间件依赖",()=>{if(preset.SelectedItem is string jian&&presets.TryGetValue(jian,out var dependencies)){foreach(string dependency in dependencies.Where(d=>project.Components.All(c=>c.Name!=d)))project.Components.Add(new(){Name=dependency,Version=jian=="Zigbee"?"~1.6.0":jian=="TinyUSB"?"^2.0.0":"*"});bjybg();hzzj();Validate();}return Task.CompletedTask;})}});
        var nvs=new CheckBox{Content="初始化 NVS 非易失性存储",IsChecked=project.EnableNvs};nvs.IsCheckedChanged+=(_,_)=>{project.EnableNvs=nvs.IsChecked==true;bjybg();Validate();};componentSettings.Children.Add(nvs);
        foreach(var zujian in project.Components.ToArray())
        {
            var v=Field(zujian.Version,180);
            var hang=new Grid{ColumnDefinitions=new("*,200,Auto,Auto"),ColumnSpacing=12};
            hang.Children.Add(new TextBlock{Text=zujian.Name,VerticalAlignment=VerticalAlignment.Center,FontWeight=FontWeight.SemiBold});
            Grid.SetColumn(v,1);hang.Children.Add(v);
            var apply=Button("应用",()=>
            {
                string constraint=v.Text?.Trim()??"";
                if(!SystemConfiguration.IsValidComponentDependency(zujian.Name,constraint))
                {SetStatus("组件名称或版本约束无效。");return Task.CompletedTask;}
                zujian.Version=constraint;v.Text=constraint;bjybg();Validate();return Task.CompletedTask;
            });Grid.SetColumn(apply,2);hang.Children.Add(apply);
            var remove=QuietButton("移除",()=>{project.Components.Remove(zujian);bjybg();hzzj();Validate();return Task.CompletedTask;});Grid.SetColumn(remove,3);hang.Children.Add(remove);componentSettings.Children.Add(Card(hang));
        }
        if(project.Components.Count==0)componentSettings.Children.Add(Sub("当前工程没有额外的组件依赖。"));
    }

    private void hzwxpz()
    {
        wirelessSettings.Children.Clear();wirelessSettings.Children.Add(Heading("无线通信配置"));
        var xinpian=ChipCatalog.Get(project.Target);var w=project.Wireless;
        var wifi=new CheckBox{Content="启用 Wi-Fi",IsChecked=project.EnableWifi,IsEnabled=xinpian.Wifi};
        var moshi=Choice(["STA","AP","APSTA"],w.WifiMode);
        var ssid=Field(w.StaSsid,320);var password=Field(w.StaPassword,320);password.PasswordChar='●';
        var ap=Field(w.ApSsid,320);var apPassword=Field(w.ApPassword,320);apPassword.PasswordChar='●';
        var tongdao=new ComboBox{ItemsSource=Enumerable.Range(1,13).ToArray(),SelectedItem=w.ApChannel,Width=100};
        var maxClients=new ComboBox{ItemsSource=Enumerable.Range(1,8).ToArray(),SelectedItem=w.ApConnections,Width=100};
        var staForm=new StackPanel{Spacing=12,Children={Heading("STA 网络"),Labeled("SSID",ssid),Labeled("密码",password)}};
        var apForm=new StackPanel{Spacing=12,Children={Heading("AP 热点"),Labeled("SSID",ap),Labeled("密码（留空为开放热点）",apPassword),Labeled("信道",tongdao),Labeled("最大连接数",maxClients)}};
        var wifiQukuai=new StackPanel{Spacing=12,Children={wifi,Labeled("工作模式",moshi),staForm,apForm}};
        void Update(){moshi.IsEnabled=wifi.IsChecked==true;staForm.IsVisible=moshi.IsEnabled&&moshi.SelectedIndex is 0 or 2;apForm.IsVisible=moshi.IsEnabled&&moshi.SelectedIndex is 1 or 2;}
        wifi.IsCheckedChanged+=(_,_)=>Update();moshi.SelectionChanged+=(_,_)=>Update();Update();
        var ble=new CheckBox{Content="启用 Bluetooth",IsChecked=project.EnableBluetooth,IsEnabled=xinpian.Bluetooth};
        var btMode=Choice(HardwareDatabase.Get(project.Target).Supports("BT_CLASSIC")?new[]{"BLE","Classic"}:new[]{"BLE"},w.BluetoothMode);
        var btName=Field(w.BluetoothName,320);var advertise=new CheckBox{Content="启用 BLE 广播",IsChecked=w.BleAdvertise};var gatt=new CheckBox{Content="生成自定义 GATT 读写服务",IsChecked=w.BleGattService};
        var serviceUuid=Field(w.BleServiceUuid,360);var characteristicUuid=Field(w.BleCharacteristicUuid,360);
        var bleForm=new StackPanel{Spacing=10,Children={Labeled("协议栈",btMode),Labeled("设备名称",btName),advertise,gatt,Labeled("服务 UUID",serviceUuid),Labeled("特征 UUID",characteristicUuid)}};
        void UpdateBluetooth(){bleForm.IsVisible=ble.IsChecked==true;bool isBle=btMode.SelectedIndex==0;advertise.IsEnabled=gatt.IsEnabled=isBle;serviceUuid.IsEnabled=characteristicUuid.IsEnabled=isBle&&gatt.IsChecked==true;}
        ble.IsCheckedChanged+=(_,_)=>UpdateBluetooth();btMode.SelectionChanged+=(_,_)=>UpdateBluetooth();gatt.IsCheckedChanged+=(_,_)=>UpdateBluetooth();UpdateBluetooth();
        wifiQukuai.Children.Add(ble);wifiQukuai.Children.Add(bleForm);wifiQukuai.Children.Add(Button("应用无线配置",()=>
        {
            project.EnableWifi=wifi.IsChecked==true;project.EnableBluetooth=ble.IsChecked==true;w.WifiMode=moshi.SelectedItem?.ToString()??"STA";w.StaSsid=ssid.Text??"";w.StaPassword=password.Text??"";w.ApSsid=ap.Text??"";w.ApPassword=apPassword.Text??"";w.ApChannel=tongdao.SelectedItem is int ch?ch:1;w.ApConnections=maxClients.SelectedItem is int n?n:4;
            w.BluetoothMode=btMode.SelectedItem?.ToString()??"BLE";w.BluetoothName=btName.Text??"";w.BleAdvertise=advertise.IsChecked==true;w.BleGattService=gatt.IsChecked==true;w.BleServiceUuid=serviceUuid.Text??"";w.BleCharacteristicUuid=characteristicUuid.Text??"";
            bjybg();hzxt();Validate();return Task.CompletedTask;
        }));
        wirelessSettings.Children.Add(Card(wifiQukuai));
        if(HardwareDatabase.Get(project.Target).Supports("IEEE802154"))wirelessSettings.Children.Add(Sub("通过引脚与配置中的无线外设菜单选择 IEEE 802.15.4、Thread 或 Zigbee，具体协议栈取决于芯片及 SDK 版本。"));
    }

    private void DrawRtosObjects()
    {
        tasks.Children.Add(Heading("FreeRTOS 对象"));
        tasks.Children.Add(Button("新增对象",()=>{int i=0;while(project.RtosObjects.Any(r=>r.Name=="object"+i))i++;project.RtosObjects.Add(new(){Name="object"+i});bjybg();hzrw();Validate();return Task.CompletedTask;}));
        foreach(var xiangmuXiang in project.RtosObjects.ToArray())
        {
            var mingcheng=Field(xiangmuXiang.Name,180);var leibie=Choice(SystemConfiguration.RtosKinds,xiangmuXiang.Kind,180);var changdu=Field(xiangmuXiang.Length.ToString(),120);var daxiao=Field(xiangmuXiang.ItemSize.ToString(),120);var chushiZhi=Field(xiangmuXiang.InitialCount.ToString(),120);
            var zhouqi=new NumericUpDown{Value=xiangmuXiang.PeriodMs,Minimum=10,Maximum=100000000,Increment=10,Width=160};
            var reload=new CheckBox{Content="周期自动重载",IsChecked=xiangmuXiang.AutoReload};var qidian=new CheckBox{Content="初始化时启动",IsChecked=xiangmuXiang.StartImmediately};
            var lengthField=Labeled("长度 / 最大计数",changdu);
            var sizeField=Labeled("队列元素字节",daxiao);
            var initialField=Labeled("信号量初始计数",chushiZhi);
            var paiduiZiduanjihe=new StackPanel{Spacing=8,Children={lengthField,sizeField,initialField}};
            var dingshiqiZiduanjihe=new StackPanel{Spacing=8,Children={Labeled("定时周期 (ms)",zhouqi),Sub("实际周期按 SDK tick 向下量化，不足一个 tick 时拒绝。"),reload,qidian}};
            var rongqiKuang=new StackPanel{Spacing=8,Children={Labeled("名称",mingcheng),Labeled("类型",leibie),paiduiZiduanjihe,dingshiqiZiduanjihe}};
            void Update()
            {
                string kind=leibie.SelectedItem?.ToString()??"";
                lengthField.IsVisible=kind is "Queue" or "CountingSemaphore";
                sizeField.IsVisible=kind=="Queue";
                initialField.IsVisible=kind is "BinarySemaphore" or "CountingSemaphore";
                paiduiZiduanjihe.IsVisible=lengthField.IsVisible||sizeField.IsVisible||initialField.IsVisible;
                dingshiqiZiduanjihe.IsVisible=kind=="Timer";
            }
            leibie.SelectionChanged+=(_,_)=>Update();Update();
            rongqiKuang.Children.Add(Button("应用",()=>
            {
                var candidate=new RtosObjectConfig
                {
                    Name=mingcheng.Text??"",Kind=leibie.SelectedItem?.ToString()??"",
                    Length=xiangmuXiang.Length,ItemSize=xiangmuXiang.ItemSize,InitialCount=xiangmuXiang.InitialCount,
                    PeriodMs=xiangmuXiang.PeriodMs,AutoReload=xiangmuXiang.AutoReload,StartImmediately=xiangmuXiang.StartImmediately
                };
                bool Parse(TextBox field,Action<int> setter)
                {if(!int.TryParse(field.Text,out int n))return false;setter(n);return true;}
                if((lengthField.IsVisible&&!Parse(changdu,n=>candidate.Length=n))||
                    (sizeField.IsVisible&&!Parse(daxiao,n=>candidate.ItemSize=n))||
                    (initialField.IsVisible&&!Parse(chushiZhi,n=>candidate.InitialCount=n)))
                {SetStatus("FreeRTOS 对象参数格式无效。");return Task.CompletedTask;}
                if(candidate.Kind=="Timer")
                {
                    candidate.PeriodMs=(int)(zhouqi.Value??0);candidate.AutoReload=reload.IsChecked==true;candidate.StartImmediately=qidian.IsChecked==true;
                }
                var errors=new List<string>();
                SystemConfiguration.ValidateRtosObject(project,candidate,errors.Add);
                if(project.RtosObjects.Any(o=>!ReferenceEquals(o,xiangmuXiang)&&o.Name==candidate.Name))
                    errors.Add("FreeRTOS 对象名称重复。");
                if(errors.Count>0){SetStatus(errors[0]);return Task.CompletedTask;}
                xiangmuXiang.Name=candidate.Name;xiangmuXiang.Kind=candidate.Kind;
                xiangmuXiang.Length=candidate.Length;xiangmuXiang.ItemSize=candidate.ItemSize;xiangmuXiang.InitialCount=candidate.InitialCount;
                xiangmuXiang.PeriodMs=candidate.PeriodMs;xiangmuXiang.AutoReload=candidate.AutoReload;xiangmuXiang.StartImmediately=candidate.StartImmediately;
                bjybg();Validate();return Task.CompletedTask;
            }));
            rongqiKuang.Children.Add(QuietButton("删除",()=>{project.RtosObjects.Remove(xiangmuXiang);bjybg();hzrw();Validate();return Task.CompletedTask;}));tasks.Children.Add(Card(rongqiKuang));
        }
    }

    private void hzzxqj(PeripheralConfig bus,StackPanel parent)
    {
        parent.Children.Add(Heading("总线附加设备"));
        parent.Children.Add(QuietButton("添加设备",()=>
        {
            var yicunchuZhi=project.Peripherals.FirstOrDefault(p=>p.Instance==bus.Instance);
            if(yicunchuZhi is null){yicunchuZhi=bus;project.Peripherals.Add(yicunchuZhi);}
            int i=1;while(yicunchuZhi.Devices.Any(d=>d.Name=="device"+i))i++;
            var device=new BusDeviceConfig{Name="device"+i};
            if(bus.Kind=="SPI")
            {
                int zuidaZhi=Math.Min(4,HardwareDatabase.Get(project.Target).Count("SPI_MAX_CS_NUM"));
                int cs=Enumerable.Range(1,Math.Max(0,zuidaZhi-1)).FirstOrDefault(n=>yicunchuZhi.Devices.All(d=>d.ChipSelect!=n));
                if(cs==0){SetStatus("没有可用的额外 SPI 片选资源。");return Task.CompletedTask;}
                if(!PinAllocator.TryAssign(project,[bus.Instance+"_CS"+cs],out string yuanyin)){SetStatus(yuanyin);return Task.CompletedTask;}
                device.ChipSelect=cs;device.SpeedHz=1000000;
            }
            else
            {
                device.Address=Enumerable.Range(8,112).FirstOrDefault(a=>a!=ConfigValidator.Number(bus,"DeviceAddress",80)&&yicunchuZhi.Devices.All(d=>d.Address!=a));
                if(device.Address==0){SetStatus("没有可用的 I2C 地址。");return Task.CompletedTask;}
            }
            yicunchuZhi.Devices.Add(device);bjybg();hzyjjh();hzws();Validate();return Task.CompletedTask;
        }));
        foreach(var device in bus.Devices.ToArray())
        {
            var mingcheng=Field(device.Name,180);var speed=Field(device.SpeedHz.ToString(),180);var dizhi=Field(device.Address.ToString(),180);var tenBit=new CheckBox{Content="10 位地址",IsChecked=device.TenBitAddress};var moshi=Choice(["0","1","2","3"],device.Mode.ToString(),180);
            var rongqiKuang=new StackPanel{Spacing=8,Children={Labeled("名称",mingcheng),Labeled("时钟频率 (Hz)",speed)}};
            if(bus.Kind=="I2C"){rongqiKuang.Children.Add(Labeled("设备地址（十进制）",dizhi));rongqiKuang.Children.Add(tenBit);}else{rongqiKuang.Children.Add(Sub("片选信号：CS"+device.ChipSelect));rongqiKuang.Children.Add(Labeled("SPI 模式",moshi));}
            rongqiKuang.Children.Add(Button("应用设备参数",()=>{if(!int.TryParse(speed.Text,out int hezi)||!int.TryParse(dizhi.Text,out int addr)){SetStatus("设备参数无效。");return Task.CompletedTask;}device.Name=mingcheng.Text??"";device.SpeedHz=hezi;device.Address=addr;device.TenBitAddress=tenBit.IsChecked==true;device.Mode=moshi.SelectedIndex;bjybg();Validate();return Task.CompletedTask;}));
            rongqiKuang.Children.Add(QuietButton("移除设备",()=>{if(bus.Kind=="SPI"&&project.Pins.Any(p=>p.Function==bus.Instance+"_CS"+device.ChipSelect&&p.Locked)){SetStatus("请先解除片选引脚锁定。");return Task.CompletedTask;}bus.Devices.Remove(device);if(bus.Kind=="SPI")project.Pins.RemoveAll(p=>p.Function==bus.Instance+"_CS"+device.ChipSelect);bjybg();hzyjjh();hzws();Validate();return Task.CompletedTask;}));
            parent.Children.Add(Card(rongqiKuang));
        }
    }

    private void hzkfbsz()
    {
        sdkSettings.Children.Clear();sdkSettings.Children.Add(Heading("SDK 参数浏览器"));
        sdkSettings.Children.Add(Sub("载入本机 ESP-IDF 的 Kconfig 定义。显示选项来源与条件，最终取值由官方构建系统解析。"));
        var filter=new TextBox{Watermark="搜索 CONFIG_ 名称或参数描述",Width=420};
        var liebiao=new ListBox{Height=340};
        var xuanxiang=Array.Empty<KconfigOption>();var filtered=Array.Empty<KconfigOption>();
        var xiangqing=Sub("选择参数查看详情。");var shuliang=Sub("");var zhi=new TextBox{Watermark="y / n / 数值 / 引号字符串",Width=320};
        void Filter(){string chaxun=filter.Text??"";filtered=xuanxiang.Where(o=>o.Name.Contains(chaxun,StringComparison.OrdinalIgnoreCase)||o.Prompt.Contains(chaxun,StringComparison.OrdinalIgnoreCase)).Take(400).ToArray();liebiao.ItemsSource=filtered.Select(o=>$"{o.Name}  ·  {o.Prompt}").ToArray();shuliang.Text=$"已载入 {xuanxiang.Length} 项，显示 {filtered.Length} 项";}
        filter.TextChanged+=(_,_)=>Filter();
        KconfigOption? Selected()=>liebiao.SelectedIndex>=0&&liebiao.SelectedIndex<filtered.Length?filtered[liebiao.SelectedIndex]:null;
        liebiao.SelectionChanged+=(_,_)=>{if(Selected() is not {} selected)return;xiangqing.Text=$"{selected.Name}\n{selected.Prompt}\n类型 {selected.Type} · 默认 {selected.Default}\n依赖 {selected.Dependencies}\n{selected.Source}";zhi.Text=project.Kconfig.GetValueOrDefault(selected.Name,"");};
        var load=Button("载入 SDK 配置",async()=>{var dangqianZhi=project;var kaifabao=dangqianZhi.SdkPath;var mubiao=dangqianZhi.Target;shuliang.Text="正在读取 SDK 配置…";xuanxiang=(await Task.Run(()=>KconfigCatalog.Read(kaifabao,mubiao))).ToArray();if(!ReferenceEquals(dangqianZhi,project))return;Filter();});
        sdkSettings.Children.Add(new StackPanel{Orientation=Orientation.Horizontal,Spacing=12,Children={filter,load}});sdkSettings.Children.Add(shuliang);sdkSettings.Children.Add(liebiao);sdkSettings.Children.Add(xiangqing);sdkSettings.Children.Add(Labeled("覆盖值",zhi));
        sdkSettings.Children.Add(new StackPanel{Orientation=Orientation.Horizontal,Spacing=10,Children={Button("应用参数",()=>{if(Selected() is {} selected){project.Kconfig[selected.Name]=zhi.Text??"";bjybg();Validate();hzxt();}return Task.CompletedTask;}),QuietButton("恢复 SDK 默认",()=>{if(Selected() is {} selected){project.Kconfig.Remove(selected.Name);bjybg();Validate();hzxt();zhi.Text="";}return Task.CompletedTask;})}});
    }
}
