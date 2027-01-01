using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using ESP32CubeMX.Core;
using ESP32CubeMX.Updater;

namespace ESP32CubeMX.Desktop;

public sealed partial class MainWindow : Window
{
    // Workspace hierarchy: physical device is primary, contextual properties secondary, diagnostics tertiary.
    // Palette adapted from Lucian UX/UI Prompt light theme, with an engineering-oriented blue accent.
    private static readonly IBrush Ink = Ui.Ink, Muted = Ui.Muted,
        Accent = Ui.Accent, Panel = Ui.Panel, Edge = Ui.Edge,
        Page = Ui.Page, Subtle = Ui.Subtle;
    private ProjectConfig project = new() { SdkPath = SdkRunner.Discover() ?? "" };
    private string? projectFile;
    private string? _savedProjectFingerprint;
    private bool savingProject,generatingProject;
    private string? generatedDirectory;
    private bool dirty, hasProject, refreshingPreview;
    private readonly ContentControl pageHost = new();
    private Control? workspacePage;
    private int selectedPin = -1;
    private PhysicalPin? selectedPhysical;
    private readonly TextBlock status = new() { Text = "就绪", Foreground = Muted };
    private readonly TextBlock counts = new() { Foreground = Accent };
    private readonly TextBlock targetTitle = new() { FontSize = 20, FontWeight = FontWeight.SemiBold };
    private readonly TextBlock targetInfo = new() { Foreground = Muted, TextWrapping = TextWrapping.Wrap };
    private readonly TextBox search = new() { Watermark = "搜索引脚 / 功能 / 标签" };
    private readonly TextBox _ziyuanSousuo = new() { Watermark = "搜索外设", FontSize=12 };
    private readonly StackPanel pinEditor = new() { Spacing = 9 }, resourceList = new() { Spacing = 4 }, pinTable = new() { Spacing = 0 };
    private readonly PackageDiagram diagram = new();
    private readonly TextBlock _suofangBiaoqian = new() { Text = "适应", Foreground = Muted, VerticalAlignment=VerticalAlignment.Center };
    private readonly TextBlock packageLabel = new(){FontSize=16,FontWeight=FontWeight.SemiBold,Foreground=Ink};
    private readonly TextBlock packageSpec = new(){FontSize=12,Foreground=Muted};
    private readonly TextBlock pinUsage = new(){Foreground=Muted,FontSize=12};
    private readonly ContentControl workspaceBody = new();
    private readonly List<(Button Button,Control Page,IBrush Fill,IBrush Ink,IBrush Active)> workspaceNavigation=[];
    private readonly TabControl inspectorTabs = new(), managerTabs = new(), toolTabs = new();
    private string activeResource="GPIO";
    private string activeInstance="";
    private int activePeripheralSection;
    private readonly TextBox previewCode = new(){AcceptsReturn=true,IsReadOnly=true,FontFamily=new("Cascadia Mono, Consolas"),FontSize=12,TextWrapping=TextWrapping.NoWrap};
    private readonly ComboBox previewFiles = new(){HorizontalAlignment=HorizontalAlignment.Stretch};
    private readonly Dictionary<string,string> previewContents=[];
    private readonly StackPanel peripherals = new() { Spacing = 10 }, clocks = new() { Spacing = 12 }, partitions = new() { Spacing = 10 }, system = new() { Spacing = 10 }, diagnostics = new() { Spacing = 6 };
    private readonly StackPanel tasks = new() { Spacing = 10 };
    private string _shizhongTishi="";
    private bool showDisabledClockBranches;
    private readonly Button generateButton = new() { Content = "生成代码" };
    private Button? undoButton,redoButton;
    private readonly Stack<string> undoHistory=new(),redoHistory=new();
    private string snapshot="",savedSnapshot="";
    public bool IsDirty => hasProject&&(dirty||clockDraft.Count>0||projectFile is null);
    public bool HasProject => hasProject;
    internal string CurrentChipName => ChipCatalog.Get(project.Target).Name;
    internal void OpenCurrentChipDocumentation() => Ui.OpenUrl(ChipCatalog.Get(project.Target).Documentation);
    public event Func<MainWindow, Task>? SettingsRequested;

    public MainWindow()
    {
        Title = "SECubemx";
        Icon = Ui.AppIcon;
        Width = 1500; Height = 900; MinWidth = 1080; MinHeight = 700;
        Background = Page; Foreground = Ink;
        FontFamily = new("Segoe UI Variable Text, Segoe UI, Microsoft YaHei UI");
        search.TextChanged += (_, _) => hzyjjh();
        _ziyuanSousuo.TextChanged += (_,_) => {if(hasProject)hzyjjh();};
        diagram.PinSelected+=xzwlyj;
        diagram.PinMenuRequested+=ShowPinMenu;
        diagram.ZoomChanged+=ratio=>_suofangBiaoqian.Text=$"{ratio*100:F0}%";
        generateButton.Click += async (_, _) => await RunGuarded(Generate);
        bool savingByShortcut=false;
        AddHandler(Avalonia.Input.InputElement.KeyDownEvent,async (_,e)=>{
            if(!hasProject||e.Key!=Avalonia.Input.Key.S||
                (e.KeyModifiers!=Avalonia.Input.KeyModifiers.Control&&e.KeyModifiers!=(Avalonia.Input.KeyModifiers.Control|Avalonia.Input.KeyModifiers.Shift)))return;
            e.Handled=true;
            if(savingByShortcut)return;
            savingByShortcut=true;
            try{await RunGuarded(async()=>{if(e.KeyModifiers.HasFlag(Avalonia.Input.KeyModifiers.Shift))await SaveProjectAsAsync();else await SaveProjectAsync();});}
            finally{savingByShortcut=false;}
        },Avalonia.Interactivity.RoutingStrategies.Tunnel);
        Content = gjbj();
        Closing += async (_, e) =>
        {
            if(closeApproved||(!IsDirty&&!IsAiBusy&&!preparingToClose))return;
            e.Cancel=true;
            if(await PrepareForCloseAsync("退出软件"))CloseAfterPreparation();
        };
        ShowWelcome();
    }

    private Control gjbj()
    {
        var gen = new Grid { RowDefinitions = new("Auto,*,28") };
        gen.Children.Add(gjppl());
        Grid.SetRow(pageHost, 1);
        gen.Children.Add(pageHost);
        workspacePage = gjgzq();
        var dibu = new Grid { ColumnDefinitions = new("*,Auto") };
        dibu.Children.Add(status);
        Grid.SetColumn(counts,1); dibu.Children.Add(counts);
        var footerBorder = new Border { Background = Brush.Parse("#F1F6F8"), BorderBrush=Edge,BorderThickness=new Thickness(0,1,0,0),Padding = new Thickness(10,4), Child = dibu }; Grid.SetRow(footerBorder,2); gen.Children.Add(footerBorder);
        return gen;
    }

    private Control gjppl()
    {
        var brand = new Grid { ColumnDefinitions = new("*,Auto"), ColumnSpacing = 16, Margin = new Thickness(16, 10, 16, 10) };
        var logo = new Border
        {
            Width = 36, Height = 36, CornerRadius = new CornerRadius(9), Background = Brushes.Transparent,
            Child = new Image { Source=Ui.AppBitmap,Stretch=Stretch.Uniform },ClipToBounds=true
        };
        var biaoji = new StackPanel
        {
            Orientation = Orientation.Horizontal, Spacing = 11, VerticalAlignment = VerticalAlignment.Center,
            Children =
            {
                logo,
                new StackPanel
                {
                    Spacing = 1, VerticalAlignment = VerticalAlignment.Center,
                    Children =
                    {
                        new TextBlock { Text = ProductIdentity.DisplayName, FontSize = 16, FontWeight = FontWeight.SemiBold, Foreground = Ink },
                        new TextBlock { Text = "硬件配置工作台", FontSize = 11.5, Foreground = Muted }
                    }
                }
            }
        };
        brand.Children.Add(biaoji);
        var shezhi = Button("设置", () => InvokeAction(SettingsRequested));
        shezhi.Background = Brush.Parse("#EEF5F7"); shezhi.BorderThickness = new Thickness(0); shezhi.Foreground = Ink;
        shezhi.FontSize = 12.5; shezhi.Padding = new Thickness(14, 6); shezhi.MinHeight = 30; shezhi.CornerRadius = new CornerRadius(9);
        shezhi.VerticalAlignment = VerticalAlignment.Center;
        ToolTip.SetTip(shezhi, "软件更新、芯片资料与项目链接");
        // Brand symbols from Simple Icons (CC0), https://simpleicons.org/.
        var links=new StackPanel{Orientation=Orientation.Horizontal,Spacing=8,VerticalAlignment=VerticalAlignment.Center};
        var ai=Button("AI自动配置",OpenAiChatAsync);
        ai.Background=Brush.Parse("#6545B5");ai.Foreground=Brushes.White;ai.BorderThickness=new Thickness(0);
        ai.FontWeight=FontWeight.SemiBold;ai.CornerRadius=new CornerRadius(9);ai.Padding=new Thickness(15,7);
        ToolTip.SetTip(ai,"打开独立的 AI 配置助手");
        links.Children.Add(ai);
        links.Children.Add(RepositoryButton("GitHub",UpdateManager.GitHub,"M12 .297c-6.63 0-12 5.373-12 12 0 5.303 3.438 9.8 8.205 11.385.6.113.82-.258.82-.577 0-.285-.01-1.04-.015-2.04-3.338.724-4.042-1.61-4.042-1.61C4.422 18.07 3.633 17.7 3.633 17.7c-1.087-.744.084-.729.084-.729 1.205.084 1.838 1.236 1.838 1.236 1.07 1.835 2.809 1.305 3.495.998.108-.776.417-1.305.76-1.605-2.665-.3-5.466-1.332-5.466-5.93 0-1.31.465-2.38 1.235-3.22-.135-.303-.54-1.523.105-3.176 0 0 1.005-.322 3.3 1.23.96-.267 1.98-.399 3-.405 1.02.006 2.04.138 3 .405 2.28-1.552 3.285-1.23 3.285-1.23.645 1.653.24 2.873.12 3.176.765.84 1.23 1.91 1.23 3.22 0 4.61-2.805 5.625-5.475 5.92.42.36.81 1.096.81 2.22 0 1.606-.015 2.896-.015 3.286 0 .315.21.69.825.57C20.565 22.092 24 17.592 24 12.297c0-6.627-5.373-12-12-12Z",Brush.Parse("#24292F")));
        links.Children.Add(RepositoryButton("Gitee",UpdateManager.Gitee,"M11.984 0A12 12 0 0 0 0 12a12 12 0 0 0 12 12 12 12 0 0 0 12-12A12 12 0 0 0 12 0a12 12 0 0 0-.016 0zm6.09 5.333c.328 0 .593.266.592.593v1.482a.594.594 0 0 1-.593.592H9.777c-.982 0-1.778.796-1.778 1.778v5.63c0 .327.266.592.593.592h5.63c.982 0 1.778-.796 1.778-1.778v-.296a.593.593 0 0 0-.592-.593h-4.15a.592.592 0 0 1-.592-.592v-1.482a.593.593 0 0 1 .593-.592h6.815c.327 0 .593.265.593.592v3.408a4 4 0 0 1-4 4H5.926a.593.593 0 0 1-.593-.593V9.778a4.444 4.444 0 0 1 4.445-4.444h8.296Z",Brush.Parse("#C71D23")));
        links.Children.Add(shezhi);Grid.SetColumn(links,1);brand.Children.Add(links);
        return new Border { Background = Brush.Parse("#F7FBFC"), BorderBrush = Brush.Parse("#E4EDF0"), BorderThickness = new Thickness(0, 0, 0, 1), Child = brand };
    }

    private Button RepositoryButton(string name,string url,string path,IBrush fill)
    {
        var anniu=QuietButton(name,()=>{Ui.OpenUrl(url);return Task.CompletedTask;});
        anniu.Content=new PathIcon{Data=Geometry.Parse(path),Width=22,Height=22,Foreground=fill};
        anniu.Width=38;anniu.Height=36;anniu.Padding=new Thickness(6);
        anniu.Background=Brushes.Transparent;anniu.HorizontalContentAlignment=HorizontalAlignment.Center;anniu.VerticalContentAlignment=VerticalAlignment.Center;
        AutomationProperties.SetName(anniu,"打开 "+name+" 项目仓库");ToolTip.SetTip(anniu,"打开 "+name+" 项目仓库");return anniu;
    }

    private Control gjgzq()
    {
        var shitu = new Grid { RowDefinitions = new("Auto,Auto,*") };
        var gongjulan=new Grid{ColumnDefinitions=new("*,Auto"),ColumnSpacing=16};
        var bar = new WrapPanel { Orientation = Orientation.Horizontal };
        void Tool(Control c) { c.Margin = new Thickness(0,0,6,0); bar.Children.Add(c); }
        Tool(QuietButton("工程中心", ReturnToCenterAsync));Tool(QuietButton("＋ 新建", xjgc));Tool(QuietButton("打开", Open));
        Tool(QuietButton("保存", SaveProjectAsync));Tool(QuietButton("另存为…", SaveProjectAsAsync));
        Tool(QuietButton("从嘉立创更新配置", UpdateFromEasyEdaAsync));Tool(QuietButton("从快照更新配置", UpdateFromSchematicSnapshotAsync));
        Tool(QuietButton("生成到新目录…",()=>GenerateProjectCoreAsync(true)));
        undoButton=QuietButton("撤销",()=>{hfls(undoHistory,redoHistory);return Task.CompletedTask;});redoButton=QuietButton("重做",()=>{hfls(redoHistory,undoHistory);return Task.CompletedTask;});Tool(undoButton);Tool(redoButton);
        gongjulan.Children.Add(bar);
        generateButton.Background=Accent;generateButton.Foreground=Brushes.White;generateButton.Padding=new Thickness(16,7);generateButton.FontWeight=FontWeight.SemiBold;generateButton.CornerRadius=new CornerRadius(8);
        Grid.SetColumn(generateButton,1);gongjulan.Children.Add(generateButton);
        shitu.Children.Add(new Border{Background=Panel,Padding=new Thickness(12,8),BorderBrush=Edge,BorderThickness=new Thickness(0,0,0,1),Child=gongjulan});

        var navigation=new Grid{ColumnDefinitions=new("*,*,*,*,*,*,*"),ColumnSpacing=7,Margin=new Thickness(10,8,10,8)};
        void tjym(string title,Control page,bool violet,string tip)
        {
            int suoyin=workspaceNavigation.Count;
            var button=new Button{Content=title,MinHeight=42,Padding=new Thickness(8,8),CornerRadius=new CornerRadius(6),BorderThickness=new Thickness(0),FontSize=14,FontWeight=FontWeight.SemiBold,HorizontalAlignment=HorizontalAlignment.Stretch,HorizontalContentAlignment=HorizontalAlignment.Center,VerticalContentAlignment=VerticalAlignment.Center};
            workspaceNavigation.Add((button,page,Brush.Parse(violet?"#EEE8FB":"#E2EDFA"),Brush.Parse(violet?"#5A389B":"#23558B"),Brush.Parse(violet?"#6944AE":"#2662A8")));
            button.Click+=(_,_)=>xzgzq(suoyin);ToolTip.SetTip(button,tip);AutomationProperties.SetName(button,title);
            Grid.SetColumn(button,suoyin);navigation.Children.Add(button);
        }
        tjym("引脚与配置",gjyjym(),false,"分配 GPIO、选择外设和设置 FreeRTOS");
        tjym("时钟配置",PageCard(clocks),false,"CPU 与外设时钟源");
        managerTabs.Items.Add(Tab("工程设置",PageCard(system)));
        managerTabs.Items.Add(Tab("Flash 分区",PageCard(partitions)));
        managerTabs.Items.Add(Tab("代码预览",gjylym()));
        managerTabs.Items.Add(Tab("SDK 配置", PageCard(sdkSettings)));
        managerTabs.Items.Add(Tab("无线通信", PageCard(wirelessSettings)));
        managerTabs.SelectionChanged+=(_,e)=>{if(ReferenceEquals(e.Source,managerTabs)&&managerTabs.SelectedIndex==2)sxyl();};
        tjym("工程管理",managerTabs,true,"工程设置、分区、代码预览、SDK 和无线通信");
        toolTabs.Items.Add(Tab("引脚总览",PageCard(pinTable)));
        toolTabs.Items.Add(Tab("配置检查",PageCard(diagnostics)));
        toolTabs.Items.Add(Tab("芯片数据库",PageCard(hardwareDetails)));
        toolTabs.Items.Add(Tab("DMA 与中断",PageCard(resourceSettings)));
        toolTabs.SelectionChanged+=(_,e)=>{if(ReferenceEquals(e.Source,toolTabs)&&toolTabs.SelectedIndex==3&&hasProject)hzzy();};
        tjym("工具",toolTabs,true,"引脚总览、配置检查、芯片数据库、DMA 与中断");
        tjym("电源配置",PageCard(powerSettings),false,"低功耗与唤醒设置");
        tjym("组件管理",PageCard(componentSettings),true,"组件库和中间件依赖");
        tjym("开发与验证",gjgcgzq(),true,"器件手册、板级驱动、AI 业务固件、编译、软件仿真、迁移和时序分析");
        Grid.SetRow(navigation,1);shitu.Children.Add(navigation);
        workspaceBody.Margin=new Thickness(8,0,8,5);Grid.SetRow(workspaceBody,2);shitu.Children.Add(workspaceBody);
        xzgzq(0);
        return shitu;
    }

    private void xzgzq(int index)
    {
        for(int xunhuanSuoyin=0;xunhuanSuoyin<workspaceNavigation.Count;xunhuanSuoyin++)
        {
            var tiaomu=workspaceNavigation[xunhuanSuoyin];bool yiXuanxiang=xunhuanSuoyin==index;
            tiaomu.Button.Background=yiXuanxiang?tiaomu.Active:tiaomu.Fill;
            tiaomu.Button.Foreground=yiXuanxiang?Brushes.White:tiaomu.Ink;
            tiaomu.Button.FontWeight=yiXuanxiang?FontWeight.Bold:FontWeight.SemiBold;
        }
        workspaceBody.Content=workspaceNavigation[index].Page;
        if(!hasProject)return;
        if(index==1)hzsz();
        if(index==2&&managerTabs.SelectedIndex==2)sxyl();
        if(index==3&&toolTabs.SelectedIndex==3)hzzy();
        if(index==4)hzdy();
        if(index==6)DrawEngineeringPage();
    }

    private void ShowWelcome()
    {
        ClearEspClockComparison();
        hasProject = false;
        dirty = false;
        projectFile = null;
        _savedProjectFingerprint=null;
        generatedDirectory = null;
        selectedPin = -1;
        selectedPhysical = null;
        counts.Text = "";
        Title = "SECubemx";
        var yemian = new WelcomePage();
        yemian.NewRequested += () => _ = RunGuarded(xjgc);
        yemian.OpenRequested += () => _ = RunGuarded(Open);
        yemian.ImportRequested += () => _ = RunGuarded(ImportFromEasyEdaAsync);
        yemian.ImportFileRequested += () => _ = RunGuarded(ybdrkzwj);
        yemian.NewStm32Requested += () => _ = RunGuarded(()=>OpenStm32Async());
        yemian.OpenStm32Requested += () => _ = RunGuarded(OpenStm32FromPickerAsync);
        yemian.RecentRequested += jilu => _ = RunGuarded(()=>OpenRecentAsync(jilu));
        yemian.ClearRecentRequested += () => _ = RunGuarded(async()=>{
            if(!await ConfirmAsync("清空最近工程记录","仅清除本机最近工程列表，不会删除任何工程文件。"))return;
            if(RecentProjectStore.Default.Clear())yemian.RefreshRecent();else SetStatus("无法清除最近工程记录。");
        });
        pageHost.Content = yemian;
        SetStatus("就绪");
    }

    private void xsxpxzq(bool restorePrevious=false)
    {
        hasProject = false;
        counts.Text = "";
        Title = "SECubemx — 新建工程";
        var yemian = new ChipPickerPage();
        yemian.BackRequested += () =>
        {
            if(!restorePrevious){ShowWelcome();return;}
            // Selecting a new target is provisional: cancel returns to the same active
            // configuration, unsaved draft and undo/redo history.
            hasProject=true;
            pageHost.Content=workspacePage;
            Title=$"SECubemx — {project.Name}{(dirty?" *":"")}";
            Validate();
            SetStatus("已返回原工程");
        };
        yemian.StartRequested += selection =>
        {
            var xinpian = ChipCatalog.Get(selection.Target);
            var peizhi = new ProjectConfig
            {
                Name = "MyESP32Project",
                Target = selection.Target,
                PackageId = selection.PackageId,
                Framework = selection.Framework,
                CpuFrequencyMHz = xinpian.CpuFrequenciesMHz.Max(),
                SdkPath = selection.SdkPath
            };
            qdgcpz(peizhi);
        };
        pageHost.Content = yemian;
        SetStatus("选择芯片和封装");
    }

    private void qdgcpz(ProjectConfig config)
    {
        ClearEspClockComparison();
        project=config;
        yyxzccq(PackageCatalog.ForProject(project));
        projectFile=null;
        _savedProjectFingerprint=null;
        generatedDirectory=null;
        selectedPin=-1;
        selectedPhysical=null;
        dirty=false;
        activeResource="GPIO";
        activeInstance="";
        xsgzq();
        SetStatus("已新建工程");
    }

    private void xsgzq()
    {
        hasProject = true;
        _shizhongTishi="";clockDraft.Clear();showDisabledClockBranches=false;
        pageHost.Content = workspacePage;
        xzgzq(0);
        Title = $"SECubemx — {project.Name}";
        sxqb();
        undoHistory.Clear();redoHistory.Clear();snapshot=xlhgc();savedSnapshot=snapshot;gxlsan();
    }

    private Control gjyjym()
    {
        var wangge = new Grid { ColumnDefinitions = new("224,5,320,5,*"), ColumnSpacing = 0, Margin = new Thickness(0,3,0,0) };
        var overview = new Grid{RowDefinitions=new("Auto,*,Auto"),RowSpacing=14};
        var details=new StackPanel{Spacing=7,Children={Sub("目标设备"),targetTitle,targetInfo,_ziyuanSousuo}};
        overview.Children.Add(details);var liebiao=Scroll(resourceList);Grid.SetRow(liebiao,1);overview.Children.Add(liebiao);
        var stats=new Border{Background=Subtle,Padding=new Thickness(8),CornerRadius=new CornerRadius(3),Child=pinUsage};
        Grid.SetRow(stats,2);overview.Children.Add(stats);wangge.Children.Add(Card(overview));
        var splitter1=new GridSplitter{ResizeDirection=GridResizeDirection.Columns,Background=Page,HorizontalAlignment=HorizontalAlignment.Stretch};Grid.SetColumn(splitter1,1);wangge.Children.Add(splitter1);
        inspectorTabs.Items.Add(Tab("引脚属性",Scroll(pinEditor)));
        inspectorTabs.Items.Add(Tab("外设配置",Scroll(peripherals)));
        inspectorTabs.Items.Add(Tab("FreeRTOS",Scroll(tasks)));
        var youce=Card(inspectorTabs);youce.Padding=new Thickness(8);Grid.SetColumn(youce,2);wangge.Children.Add(youce);
        var splitter2=new GridSplitter{ResizeDirection=GridResizeDirection.Columns,Background=Page,HorizontalAlignment=HorizontalAlignment.Stretch};Grid.SetColumn(splitter2,3);wangge.Children.Add(splitter2);
        var center=new Grid{RowDefinitions=new("Auto,*,Auto"),RowSpacing=0};
        var biaoti=new Grid{ColumnDefinitions=new("*,Auto"),ColumnSpacing=15,Margin=new Thickness(14,10,14,10)};
        biaoti.Children.Add(new StackPanel{Spacing=3,Children={packageLabel,packageSpec}});search.Width=200;Grid.SetColumn(search,1);biaoti.Children.Add(search);center.Children.Add(biaoti);
        Grid.SetRow(diagram,1);center.Children.Add(diagram);
        var bottom=new Grid{ColumnDefinitions=new("*,Auto"),Margin=new Thickness(12,8),ColumnSpacing=8};
        var legend=new WrapPanel();
        foreach(var (biaoqian,yanse) in new[]{("空闲","#B9C5D2"),("电源","#E9C574"),("GPIO","#55B8A2"),("IO MUX","#467CD8"),("Matrix","#A35DB9"),("专用","#9D80D9"),("驱动路由","#7798EC"),("保留","#B79A70")})
            legend.Children.Add(LegendSwatch(biaoqian,yanse));
        bottom.Children.Add(legend);
        var zoom=new StackPanel{Orientation=Orientation.Horizontal,Spacing=4,Children={QuietButton("−",()=>{diagram.ZoomBy(1/1.2);return Task.CompletedTask;}),_suofangBiaoqian,QuietButton("+",()=>{diagram.ZoomBy(1.2);return Task.CompletedTask;}),QuietButton("适应",()=>{diagram.ResetView();return Task.CompletedTask;})}};
        Grid.SetColumn(zoom,1);bottom.Children.Add(zoom);Grid.SetRow(bottom,2);center.Children.Add(bottom);
        var centerCard=new Border{Background=Panel,BorderBrush=Edge,BorderThickness=new Thickness(1),CornerRadius=new CornerRadius(3),ClipToBounds=true,Child=center};
        Grid.SetColumn(centerCard,4);wangge.Children.Add(centerCard);
        return wangge;
    }

    private void yyxzccq(DevicePackage package)
    {
        if(package.IntegratedFlashMb>0)project.FlashSizeMb=package.IntegratedFlashMb;
        if(package.IntegratedPsramMb>0)project.EnablePsram=true;
        if(package.OctalMemoryRequired)project.OctalMemory=true;
    }

    private void xzwlyj(PhysicalPin pin)
    {
        selectedPhysical=pin;selectedPin=pin.Gpio??-1;
        diagram.SetProject(project,selectedPhysical,search.Text??"");
        inspectorTabs.SelectedIndex=0;bjyj();
    }

    private void ShowPinMenu(PhysicalPin physical)
    {
        if(!physical.IsExposedGpio||physical.Gpio is not int tongyongYinjiao)return;
        var yinjiao=ChipCatalog.Get(project.Target).Pins.FirstOrDefault(p=>p.Number==tongyongYinjiao);
        if(yinjiao is null||yinjiao.Reserved||ConfigValidator.IsMemoryReserved(project,tongyongYinjiao))return;
        var jiuXiang=project.Pins.FirstOrDefault(p=>p.Pin==tongyongYinjiao);
        if(jiuXiang?.Locked==true){SetStatus("该引脚已锁定，请先取消锁定。");return;}
        var menu=new ContextMenu();
        void Assign(string? function)
        {
            project.Pins.RemoveAll(p=>p.Pin==tongyongYinjiao);
            if(function is not null)
            {
                project.Pins.Add(new(){Pin=tongyongYinjiao,Function=function,Label=jiuXiang?.Label??"",PullUp=jiuXiang?.PullUp==true&&!function.StartsWith("ADC"),PullDown=jiuXiang?.PullDown==true&&!function.StartsWith("ADC")});
            }
            bjybg();hzyjjh();bjyj();hzws();Validate();
        }
        var clear=new MenuItem{Header="取消分配"};clear.Click+=(_,_)=>Assign(null);menu.Items.Add(clear);
        foreach(var xilie in yinjiao.Functions.GroupBy(f=>System.Text.RegularExpressions.Regex.Replace(f.Split('_')[0],@"\d+$","")))
        {
            var fenzu=new MenuItem{Header=xilie.Key};
            foreach(var xinhao in xilie)
            {
                var tiaomu=new MenuItem{Header=xinhao,IsEnabled=xinhao.StartsWith("GPIO_")||project.Pins.All(p=>p.Pin==tongyongYinjiao||p.Function!=xinhao)};
                tiaomu.Click+=(_,_)=>Assign(xinhao);fenzu.Items.Add(tiaomu);
            }
            menu.Items.Add(fenzu);
        }
        menu.Open(diagram);
    }

    private void sxqb()
    {
        var xinpian = ChipCatalog.Get(project.Target);
        targetTitle.Text = xinpian.Name; targetInfo.Text = $"{xinpian.Description}\n{xinpian.CoreCount} 核心 · {project.CpuFrequencyMHz} MHz";
        xzcsyj();
        hzyjjh(); bjyj(); hzws(); hzsz(); hzfq(); hzxt(); hzrw(); Validate();
        hzdy();hzzj();hzwxpz();hzkfbsz();hzyjxq();hzzy();
    }

    private void xzcsyj()
    {
        if(selectedPhysical is not null)return;
        var xinpian=ChipCatalog.Get(project.Target);
        selectedPhysical=PackageCatalog.ForProject(project).Pins.FirstOrDefault(p=>p.IsExposedGpio&&project.Pins.Any(a=>a.Pin==p.Gpio))??
            PackageCatalog.ForProject(project).Pins.FirstOrDefault(p=>p.IsExposedGpio&&xinpian.Pins.Any(c=>c.Number==p.Gpio&&!c.Reserved&&!c.Note.Contains("启动")));
        selectedPin=selectedPhysical?.Gpio??-1;
    }

    private void hzyjjh()
    {
        var chip = ChipCatalog.Get(project.Target);
        var fengzhuang=PackageCatalog.ForProject(project);
        packageLabel.Text=fengzhuang.ToString();
        var geometry=fengzhuang.Geometry;
        packageSpec.Text=$"{geometry.WidthMm:0.##} × {geometry.HeightMm:0.##} mm · 间距 {geometry.PitchMm:0.##} mm · {(fengzhuang.HasVerifiedPinout?"顶视图":"官方封装，功能待核实")}";
        pinUsage.Text=$"{project.Pins.Count} 已分配 / {fengzhuang.Pins.Count(p=>p.IsExposedGpio)} 引出 GPIO";
        if(selectedPhysical?.Gpio!=selectedPin)selectedPhysical=fengzhuang.Pins.FirstOrDefault(p=>p.Gpio==selectedPin);
        diagram.SetProject(project,selectedPhysical,search.Text??"");
        resourceList.Children.Clear();
        resourceList.Children.Add(Heading("外设资源"));
        resourceList.Children.Add(QuietButton("自动分配全部外设",PreviewPinReassignmentAsync));
        var dingyiJi=PeripheralCatalog.Instances(chip.Target).Keys.Where(k=>k!="DMA").Select(k=>PeripheralCatalog.Definitions[k]);
        var families=new[]{("系统",new[]{"GPIO","FreeRTOS"}),("无线",new[]{chip.Wifi?"Wi-Fi":"",chip.Bluetooth?"Bluetooth":""}.Where(p=>p.Length>0).ToArray())}
            .Concat(dingyiJi.GroupBy(d=>d.Category).Select(g=>(g.Key,g.Select(d=>d.Kind).ToArray())));
        foreach(var xilie in families.GroupBy(f=>f.Item1).Select(g=>(g.Key,g.SelectMany(f=>f.Item2).ToArray())))
        {
            string[] filtered=xilie.Item2.Where(r=>r.Contains(_ziyuanSousuo.Text??"",StringComparison.OrdinalIgnoreCase)||
                (PeripheralCatalog.Definitions.TryGetValue(r,out var d)&&d.Mode.Contains(_ziyuanSousuo.Text??"",StringComparison.OrdinalIgnoreCase))).ToArray();
            if(filtered.Length==0)continue;
            resourceList.Children.Add(new TextBlock{Text=xilie.Item1,FontSize=11,Foreground=Muted,Margin=new Thickness(4,11,0,2)});
            foreach(var resource in filtered)
            {
                bool yiQiyong=resource switch{"Wi-Fi"=>project.EnableWifi,"Bluetooth"=>project.EnableBluetooth,"FreeRTOS"=>project.Tasks.Count>0||project.RtosObjects.Count>0,_=>project.Pins.Any(p=>p.Function.StartsWith(resource))||project.Peripherals.Any(p=>p.Instance.StartsWith(resource))};
                bool keyongXiang=!PeripheralCatalog.Definitions.ContainsKey(resource)||IdfVersionSupport.TryResolve(project,out var kaifabao,out _)&&PeripheralCatalog.CanGenerate(project.Target,resource,kaifabao);
                var hang=new Grid{ColumnDefinitions=new("*,Auto")};
                hang.Children.Add(new TextBlock{Text=resource,FontSize=13,VerticalAlignment=VerticalAlignment.Center,Foreground=yiQiyong?Accent:keyongXiang?Ink:Muted,FontWeight=yiQiyong?FontWeight.SemiBold:FontWeight.Normal});
                var zhuangtai=new TextBlock{Text=yiQiyong?"●":keyongXiang?"○":"—",Foreground=yiQiyong?Brush.Parse("#268D78"):Muted,VerticalAlignment=VerticalAlignment.Center};Grid.SetColumn(zhuangtai,1);hang.Children.Add(zhuangtai);
                var anniu=new Button{Content=hang,HorizontalAlignment=HorizontalAlignment.Stretch,HorizontalContentAlignment=HorizontalAlignment.Stretch,Background=resource==activeResource?Brush.Parse("#DDEEF3"):yiQiyong?Brush.Parse("#E9F5F0"):Brushes.Transparent,BorderThickness=new Thickness(0),Padding=new Thickness(7,3),MinHeight=25,CornerRadius=new CornerRadius(2)};
                anniu.Click+=(_,_)=>{if(activeResource!=resource){activeInstance="";activePeripheralSection=0;}activeResource=resource; if(resource is "Wi-Fi" or "Bluetooth"){managerTabs.SelectedIndex=4;xzgzq(2);}else if(resource=="FreeRTOS")inspectorTabs.SelectedIndex=2;else if(resource=="GPIO")inspectorTabs.SelectedIndex=0;else{inspectorTabs.SelectedIndex=1;hzws();}hzyjjh();};
                if(!keyongXiang)ToolTip.SetTip(anniu,"芯片具备该资源，当前配置或 SDK 的生成适配待完善");
                resourceList.Children.Add(anniu);
            }
        }
        hzyjbg(fengzhuang);
    }

    private void hzyjbg(DevicePackage package)
    {
        pinTable.Children.Clear();
        var biaoti=new Grid{ColumnDefinitions=new("*,Auto"),Margin=new Thickness(0,0,0,12)};
        biaoti.Children.Add(new StackPanel{Spacing=4,Children={Heading("物理引脚清单"),Sub(package.ToString())}});
        var export=Button("导出 CSV",ExportPinout);Grid.SetColumn(export,1);biaoti.Children.Add(export);pinTable.Children.Add(biaoti);
        pinTable.Children.Add(TableRow(["焊盘","引脚名称","GPIO","分配信号","路由 / 类别","中心坐标 mm"],true));
        foreach(var yinjiao in package.Pins)
        {
            var fenpei=project.Pins.FirstOrDefault(p=>p.Pin==yinjiao.Gpio);
            var land=package.GetPadGeometry(yinjiao);
            var luyou=fenpei is null?null:PinRouting.Describe(project,fenpei.Pin,fenpei.Function);
            var hang=TableRow([yinjiao.Number.ToString(),yinjiao.Name,yinjiao.Gpio?.ToString()??"—",fenpei?.Function??"—",luyou?.Label??PhysicalCategory(yinjiao),$"{land.Xmm:0.###}, {land.Ymm:0.###}"],false);
            if(luyou is not null)ToolTip.SetTip(hang,luyou.Detail);
            hang.Background=yinjiao.Number%2==0?Subtle:Panel;
            hang.PointerPressed+=(_,_)=>{xzwlyj(yinjiao);xzgzq(0);};
            pinTable.Children.Add(hang);
        }
    }

    private static string PhysicalCategory(PhysicalPin pin)=>pin.Category switch
    {
        "Power"=>"电源 / 地","NC"=>"未连接","RF"=>"射频","Enable"=>"使能 / 复位","Dedicated"=>"专用信号","Unknown"=>"引脚功能待核实",_=>"GPIO"
    };

    private static Border TableRow(string[] columns,bool header)
    {
        var wangge=new Grid{ColumnDefinitions=new("70,1.25*,80,1.6*,1*,1.2*"),ColumnSpacing=9};
        for(int suoyin=0;suoyin<columns.Length;suoyin++)
        {
            var ziduan=new TextBlock{Text=columns[suoyin],FontSize=12,Foreground=header?Muted:Ink,FontWeight=header?FontWeight.SemiBold:FontWeight.Normal,TextTrimming=TextTrimming.CharacterEllipsis,VerticalAlignment=VerticalAlignment.Center};
            Grid.SetColumn(ziduan,suoyin);wangge.Children.Add(ziduan);
        }
        return new Border{Background=header?Brush.Parse("#E8EDF5"):Panel,BorderBrush=Edge,BorderThickness=new Thickness(0,0,0,1),Padding=new Thickness(10,8),Child=wangge};
    }

    private async Task<string?> ExportPinout()
    {
        var wenjian=await StorageProvider.SaveFilePickerAsync(new(){Title="导出物理引脚清单",SuggestedFileName=project.Name+"-pinout.csv",DefaultExtension="csv",FileTypeChoices=[new("CSV"){Patterns=["*.csv"]}]});
        if(wenjian?.TryGetLocalPath() is not string lujing)return null;
        string Csv(string value)=>"\""+value.Replace("\"","\"\"")+"\"";
        var hangJi=new List<string>{"Pad,Name,GPIO,Function,Label,Category,Route,X_mm,Y_mm,LandWidth_mm,LandHeight_mm"};
        var fengzhuang=PackageCatalog.ForProject(project);
        foreach(var yinjiao in fengzhuang.Pins)
        {
            var fenpei=project.Pins.FirstOrDefault(p=>p.Pin==yinjiao.Gpio);
            var land=fengzhuang.GetPadGeometry(yinjiao);
            hangJi.Add(FormattableString.Invariant($"{yinjiao.Number},{Csv(yinjiao.Name)},{yinjiao.Gpio},{Csv(fenpei?.Function??"")},{Csv(fenpei?.Label??"")},{yinjiao.Category},{Csv(fenpei is null?"":PinRouting.Describe(project,fenpei.Pin,fenpei.Function).Label)},{land.Xmm},{land.Ymm},{land.WidthMm},{land.HeightMm}"));
        }
        File.WriteAllLines(lujing,hangJi,new System.Text.UTF8Encoding(true));SetStatus("引脚清单已导出");return lujing;
    }

    private void bjyj()
    {
        pinEditor.Children.Clear(); pinEditor.Children.Add(Heading("引脚属性"));
        if(selectedPhysical is null)
        {
            pinEditor.Children.Add(new Border{Background=Subtle,CornerRadius=new CornerRadius(8),Padding=new Thickness(16),Child=new StackPanel{Spacing=9,Children={new TextBlock{Text="选择物理焊盘",FontSize=16,FontWeight=FontWeight.SemiBold,Foreground=Ink},Sub("点击封装图上的引脚，查看物理编号、GPIO 能力及可用外设信号。")}}});
            return;
        }
        pinEditor.Children.Add(new Border{Background=Brush.Parse("#E2EFF2"),CornerRadius=new CornerRadius(3),Padding=new Thickness(12),Child=new StackPanel{Spacing=5,Children={Sub($"PAD {selectedPhysical.Number}  ·  {PhysicalCategory(selectedPhysical)}"),new TextBlock{Text=selectedPhysical.Name,FontSize=22,Foreground=Accent,FontWeight=FontWeight.SemiBold}}}});
        if(!selectedPhysical.IsExposedGpio){pinEditor.Children.Add(Sub("当前焊盘是固定资源，无法作为通用 GPIO 配置。"));return;}
        var yinjiao = ChipCatalog.Get(project.Target).Pins.FirstOrDefault(p => p.Number == selectedPin);
        if (yinjiao is null) { pinEditor.Children.Add(Sub("选择一个引脚开始配置。")); return; }
        pinEditor.Children.Add(Sub($"{yinjiao.Name}  ·  {(yinjiao.CanOutput?"输入 / 输出":"仅输入")}  ·  {(yinjiao.HasPull?"内部上下拉":"无内部上下拉")}"));
        string[] mux=HardwareDatabase.Get(project.Target).IoMux.Keys.Where(k=>k.StartsWith("FUNC_GPIO"+yinjiao.Number+"_",StringComparison.Ordinal)||k.StartsWith("FUNC_"+selectedPhysical.Name+"_",StringComparison.Ordinal)).Select(k=>k[5..]).Distinct().ToArray();
        if(mux.Length>0)pinEditor.Children.Add(Sub("IO MUX · "+string.Join(" / ",mux)));
        if(yinjiao.Note.Length>0)pinEditor.Children.Add(new Border{Background=Brush.Parse("#FFF4D9"),CornerRadius=new CornerRadius(6),Padding=new Thickness(10),Child=new TextBlock{Text=yinjiao.Note,Foreground=Brush.Parse("#865C1E"),TextWrapping=TextWrapping.Wrap}});
        if (yinjiao.Reserved || ConfigValidator.IsMemoryReserved(project,yinjiao.Number)) { pinEditor.Children.Add(Sub("当前配置已将此引脚保留。")); return; }
        var yiyouXiang = project.Pins.FirstOrDefault(p => p.Pin == yinjiao.Number);
        var xuanzeXiang = new ComboBox { ItemsSource = new[] { "未分配" }.Concat(yinjiao.Functions).ToArray(), SelectedItem = yiyouXiang?.Function ?? "未分配", HorizontalAlignment = HorizontalAlignment.Stretch };
        var biaoqian = new TextBox { Text = yiyouXiang?.Label ?? "", Watermark = "自定义信号名称" };
        var up = new CheckBox { Content = "内部上拉", IsChecked = yiyouXiang?.PullUp ?? false, IsEnabled = yinjiao.HasPull };
        var down = new CheckBox { Content = "内部下拉", IsChecked = yiyouXiang?.PullDown ?? false, IsEnabled = yinjiao.HasPull };
        var suodingXiang = new CheckBox { Content = "锁定引脚", IsChecked = yiyouXiang?.Locked ?? false };
        var chushiZhi = new CheckBox{Content="初始高电平",IsChecked=yiyouXiang?.InitialHigh??false,IsEnabled=yinjiao.CanOutput};
        var drive = new ComboBox{ItemsSource=new[]{"默认","0","1","2","3"},SelectedIndex=(yiyouXiang?.DriveStrength??-1)+1,IsEnabled=yinjiao.CanOutput,HorizontalAlignment=HorizontalAlignment.Stretch};
        var interrupt = new ComboBox{ItemsSource=new[]{"Both","Rising","Falling","Low","High"},SelectedItem=yiyouXiang?.InterruptMode??"Both",HorizontalAlignment=HorizontalAlignment.Stretch};
        var youxianji=new ComboBox{ItemsSource=new[]{"自动","Level 1","Level 2","Level 3"},SelectedIndex=Math.Clamp(project.GpioInterruptPriority,0,3),HorizontalAlignment=HorizontalAlignment.Stretch};
        var hold = new CheckBox{Content="保持引脚电平",IsChecked=yiyouXiang?.Hold??false};
        pinEditor.Children.Add(Labeled("功能",xuanzeXiang)); pinEditor.Children.Add(Labeled("信号标签",biaoqian));
        var pullOptions=new WrapPanel{Children={up,down}};pinEditor.Children.Add(pullOptions);pinEditor.Children.Add(suodingXiang);
        var qudongZiduan=Labeled("驱动强度",drive);var zhongduanZiduan=Labeled("中断触发方式",interrupt);
        var youxianjiZiduan=Labeled("GPIO ISR 优先级（所有 GPIO 共用）",youxianji);
        pinEditor.Children.Add(chushiZhi);pinEditor.Children.Add(qudongZiduan);pinEditor.Children.Add(zhongduanZiduan);pinEditor.Children.Add(youxianjiZiduan);pinEditor.Children.Add(hold);
        void gxyjzdjh(){string selected=xuanzeXiang.SelectedItem?.ToString()??"";bool gpioShuchu=selected is "GPIO_Output" or "GPIO_OpenDrain" or "GPIO_InputOutput" or "GPIO_RTC_Output" or "GPIO_RTC_OpenDrain" or "GPIO_RTC_InputOutput";chushiZhi.IsEnabled=chushiZhi.IsVisible=gpioShuchu&&yinjiao.CanOutput;drive.IsEnabled=qudongZiduan.IsVisible=gpioShuchu&&yinjiao.CanOutput;interrupt.IsEnabled=zhongduanZiduan.IsVisible=youxianjiZiduan.IsVisible=selected=="GPIO_Interrupt";hold.IsEnabled=hold.IsVisible=selected.StartsWith("GPIO_");pullOptions.IsVisible=yinjiao.HasPull&&!DedicatedPinFunctions.IsDedicated(selected)&&!selected.StartsWith("ADC")&&!selected.StartsWith("DAC")&&!selected.StartsWith("Touch");}
        var routeInfo=Sub("");pinEditor.Children.Insert(4,routeInfo);
        void gxly(){string selected=xuanzeXiang.SelectedItem?.ToString()??"未分配";var luyou=selected=="未分配"?null:PinRouting.Describe(project,yinjiao.Number,selected);routeInfo.Text=luyou is null?"":$"{luyou.Label} · {luyou.Detail}";routeInfo.IsVisible=luyou is not null;}
        xuanzeXiang.SelectionChanged+=(_,_)=>{gxyjzdjh();gxly();};gxyjzdjh();gxly();
        var apply=Button("应用引脚配置", () =>
        {
            if (yiyouXiang?.Locked == true && suodingXiang.IsChecked == true && xuanzeXiang.SelectedItem?.ToString() != yiyouXiang.Function) { SetStatus("请先取消当前引脚的锁定。"); return Task.CompletedTask; }
            project.Pins.RemoveAll(p => p.Pin == yinjiao.Number);
            if (xuanzeXiang.SelectedItem?.ToString() is string gongneng && gongneng != "未分配")
                project.Pins.Add(new() { Pin = yinjiao.Number, Function = gongneng, Label = biaoqian.Text ?? "", PullUp = pullOptions.IsVisible&&up.IsChecked == true, PullDown = pullOptions.IsVisible&&down.IsChecked == true, Locked = suodingXiang.IsChecked == true, InitialHigh=chushiZhi.IsEnabled&&chushiZhi.IsChecked==true,DriveStrength=drive.IsEnabled?drive.SelectedIndex-1:-1,InterruptMode=interrupt.SelectedItem?.ToString()??"Both",Hold=hold.IsEnabled&&hold.IsChecked==true });
            if(youxianjiZiduan.IsVisible)project.GpioInterruptPriority=youxianji.SelectedIndex;
            bjybg(); hzyjjh(); bjyj(); hzws(); Validate(); return Task.CompletedTask;
        });
        apply.Background=Accent;apply.Foreground=Brushes.White;apply.HorizontalAlignment=HorizontalAlignment.Stretch;
        apply.HorizontalContentAlignment=HorizontalAlignment.Center;pinEditor.Children.Add(apply);
    }

    private void hzws()
    {
        peripherals.Children.Clear();
        var xinpian = ChipCatalog.Get(project.Target);
        string[] shiliJi=PeripheralCatalog.Names(xinpian.Target,activeResource);
        peripherals.Children.Add(Heading("模式与参数"));
        if(shiliJi.Length==0){peripherals.Children.Add(Sub("从左侧资源树选择一个外设。"));return;}
        if(!shiliJi.Contains(activeInstance))activeInstance=shiliJi[0];
        string shili=activeInstance;
        string kind=System.Text.RegularExpressions.Regex.Replace(shili,@"\d+$","");
        var jiegouMoshi=PeripheralCatalog.Definitions[kind];
        var picker=new ComboBox{ItemsSource=shiliJi,SelectedItem=shili,HorizontalAlignment=HorizontalAlignment.Stretch};
        picker.SelectionChanged+=(_,_)=>{if(picker.SelectedItem is string mingcheng&&mingcheng!=activeInstance){activeInstance=mingcheng;hzws();}};
        peripherals.Children.Add(Labeled("外设实例",picker));
        var xiangmuXiang=ConfigValidator.EffectivePeripherals(project).FirstOrDefault(p=>p.Instance==shili);
        bool yiQiyong=xiangmuXiang is not null;
        bool yizhichiXiang=IdfVersionSupport.TryResolve(project,out var peizhiZiliao,out _)&&PeripheralCatalog.CanGenerate(project.Target,kind,peizhiZiliao);
        if(!yizhichiXiang&&!yiQiyong)
        {
            peripherals.Children.Add(Heading(jiegouMoshi.Mode));
            peripherals.Children.Add(Sub("硬件数据库已识别该外设。所选 SDK 的配置及代码生成适配尚待完成。"));
            peripherals.Children.Add(Button("查阅官方资料",()=>{Ui.OpenUrl(xinpian.Documentation);return Task.CompletedTask;}));return;
        }
        var moshi=new ComboBox{ItemsSource=new[]{"停用",jiegouMoshi.Mode},SelectedIndex=yiQiyong?1:0,HorizontalAlignment=HorizontalAlignment.Stretch};
        moshi.SelectionChanged+=async(_,_)=>await RunGuarded(async()=>
        {
            if(moshi.SelectedIndex==(yiQiyong?1:0))return;
            if(moshi.SelectedIndex==0)
            {
                if(project.Pins.Any(p=>p.Function.StartsWith(shili+"_")&&p.Locked)){SetStatus("存在锁定引脚。");moshi.SelectedIndex=1;return;}
                if(!await ConfirmAsync("停用外设",$"清除 {shili} 的引脚及参数？")){moshi.SelectedIndex=1;return;}
                project.Pins.RemoveAll(p=>p.Function.StartsWith(shili+"_"));project.Peripherals.RemoveAll(p=>p.Instance==shili);
            }
            else
            {
                string[] bixu=kind is "ADC" or "Touch"?xinpian.Pins.SelectMany(p=>p.Functions).Where(f=>f.StartsWith(shili+"_")&&ConfigValidator.SuggestPin(project,f).HasValue).Distinct().Take(1).ToArray():PeripheralCatalog.RequiredSignals(new(){Kind=kind,Instance=shili}).ToArray();
                if(kind is "ADC" or "Touch" && bixu.Length==0){SetStatus("没有空闲模拟输入通道。");moshi.SelectedIndex=0;return;}
                if(!PinAllocator.TryAssign(project,bixu,out var reason)){SetStatus(reason);moshi.SelectedIndex=0;return;}
                project.Peripherals.Add(new(){Kind=kind,Instance=shili});
            }
            bjybg();hzyjjh();hzws();Validate();
        });
        peripherals.Children.Add(Labeled("工作模式",moshi));
        if(!yiQiyong)return;
        var general=new StackPanel{Spacing=9};
        var zhijieCunchuqiFangwen=new StackPanel{Spacing=9};
        var interrupts=new StackPanel{Spacing=9};
        var xinhaoJi=new StackPanel{Spacing=9};
        var shiyongLiang=ResourceAllocation.Describe(project).FirstOrDefault(r=>r.Instance==shili);
        zhijieCunchuqiFangwen.Children.Add(ResourceSection("DMA 资源",shiyongLiang?.Dma??"—",shiyongLiang?.Detail??""));
        interrupts.Children.Add(ResourceSection("中断资源",shiyongLiang?.Interrupt??"驱动管理",""));
        bool uartDmaKeyong=kind=="UART"&&PeripheralCatalog.SupportsUartDma(project);
        if(kind=="UART")zhijieCunchuqiFangwen.Children.Add(Sub(uartDmaKeyong?"UHCI 自动分配共享的 TX/RX DMA 通道，选择所需方向即可生成接口。串口 DMA 与蓝牙、RS485 半双工互斥。":"UART DMA 需要芯片支持 UHCI，并选择 ESP-IDF 5.5 或更高版本。"));
        string[] laiyuanJi=ClockCatalog.Options(project,kind).ToArray();
        var laiyuanXuanzeqi=new ComboBox{ItemsSource=new[]{"SDK 自动选择"}.Concat(laiyuanJi).ToArray(),SelectedItem=xiangmuXiang!.ClockSource.Length>0?xiangmuXiang.ClockSource:"SDK 自动选择",HorizontalAlignment=HorizontalAlignment.Stretch};
        if(laiyuanJi.Length>0)general.Children.Add(Labeled("外设时钟源",laiyuanXuanzeqi));
        var editors=new List<(string Key,Func<string> Read)>();
        var uartDmaZiduanjihe=new List<Control>();
        var uartBufferFields=new List<Control>();
        ComboBox? uartDmaMode=null,uartYouxianji=null;
        foreach(var parameter in jiegouMoshi.Parameters)
        {
            int value=ConfigValidator.Number(xiangmuXiang!,parameter.Key,parameter.Default);
            var mianban=parameter.Key=="InterruptPriority"?interrupts:sfdmacs(kind,parameter.Key)?zhijieCunchuqiFangwen:general;
            Control field;
            if(kind=="UART"&&parameter.Key=="DmaMode")
            {
                uartDmaMode=new ComboBox{ItemsSource=uartDmaKeyong?new[]{"关闭","发送 TX","接收 RX","发送与接收 TX/RX"}:new[]{"关闭"},SelectedIndex=uartDmaKeyong?Math.Clamp(value,0,3):0,IsEnabled=uartDmaKeyong,HorizontalAlignment=HorizontalAlignment.Stretch};
                editors.Add((parameter.Key,()=>uartDmaMode.SelectedIndex.ToString()));
                field=Labeled("DMA 传输方向",uartDmaMode);
            }
            else if(parameter.Key=="InterruptPriority")
            {
                var priority=new ComboBox{ItemsSource=new[]{"自动","Level 1","Level 2","Level 3"},SelectedIndex=Math.Clamp(value,0,3),HorizontalAlignment=HorizontalAlignment.Stretch};
                if(kind=="UART")uartYouxianji=priority;
                editors.Add((parameter.Key,()=>kind=="UART"&&uartDmaMode?.SelectedIndex>0?"0":priority.SelectedIndex.ToString()));
                field=Labeled("中断优先级",priority);
            }
            else if(kind=="UART"&&parameter.Key=="DmaRxEnd")
            {
                var ending=new ComboBox{ItemsSource=new[]{"空闲结束 Idle","Break 结束","固定长度"},SelectedIndex=Math.Clamp(value,0,2),HorizontalAlignment=HorizontalAlignment.Stretch};
                editors.Add((parameter.Key,()=>ending.SelectedIndex.ToString()));
                field=Labeled("接收结束条件",ending);
            }
            else if(kind=="UART"&&parameter.Key=="DmaBurstSize")
            {
                var burst=new ComboBox{ItemsSource=new[]{0,4,8,16,32},SelectedItem=value,HorizontalAlignment=HorizontalAlignment.Stretch};
                if(burst.SelectedIndex<0)burst.SelectedItem=32;
                editors.Add((parameter.Key,()=>burst.SelectedItem?.ToString()??"32"));
                field=Labeled("DMA 突发大小 (B，0 禁用)",burst);
            }
            else if(parameter.Minimum==0&&parameter.Maximum==1&&parameter.Key!="Role")
            {
                var toggle=new CheckBox{Content=parameter.Label,IsChecked=value==1};
                if(parameter.Key=="Dma"&&kind is "RMTTX" or "RMTRX"&&HardwareDatabase.Get(project.Target).Count("RMT_SUPPORT_DMA")==0)
                {
                    toggle.IsEnabled=value==1;
                    ToolTip.SetTip(toggle,"当前芯片不支持 RMT DMA。");
                }
                editors.Add((parameter.Key,()=>toggle.IsChecked==true?"1":"0"));field=toggle;
            }
            else if(parameter.Key=="Role")
            {
                var role=new ComboBox{ItemsSource=new[]{"主机 Master","从机 Slave"},SelectedIndex=Math.Clamp(value,0,1),HorizontalAlignment=HorizontalAlignment.Stretch};
                editors.Add((parameter.Key,()=>role.SelectedIndex.ToString()));field=Labeled("工作角色",role);
            }
            else
            {
                var box=new NumericUpDown{Value=value,Minimum=parameter.Minimum,Maximum=parameter.Maximum,Increment=1,FormatString="0",HorizontalAlignment=HorizontalAlignment.Stretch};
                editors.Add((parameter.Key,()=>box.Value?.ToString("0",System.Globalization.CultureInfo.InvariantCulture)??""));field=Labeled(parameter.Label,box);
            }
            mianban.Children.Add(field);
            if(kind=="UART"&&parameter.Key.StartsWith("Dma")&&parameter.Key!="DmaMode")uartDmaZiduanjihe.Add(field);
            if(kind=="UART"&&parameter.Key is "RxBuffer" or "TxBuffer")uartBufferFields.Add(field);
        }
        if(uartDmaMode is not null)
        {
            var irqShuoming=Sub("启用 UHCI 时 DMA 中断由驱动自动分配。");interrupts.Children.Add(irqShuoming);
            void gxuartms()
            {
                bool useDma=uartDmaMode.SelectedIndex>0;
                foreach(var field in uartDmaZiduanjihe)field.IsEnabled=useDma;
                foreach(var field in uartBufferFields)field.IsEnabled=!useDma;
                if(uartYouxianji is not null)uartYouxianji.IsEnabled=!useDma;
                irqShuoming.IsVisible=useDma;
            }
            uartDmaMode.SelectionChanged+=(_,_)=>gxuartms();gxuartms();
        }
        if(general.Children.Count==0)general.Children.Add(Sub("使用 SDK 默认参数。"));
        if(zhijieCunchuqiFangwen.Children.Count==1)zhijieCunchuqiFangwen.Children.Add(Sub("该外设的 DMA 资源由驱动管理，当前没有可单独设置的参数。"));
        if(interrupts.Children.Count==1)interrupts.Children.Add(Sub("当前外设的中断资源由驱动管理。"));
        if(kind is "I2C" or "SPI" && ConfigValidator.Number(xiangmuXiang!, "Role",0)==0)hzzxqj(xiangmuXiang!,general);
        var sections=new TabControl();
        sections.Items.Add(Tab("参数",general));sections.Items.Add(Tab("DMA",zhijieCunchuqiFangwen));sections.Items.Add(Tab("中断",interrupts));sections.Items.Add(Tab("引脚",xinhaoJi));
        sections.SelectedIndex=Math.Clamp(activePeripheralSection,0,3);
        sections.SelectionChanged+=(_,e)=>{if(ReferenceEquals(e.Source,sections)&&sections.SelectedIndex>=0)activePeripheralSection=sections.SelectedIndex;};
        if(editors.Count>0||laiyuanJi.Length>0)peripherals.Children.Add(Button("应用参数",()=>
        {
            var peizhi=project.Peripherals.FirstOrDefault(p=>p.Instance==shili);
            if(peizhi is null){peizhi=new(){Kind=kind,Instance=shili};project.Peripherals.Add(peizhi);}
            foreach(var bianjiqi in editors)peizhi.Parameters[bianjiqi.Key]=bianjiqi.Read();
            if(laiyuanJi.Length>0)peizhi.ClockSource=laiyuanXuanzeqi.SelectedIndex>0?laiyuanXuanzeqi.SelectedItem?.ToString()??"":"";
            if(!PinAllocator.TryAssign(project,PeripheralCatalog.RequiredSignals(peizhi),out var reason))SetStatus(reason);
            bjybg();hzyjjh();bjyj();hzws();hzsz();Validate();return Task.CompletedTask;
        }));
        peripherals.Children.Add(sections);
        var yifenpeiXinhaojihe=xinpian.Pins.SelectMany(p=>p.Functions).Where(f=>f.StartsWith(shili+"_")).Distinct().Order().ToArray();
        if(yifenpeiXinhaojihe.Length==0)xinhaoJi.Children.Add(Sub("此外设无可重映射的 GPIO 信号。"));
        foreach(string xinhao in yifenpeiXinhaojihe)
        {
            var jiuXiang=project.Pins.FirstOrDefault(p=>p.Function==xinhao);
            string[] xuanxiang=new[]{"未分配"}.Concat(xinpian.Pins.Where(p=>PackageCatalog.IsExposed(project,p.Number)&&!p.Reserved&&!ConfigValidator.IsMemoryReserved(project,p.Number)&&p.Functions.Contains(xinhao)&&project.Pins.All(a=>a.Pin!=p.Number||a.Function==xinhao)).Select(p=>$"GPIO{p.Number}")).ToArray();
            var zuhekuang=new ComboBox{ItemsSource=xuanxiang,SelectedItem=jiuXiang is null?"未分配":$"GPIO{jiuXiang.Pin}",IsEnabled=jiuXiang?.Locked!=true,HorizontalAlignment=HorizontalAlignment.Stretch};
            zuhekuang.SelectionChanged+=async(_,_)=>await RunGuarded(()=>
            {
                if(zuhekuang.SelectedItem is not string value)return Task.CompletedTask;
                project.Pins.RemoveAll(p=>p.Function==xinhao);
                if(value!="未分配"&&int.TryParse(value[4..],out int tongyongYinjiao))project.Pins.Add(new(){Pin=tongyongYinjiao,Function=xinhao,PullUp=jiuXiang?.PullUp??false,PullDown=jiuXiang?.PullDown??false,Label=jiuXiang?.Label??""});
                bjybg();hzyjjh();hzws();Validate();return Task.CompletedTask;
            });
            xinhaoJi.Children.Add(Labeled(xinhao,zuhekuang));
        }
    }

    private void hzsz()
    {
        clocks.Children.Clear();
        var moxing=ClockTreeCatalog.Describe(project,showDisabledClockBranches);
        clocks.Children.Add(Heading("时钟树"));
        gjszbd(moxing);

        var diagramHost=new ContentControl{HorizontalContentAlignment=HorizontalAlignment.Stretch};clocks.Children.Add(diagramHost);
        var legend=new WrapPanel{Margin=new Thickness(0,0,0,0)};
        legend.Children.Add(LegendSwatch("时钟源","#A8C7D4"));
        legend.Children.Add(LegendSwatch("PLL / 分频时钟","#C7B9DF"));
        legend.Children.Add(LegendSwatch("CPU / 总线 / RTC 输出","#77AFC4"));
        legend.Children.Add(LegendSwatch("已启用且来源已知的外设","#C2D8C6"));
        clocks.Children.Add(legend);
        clocks.Children.Add(Sub("频率按当前配置和 ESP-IDF 时钟树推导。带 ≈ 的是内部 RC 的近似值；“SDK 自动”选项的最终分频由驱动决定。"));

        clocks.Children.Add(Heading("外设时钟分支"));
        clocks.Children.Add(Sub("已启用分支可直接输入目标速率或时钟源；带单位粘贴也可。目标值不等于硬件实测值。"));
        Border Row(Control[] cells,bool header=false,bool disabled=false)
        {
            var wangge=new Grid{ColumnDefinitions=new("76,1.2*,1*,1.1*,1.45*"),ColumnSpacing=8};
            for(int suoyin=0;suoyin<cells.Length;suoyin++){Grid.SetColumn(cells[suoyin],suoyin);wangge.Children.Add(cells[suoyin]);}
            return new Border{Background=header?Brush.Parse("#E8EDF5"):disabled?Ui.Subtle:Ui.Panel,BorderBrush=Ui.Edge,BorderThickness=new Thickness(0,0,0,1),Padding=new Thickness(10,7),Child=wangge};
        }
        TextBlock Cell(string text,bool header=false,bool dim=false)=>new(){Text=text,FontSize=header?11.5:12.5,FontWeight=header?FontWeight.SemiBold:FontWeight.Normal,Foreground=dim?Ui.Muted:header?Ui.Muted:Ui.Ink,VerticalAlignment=VerticalAlignment.Center,TextWrapping=TextWrapping.Wrap};
        var enabledBranches=moxing.Branches.Where(b=>b.Enabled).ToArray();
        if(enabledBranches.Length==0)clocks.Children.Add(Sub("尚未启用外设。到“引脚与配置”启用 UART、I²C、SPI、GPTimer 等后，这里会显示其实际时钟来源、目标频率和分频关系。"));
        else
        {
            var fenzhiBiaoge=new StackPanel{Spacing=0};
            fenzhiBiaoge.Children.Add(Row([Cell("外设实例",true),Cell("时钟源",true),Cell("来源与频率",true),Cell("手填目标",true),Cell("配置推导 / 分频",true)],true));
            foreach(var branch in enabledBranches)
            {
                string shili=branch.Peripheral.Instance;
                var shiliDanyuange=Cell(shili);shiliDanyuange.FontWeight=FontWeight.SemiBold;ToolTip.SetTip(shiliDanyuange,shili+" · "+branch.Peripheral.Kind);
                Control laiyuanDanyuange=ClockSourceInput(branch);
                string sourceText=branch.SourceHz is double hz?branch.Source+" · "+ClockTreeCatalog.FormatFrequency(hz):branch.Source;
                string computed=branch.Rate+"\n"+branch.Divider;
                var output=Cell(computed);AutomationProperties.SetAutomationId(output,"EspClock"+shili+"Result");
                ToolTip.SetTip(output,"配置推导或驱动目标，并非板上实测："+computed);
                var origin=Cell(sourceText);clockPreviewBranches[shili]=(origin,output);
                fenzhiBiaoge.Children.Add(Row([shiliDanyuange,laiyuanDanyuange,origin,ClockRateInput(branch),output]));
            }
            clocks.Children.Add(fenzhiBiaoge);
        }
        var xianshiYijinyong=new CheckBox{Content="显示未启用的外设实例（只读预览）",IsChecked=showDisabledClockBranches,Margin=new Thickness(0,4,0,0)};
        xianshiYijinyong.IsCheckedChanged+=(_,_)=>{bool xiayiXiang=xianshiYijinyong.IsChecked==true;if(xiayiXiang==showDisabledClockBranches)return;showDisabledClockBranches=xiayiXiang;hzsz();};
        clocks.Children.Add(xianshiYijinyong);
        if(showDisabledClockBranches)
        {
            var disabledBranches=moxing.Branches.Where(b=>!b.Enabled).ToArray();
            if(disabledBranches.Length==0)clocks.Children.Add(Sub("所有外设实例都已启用。"));
            else
            {
                var yijinyongBiaoge=new StackPanel{Spacing=0};
                yijinyongBiaoge.Children.Add(Row([Cell("未启用实例",true),Cell("当前选择",true),Cell("默认来源",true),Cell("默认目标",true),Cell("只读预览",true)],true));
                foreach(var branch in disabledBranches)
                {
                    string sourceText=branch.SourceHz is double hz?branch.Source+" · "+ClockTreeCatalog.FormatFrequency(hz):branch.Source;
                    yijinyongBiaoge.Children.Add(Row([Cell(branch.Peripheral.Instance,false,true),Cell(branch.Choices.Length==0?(branch.Peripheral.Kind=="SPI"&&ConfigValidator.Number(branch.Peripheral,"Role",0)==1?"外部 SCLK":"—"):branch.Selected,false,true),Cell(sourceText,false,true),Cell(branch.Rate,false,true),Cell(branch.Divider,false,true)],false,true));
                }
                clocks.Children.Add(yijinyongBiaoge);
            }
        }

        AddDetailedClockEditors();
        diagramHost.Content=gjesps(moxing); // all target-specific fields now registered for graph focus
        if(clockDraft.Count>0)pdszyl();
        clocks.Children.Add(Heading("外设与 DMA / 中断资源"));
        var yingjian=HardwareDatabase.Get(project.Target);
        foreach(var cap in yingjian.Caps.Where(c=>c.Key.Contains("INTR_NUM")||c.Key.Contains("GDMA_PAIRS")||c.Key.Contains("GDMA_NUM_GROUPS")||c.Key=="SOC_RMT_CHANNELS_PER_GROUP"||c.Key=="SOC_LEDC_TIMER_NUM"||c.Key=="SOC_TIMER_GROUP_TOTAL_TIMERS").OrderBy(c=>c.Key))
            clocks.Children.Add(Sub($"{cap.Key}  =  {cap.Value}"));
    }

    private static string XtalChoiceLabel(string choice)=>choice switch
    {
        ClockTreeCatalog.Automatic=>"SDK 自动",
        _ when choice.StartsWith("CONFIG_XTAL_FREQ_",StringComparison.Ordinal)=>choice["CONFIG_XTAL_FREQ_".Length..]+" MHz",
        _=>choice
    };

    private static string RtcChoiceLabel(string choice)
    {
        if(choice==ClockTreeCatalog.Automatic)return "SDK 自动";
        string mingcheng=choice.StartsWith("CONFIG_RTC_CLK_SRC_",StringComparison.Ordinal)?choice["CONFIG_RTC_CLK_SRC_".Length..]:choice;
        return mingcheng switch
        {
            "INT_RC"=>"内部 RC 振荡器",
            "EXT_CRYS"=>"外部 32.768 kHz 晶振",
            "EXT_OSC"=>"外部时钟输入",
            "INT_RC32K"=>"内部 32 kHz RC",
            "INT_8MD256"=>"内部 8 MHz / 256",
            _=>mingcheng.Replace('_',' ')
        };
    }

    private void hzfq()
    {
        partitions.Children.Clear(); partitions.Children.Add(Heading($"Flash 分区 · {project.FlashSizeMb} MB"));
        bool automaticZigbee=project.Partitions.Count==0&&ConfigValidator.EffectivePartitions(project).Count>0;
        partitions.Children.Add(Sub(automaticZigbee?"当前 Zigbee 工程自动使用含 zb_storage 和 zb_fct 的分区布局。":"空表使用 SDK 默认布局。自定义表会检查偏移、对齐和空间占用。"));
        if(automaticZigbee)partitions.Children.Add(Button("将 Zigbee 布局转为可编辑分区",()=>{project.Partitions=ConfigValidator.EffectivePartitions(project).ToList();bjybg();hzfq();Validate();return Task.CompletedTask;}));
        var bar = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10 };
        bar.Children.Add(Button("默认模板", () => { project.Partitions = [new() {Name="nvs",Subtype="nvs",Offset="0x9000",Size="24K"},new() {Name="phy_init",Subtype="phy",Size="4K"},new() {Name="factory",Type="app",Subtype="factory",Size="1M"}]; bjybg(); hzfq(); Validate(); return Task.CompletedTask; }));
        bar.Children.Add(Button("OTA 双分区",()=>{long appSize=((project.FlashSizeMb*1048576L-0x20000)/2/0x10000)*0x10000;project.Partitions=[new(){Name="nvs",Subtype="nvs",Offset="0x9000",Size="24K"},new(){Name="otadata",Subtype="ota",Size="8K"},new(){Name="phy_init",Subtype="phy",Size="4K"},new(){Name="ota_0",Type="app",Subtype="ota_0",Offset="0x20000",Size=appSize.ToString()},new(){Name="ota_1",Type="app",Subtype="ota_1",Size=appSize.ToString()}];bjybg();hzfq();Validate();return Task.CompletedTask;}));
        bar.Children.Add(Button("添加分区", () => { project.Partitions.Add(new() { Name=ProjectNames.FirstUnused("data",project.Partitions.Select(p=>p.Name)),Subtype="nvs",Size="24K" }); bjybg(); hzfq(); Validate(); return Task.CompletedTask; }));
        bar.Children.Add(Button("使用 SDK 默认", () => { project.Partitions.Clear(); bjybg(); hzfq(); Validate(); return Task.CompletedTask; }));
        partitions.Children.Add(bar);
        if(ConfigValidator.EffectivePartitions(project).Count>0)
        {
            try
            {
                var segments=ConfigValidator.LayoutPartitions(project);double capacity=project.FlashSizeMb*1048576.0;
                var memory=new Grid{Height=42,ClipToBounds=true};
                long xiayiXiang=0;
                void Segment(long bytes,string label,IBrush color)
                {
                    if(bytes<=0)return;
                    int col=memory.ColumnDefinitions.Count;memory.ColumnDefinitions.Add(new ColumnDefinition(new GridLength(bytes,GridUnitType.Star)));
                    var block=new Border{Background=color,Margin=new Thickness(1,0),CornerRadius=new CornerRadius(4),Child=new TextBlock{Text=bytes>capacity*.14?label:"",FontSize=11,Foreground=Brushes.White,VerticalAlignment=VerticalAlignment.Center,HorizontalAlignment=HorizontalAlignment.Center,TextTrimming=TextTrimming.CharacterEllipsis}};
                    ToolTip.SetTip(block,$"{label} · {bytes/1024.0:F0} KiB");Grid.SetColumn(block,col);memory.Children.Add(block);
                }
                foreach(var (p,qidian,daxiao) in segments)
                {
                    Segment(qidian-xiayiXiang,"保留 / 空闲",Brush.Parse("#A5B2C4"));Segment(daxiao,p.Name,p.Type=="app"?Accent:Brush.Parse("#278C7D"));xiayiXiang=qidian+daxiao;
                }
                Segment((long)capacity-xiayiXiang,"空闲",Brush.Parse("#A5B2C4"));partitions.Children.Add(memory);
                partitions.Children.Add(Sub($"已布局 {xiayiXiang/1048576.0:F2} MiB / {capacity/1048576.0:F0} MiB"));
            }
            catch(Exception yichang) when(yichang is FormatException or OverflowException){partitions.Children.Add(Sub("请先修正分区参数。"));}
        }
        foreach (var partition in project.Partitions.ToArray())
        {
            var ziduanJi = new[] { ("名称",partition.Name),("类型",partition.Type),("子类型",partition.Subtype),("偏移",partition.Offset),("大小",partition.Size),("标记",partition.Flags) };
            var boxes = ziduanJi.Select(f => new TextBox { Text=f.Item2, Width=110 }).ToArray();
            var hang = new WrapPanel(); for(int xunhuanSuoyin=0;xunhuanSuoyin<ziduanJi.Length;xunhuanSuoyin++){var kongjian=Labeled(ziduanJi[xunhuanSuoyin].Item1,boxes[xunhuanSuoyin]);kongjian.Margin=new Thickness(0,0,8,6);hang.Children.Add(kongjian);}
            hang.Children.Add(Button("应用", () => { partition.Name=boxes[0].Text??"";partition.Type=boxes[1].Text??"";partition.Subtype=boxes[2].Text??"";partition.Offset=boxes[3].Text??"";partition.Size=boxes[4].Text??"";partition.Flags=boxes[5].Text??""; bjybg(); hzfq(); Validate(); return Task.CompletedTask; }));
            hang.Children.Add(Button("删除", () => { project.Partitions.Remove(partition); bjybg(); hzfq(); Validate(); return Task.CompletedTask; }));
            partitions.Children.Add(Card(hang));
        }
    }

    private void hzrw()
    {
        tasks.Children.Clear(); tasks.Children.Add(Heading("FreeRTOS 任务"));
        tasks.Children.Add(Button("新增任务", () => { project.Tasks.Add(new() { Name=ProjectNames.FirstUnused("worker",project.Tasks.Select(t=>t.Name)) }); bjybg(); hzrw(); Validate(); return Task.CompletedTask; }));
        foreach (var renwu in project.Tasks.ToArray())
        {
            var mingcheng=new TextBox { Text=renwu.Name,Width=140 };var prio=new TextBox {Text=renwu.Priority.ToString(),Width=75};var zhan=new TextBox {Text=renwu.StackSize.ToString(),Width=100};
            var core=new ComboBox { ItemsSource=Enumerable.Range(-1,ChipCatalog.Get(project.Target).CoreCount+1).ToArray(),SelectedItem=renwu.Core,Width=80 };
            var hang=new WrapPanel {Children={Labeled("名称",mingcheng),Labeled("优先级",prio),Labeled("栈字节",zhan),Labeled("核 (-1 自动)",core)}};
            hang.Children.Add(Button("应用",()=>{if(int.TryParse(prio.Text,out int p)&&int.TryParse(zhan.Text,out int s)&&core.SelectedItem is int c){renwu.Name=mingcheng.Text??"";renwu.Priority=p;renwu.StackSize=s;renwu.Core=c;bjybg();Validate();}return Task.CompletedTask;}));
            hang.Children.Add(Button("删除",()=>{project.Tasks.Remove(renwu);bjybg();hzrw();Validate();return Task.CompletedTask;}));
            tasks.Children.Add(Card(hang));
        }
        DrawRtosObjects();
    }

    private void hzxt()
    {
        system.Children.Clear();
        system.Children.Add(Heading("工程及开发环境"));
        var mingcheng = new TextBox { Text = project.Name, Width = 300 };
        var kaifabao = new TextBox { Text = project.SdkPath, Width = 500 };
        var flash = new ComboBox { ItemsSource = new[] { 2, 4, 8, 16, 32 }, SelectedItem = project.FlashSizeMb, Width = 120 };
        var xinpian = ChipCatalog.Get(project.Target);
        var wifi = new CheckBox { Content = "启用原生 Wi-Fi STA", IsChecked = project.EnableWifi, IsEnabled = xinpian.Wifi };
        var ble = new CheckBox { Content = "启用 BLE NimBLE", IsChecked = project.EnableBluetooth, IsEnabled = xinpian.Bluetooth };
        var fengzhuang=PackageCatalog.ForProject(project);
        var memory = new CheckBox { Content = "ESP32-S3 Octal Flash / PSRAM 引脚保护", IsChecked = project.OctalMemory||fengzhuang.OctalMemoryRequired, IsEnabled = xinpian.Target == "esp32s3"&&!fengzhuang.OctalMemoryRequired };
        var psram=new CheckBox{Content="启用 PSRAM",IsChecked=project.EnablePsram,IsEnabled=fengzhuang.IntegratedPsramMb>0||xinpian.Target is "esp32" or "esp32s2" or "esp32s3" or "esp32c5" or "esp32c61" or "esp32p4" or "esp32s31"};
        if(fengzhuang.IntegratedFlashMb>0)flash.IsEnabled=false;
        system.Children.Add(Labeled("工程名称", mingcheng));

        var espIdfRadio = new RadioButton { Content = "ESP-IDF", GroupName = "project-framework", FontSize = 13 };
        var pioRadio = new RadioButton { Content = "PlatformIO", GroupName = "project-framework", FontSize = 13 };
        bool pioSupported = ProjectFrameworks.SupportsPlatformIO(project.Target);
        pioRadio.IsEnabled = pioSupported;
        if (project.Framework == ProjectFrameworks.PlatformIO && pioSupported) pioRadio.IsChecked = true;
        else espIdfRadio.IsChecked = true;
        system.Children.Add(Labeled("开发框架", new StackPanel { Orientation = Orientation.Horizontal, Spacing = 18, Children = { espIdfRadio, pioRadio } }));
        if (!pioSupported)
            system.Children.Add(Sub("当前芯片没有官方 PlatformIO 开发板映射，只能使用 ESP-IDF。"));

        var kaifabaoXuanzejihe = new ComboBox { HorizontalAlignment = HorizontalAlignment.Stretch, FontSize = 12.5, MaxDropDownHeight = 360 };
        var sdkInfo = new TextBlock { FontSize = 12, Foreground = Muted, TextWrapping = TextWrapping.Wrap };
        var discover = Button("自动发现 SDK", () =>
        {
            kaifabao.Text = SdkRunner.Discover() ?? "";
            sxkfbxx(kaifabao.Text);
            return Task.CompletedTask;
        });
        var install = Button("下载并安装 ESP-IDF…", ybazkfb);
        var kaifabaoQukuai = new StackPanel
        {
            Spacing = 8,
            Children =
            {
                Sub("检测到的 ESP-IDF 安装："),
                kaifabaoXuanzejihe,
                Labeled("ESP-IDF SDK 路径", kaifabao),
                new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = { discover, install } },
                sdkInfo
            }
        };
        var pioNote = Sub("PlatformIO 会使用官方 platformio/espressif32@6.12.0 内置的 ESP-IDF 5.5.0；生成的源码与配置会按该版本适配。");
        pioNote.TextWrapping = TextWrapping.Wrap;
        system.Children.Add(kaifabaoQukuai);
        system.Children.Add(pioNote);
        var installations = Array.Empty<SdkInstallation>();
        bool updatingSdkChoice = false;

        void UpdateSdkInfo()
        {
            string lujing = (kaifabao.Text ?? "").Trim();
            sdkInfo.Foreground = Muted;
            if (lujing.Length == 0)
            {
                sdkInfo.Text = "尚未选择 ESP-IDF。可以安装新版本，或填写已有 SDK 的路径。";
                return;
            }
            string? banben = SdkRunner.ReadVersion(lujing);
            if (banben is null)
            {
                sdkInfo.Foreground = Brush.Parse("#A32B3C");
                sdkInfo.Text = "无法读取该路径的 ESP-IDF 版本，请选择包含 tools/idf.py 的目录。";
                return;
            }
            if (!IdfVersionSupport.TryGetProfile(banben, out var peizhiZiliao))
            {
                sdkInfo.Foreground = Brush.Parse("#A32B3C");
                sdkInfo.Text = $"检测到 ESP-IDF {banben}，但软件仅适配 {IdfVersionSupport.SupportedRange}。请选择受支持的版本。";
                return;
            }
            if (!IdfVersionSupport.SupportsTarget(peizhiZiliao.Version, project.Target))
            {
                sdkInfo.Foreground = Brush.Parse("#A8661A");
                sdkInfo.Text = $"ESP-IDF {peizhiZiliao.Version} 不支持当前目标 {xinpian.Name}，请更换 SDK 版本。";
                return;
            }
            sdkInfo.Text = $"已适配 ESP-IDF {peizhiZiliao.Version}：将按该版本生成对应的依赖、构建配置与源码。";
        }

        void sxkfbxx(string? preferredPath = null)
        {
            installations = SdkRunner.DiscoverAll().ToArray();
            string wanted = (preferredPath ?? kaifabao.Text ?? "").Trim();
            updatingSdkChoice = true;
            kaifabaoXuanzejihe.ItemsSource = installations.Select(item => $"{item.Version}  ·  {item.Path}").ToArray();
            kaifabaoXuanzejihe.SelectedIndex = Array.FindIndex(installations, item => string.Equals(item.Path, wanted, StringComparison.OrdinalIgnoreCase));
            updatingSdkChoice = false;
            kaifabaoXuanzejihe.IsEnabled = installations.Length > 0;
            UpdateSdkInfo();
        }

        async Task ybazkfb()
        {
            string? xuanzhongLujing = kaifabao.Text?.Trim();
            string chushiBanben = (xuanzhongLujing is { Length: > 0 } ? SdkRunner.ReadVersion(xuanzhongLujing) : null) ?? EspIdfInstaller.DefaultIdfVersion;
            string? yianzhuangXiang = await EspIdfSetupDialog.InstallAsync(this, chushiBanben, project.Target);
            if (yianzhuangXiang is null) return;
            kaifabao.Text = yianzhuangXiang;
            sxkfbxx(yianzhuangXiang);
            SetStatus("ESP-IDF 安装完成，已选择新版本。");
        }

        kaifabaoXuanzejihe.SelectionChanged += (_, _) =>
        {
            if (updatingSdkChoice || kaifabaoXuanzejihe.SelectedIndex < 0 || kaifabaoXuanzejihe.SelectedIndex >= installations.Length) return;
            kaifabao.Text = installations[kaifabaoXuanzejihe.SelectedIndex].Path;
            UpdateSdkInfo();
        };
        kaifabao.TextChanged += (_, _) => UpdateSdkInfo();
        espIdfRadio.IsCheckedChanged += (_, _) => { if (espIdfRadio.IsChecked == true) { kaifabaoQukuai.IsVisible = true; pioNote.IsVisible = false; } };
        pioRadio.IsCheckedChanged += (_, _) => { if (pioRadio.IsChecked == true) { kaifabaoQukuai.IsVisible = false; pioNote.IsVisible = true; } };
        sxkfbxx(project.SdkPath);
        bool xianshiEspIdf = espIdfRadio.IsChecked == true;
        kaifabaoQukuai.IsVisible = xianshiEspIdf;
        pioNote.IsVisible = !xianshiEspIdf;

        system.Children.Add(Labeled("Flash 容量 (MB)", flash));
        system.Children.Add(wifi);
        system.Children.Add(ble);
        system.Children.Add(memory);
        system.Children.Add(psram);
        var kconfig = new TextBox { Text = string.Join('\n', project.Kconfig.Select(p => $"{p.Key}={p.Value}")), AcceptsReturn = true, Height = 125, Watermark = "CONFIG_...=y", FontFamily = new("Consolas") };
        system.Children.Add(Labeled("附加 Kconfig 参数（一行一项）", kconfig));
        system.Children.Add(Button("应用工程配置", () =>
        {
            var xiangmuXiangJi = new Dictionary<string, string>();
            foreach (var hang in (kconfig.Text ?? "").Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            {
                var peidui = hang.Split('=', 2);
                if (peidui.Length != 2 || !xiangmuXiangJi.TryAdd(peidui[0].Trim(), peidui[1].Trim())) { SetStatus("Kconfig 格式无效或出现重复参数。"); return Task.CompletedTask; }
            }
            project.Name = mingcheng.Text ?? "";
            project.Framework = espIdfRadio.IsChecked == true ? ProjectFrameworks.EspIdf : ProjectFrameworks.PlatformIO;
            project.SdkPath = kaifabao.Text ?? "";
            project.FlashSizeMb = flash.SelectedItem is int daxiao ? daxiao : 4;
            project.EnableWifi = wifi.IsChecked == true;
            project.EnableBluetooth = ble.IsChecked == true;
            project.OctalMemory = memory.IsChecked == true;
            project.EnablePsram=psram.IsChecked==true;
            project.Kconfig = xiangmuXiangJi;
            bjybg();
            sxqb();
            return Task.CompletedTask;
        }));
        system.Children.Add(Sub($"软件已适配 ESP-IDF {IdfVersionSupport.SupportedRange}，会按所选版本生成对应代码；PlatformIO 使用内置的 ESP-IDF {ProjectFrameworks.PlatformIoIdfVersion}。"));
    }

    private void Validate()
    {
        var messages = ConfigValidator.Validate(project); diagnostics.Children.Clear(); diagnostics.Children.Add(Heading("实时配置检查"));
        foreach (var zhenduanXiang in messages.OrderByDescending(d=>d.Severity=="错误")) diagnostics.Children.Add(new Border{Background=Brush.Parse(zhenduanXiang.Severity=="错误"?"#FDECEC":"#FFF5DF"),CornerRadius=new CornerRadius(7),Padding=new Thickness(10),Child=new TextBlock { Text=$"{zhenduanXiang.Severity} · {zhenduanXiang.Category}\n{zhenduanXiang.Message}"+(zhenduanXiang.Suggestion.Length>0?"\n"+zhenduanXiang.Suggestion:""), Foreground=zhenduanXiang.Severity=="错误"?Brush.Parse("#A32B3C"):Brush.Parse("#825919"),TextWrapping=TextWrapping.Wrap }});
        if(messages.Count==0)diagnostics.Children.Add(Sub("当前配置通过已实现的校验规则。"));
        counts.Text=$"{project.Pins.Count} 引脚  ·  {messages.Count(d=>d.Severity=="错误")} 错误  ·  {messages.Count(d=>d.Severity=="警告")} 警告";
        if(toolTabs.SelectedIndex==3)hzzy();
    }

    public Task<bool> SaveProjectAsync()=>SaveProjectCoreAsync(false);
    internal Task<bool> SaveProjectAsAsync()=>SaveProjectCoreAsync(true);

    private async Task<bool> SaveProjectCoreAsync(bool choosePath)
    {
        if(!hasProject||savingProject)return false;
        savingProject=true;
        try
        {
            if(!ApplyClockEdits()){xzgzq(1);return false;}
            string? lujing=choosePath?null:projectFile;
            async Task<string?> xzwj()
            {
                var wenjian=await StorageProvider.SaveFilePickerAsync(ProjectFileTypes.SaveEsp(choosePath?"另存工程配置":"保存工程配置",project.Name));
                return wenjian?.TryGetLocalPath();
            }
            lujing??=await xzwj();
            if(lujing is null)return false;
            if(TrySaveProjectToPath(lujing))return true;
            if(!choosePath&&SameProjectPath(projectFile,lujing)&&await ConfirmAsync("原工程已发生外部变化","为保护磁盘中的修改，未覆盖原文件。是否将当前配置另存为新的 .espmx 文件？"))
            {
                var wenjianLujing=await StorageProvider.SaveFilePickerAsync(ProjectFileTypes.SaveEsp("另存工程配置",project.Name));
                return wenjianLujing?.TryGetLocalPath() is string alternative&&TrySaveProjectToPath(alternative);
            }
            return false;
        }
        finally{savingProject=false;}
    }

    private static bool SameProjectPath(string? first,string second)=>first is not null&&
        string.Equals(Path.GetFullPath(first),Path.GetFullPath(second),OperatingSystem.IsWindows()?StringComparison.OrdinalIgnoreCase:StringComparison.Ordinal);

    // The picker authorizes saving to its selected location; saving back to the bound
    // file must additionally match its last observed bytes.
    internal bool TrySaveProjectToPath(string path)
    {
        if(!hasProject)return false;
        string lujing=Path.GetFullPath(path);
        bool yuanLujing=SameProjectPath(projectFile,lujing);
        if(!yuanLujing&&!ProjectFileTypes.HasExtension(lujing,ProjectFileTypes.Esp))
        {SetStatus("请使用 .espmx 工程文件；原工程未修改。");return false;}
        if(yuanLujing&&_savedProjectFingerprint is null)
        {SetStatus("无法确认原文件版本，请另存为新文件。");return false;}
        var haxi=ProjectStore.SaveVersioned(project,lujing,yuanLujing?_savedProjectFingerprint:null);
        if(haxi is null){SetStatus("原工程文件已被外部修改或移动；当前配置保留，请另存为。");return false;}
        // An independent project copy must not silently keep the original output target.
        if(!yuanLujing)generatedDirectory=null;
        projectFile=lujing;_savedProjectFingerprint=haxi;dirty=false;savedSnapshot=xlhgc();
        Title=$"SECubemx — {project.Name}";RecentProjectStore.Default.Remember(lujing,ProjectHistoryKind.Esp32,project.Name);
        SetStatus("工程已保存");return true;
    }

    public void OpenProject(string path)
    {
        string lujing=Path.GetFullPath(path);
        var loaded=ProjectStore.LoadVersioned(lujing);
        ClearEspClockComparison();
        project=loaded.Project;projectFile=lujing;_savedProjectFingerprint=loaded.Fingerprint;
        generatedDirectory=Path.GetFileName(lujing)=="project.espmx"&&File.Exists(Path.Combine(Path.GetDirectoryName(lujing)!,"CMakeLists.txt"))?Path.GetDirectoryName(lujing):null;
        dirty=false;selectedPin=-1;selectedPhysical=null;xsgzq();SetStatus("工程已打开");
        RecentProjectStore.Default.Remember(lujing,ProjectHistoryKind.Esp32,project.Name);
    }

    private async Task<bool> Open()
    {
        var wenjianJi=await StorageProvider.OpenFilePickerAsync(ProjectFileTypes.OpenEsp());
        if(wenjianJi.FirstOrDefault()?.TryGetLocalPath() is not string lujing)return false;
        if(hasProject&&!await PrepareForCloseAsync("打开其他工程"))return false;
        OpenProject(lujing);return true;
    }

    private async Task ReturnToCenterAsync()
    {
        if(hasProject&&!await PrepareForCloseAsync("返回工程中心"))return;
        ShowWelcome();
    }

    private async Task OpenRecentAsync(RecentProject entry)
    {
        if(!File.Exists(entry.Path)){SetStatus("最近工程文件无法访问，可能已移动或删除。可移除记录，原项目不受影响。");return;}
        if(hasProject&&!await PrepareForCloseAsync("打开最近工程"))return;
        if(entry.Kind==ProjectHistoryKind.Stm32)await OpenStm32Async(entry.Path);
        else OpenProject(entry.Path);
    }

    /// <summary>Open the native STM32 workspace as a modal peer of the ESP32 main window.</summary>
    public async Task OpenStm32Async(string? path=null)
    {
        if(path is not null&&!File.Exists(path)){SetStatus("找不到 STM32 工程："+path);return;}
        try
        {
            var geshi=path is null?(Stm32ProjectFormat?)null:Stm32ProjectRouting.Resolve(path);
            if(path!=null&&geshi==Stm32ProjectFormat.Hal2)
            {
                await Stm32Hal2DeviceWindow.OpenSavedAsync(this,path);SetStatus("已返回 SECubemx 工作台");return;
            }
            var shifouJiuban=geshi==Stm32ProjectFormat.Legacy;
            var installation=shifouJiuban?null:Stm32OfficialDatabase.DiscoverInstallation();
            // A newly selected HAL2 catalog is independent of HAL1 XML or the legacy F407 fallback.
            // Existing projects still enter their original parser; do not open HAL2 as a HAL1 project.
            Stm32Hal2Catalog? hal2=null;
            if(path is null)try{hal2=await Task.Run(()=>Stm32Hal2Catalog.Discover());}catch(Exception ex){SetStatus("内置芯片资料读取失败："+ex.Message);}
            Stm32OfficialDatabase? db=null;
            string? jiubanCuowu=null;
            if(installation is not null)
            {
                SetStatus("正在加载 STM32 官方器件目录…");
                try{db=await Task.Run(()=>Stm32OfficialDatabase.Open(installation));}
                catch(Exception ex) when(path is null&&hal2!=null){jiubanCuowu="本机部分芯片目录不可用："+ex.Message;}
            }
            if(db is not null)
            {
                SetStatus($"已加载 {db.Entries.Count} 个 STM32 型号记录");
                await new Stm32OfficialWindow(db,path,hal2).ShowDialog(this);
            }
            else if(hal2 is not null&&path is null)
            {
                var chooser=new Window{Title="SECubemx · STM32 器件选择",Icon=Ui.AppIcon,Width=1400,Height=880,MinWidth=1100,MinHeight=680,
                    Background=Ui.Page,Foreground=Ui.Ink,FontFamily=new("Segoe UI Variable Text, Segoe UI, Microsoft YaHei UI")};
                var buju=new DockPanel();
                if(jiubanCuowu!=null){var shuoming=Stm32CatalogPicker.Message(jiubanCuowu);DockPanel.SetDock(shuoming,Dock.Top);buju.Children.Add(shuoming);}
                var fallback=new Button{Content="打开 F407 快速配置（无本机官方目录）",Margin=new Avalonia.Thickness(12,2,12,8)};
                fallback.Click+=async(_,_)=>await new Stm32Window(null).ShowDialog(chooser);DockPanel.SetDock(fallback,Dock.Bottom);buju.Children.Add(fallback);
                buju.Children.Add(new Stm32CatalogPicker(null,hal2,_=>Task.CompletedTask,
                    async (source,entry,exact)=>await new Stm32Hal2DeviceWindow(source,entry,initialOrderCode:exact).ShowDialog(chooser)));
                chooser.Content=buju;await chooser.ShowDialog(this);
            }
            else
            {
                if(path!=null&&!shifouJiuban)throw new InvalidDataException("当前缺少此芯片所需的器件资料，原工程未修改。");
                await new Stm32Window(path).ShowDialog(this);
                if(!shifouJiuban)SetStatus("未找到本机 STM32CubeMX 数据库，已打开 F407 快速配置。");
            }
            SetStatus("已返回 ESP32 工作台");
        }
        catch(Exception ex){SetStatus("打开 STM32 工程失败："+ex.Message);}
        finally{if(pageHost.Content is WelcomePage yemian)yemian.RefreshRecent();}
    }

    private async Task OpenStm32FromPickerAsync()
    {
        var wenjianJi=await StorageProvider.OpenFilePickerAsync(ProjectFileTypes.OpenStm32());
        if(wenjianJi.FirstOrDefault()?.TryGetLocalPath() is string lujing)await OpenStm32Async(lujing);
    }

    private async Task xjgc()
    {
        bool restorePrevious=hasProject;
        if(restorePrevious&&!await PrepareForCloseAsync("新建工程"))return;
        // Do not throw away the old workspace until a new device has been selected.
        xsxpxzq(restorePrevious);
    }

    public Task Generate()=>GenerateProjectAsync();
    internal Task<bool> GenerateProjectAsync()=>GenerateProjectCoreAsync(false);

    private async Task<bool> GenerateProjectCoreAsync(bool chooseDirectory)
    {
        if(!hasProject||generatingProject)return false;
        generatingProject=true;
        try
        {
            // Preview valid clock input on a detached candidate. Cancel or an expired plan
            // must not implicitly commit the clock draft or touch the generated directory.
            if(!csszhxx(out var candidate,out var clockError,out var invalid))
            {ClockError(clockError,invalid);xzgzq(1);return false;}
            bool pendingClock=clockDraft.Count>0;
            var original=project;
            string expected=xlhgc();
            string expectedDraft=System.Text.Json.JsonSerializer.Serialize(clockDraft);
            string? originalPath=projectFile,originalOutput=generatedDirectory,originalFingerprint=_savedProjectFingerprint;
            bool StillCurrent()=>hasProject&&ReferenceEquals(original,project)&&expected==xlhgc()&&
                expectedDraft==System.Text.Json.JsonSerializer.Serialize(clockDraft)&&originalPath==projectFile&&
                originalOutput==generatedDirectory&&originalFingerprint==_savedProjectFingerprint;

            var cuowuJi=ConfigValidator.Validate(candidate).Where(d=>d.Severity=="错误").ToArray();
            if(cuowuJi.Length!=0){SetStatus("请先解决本次配置中的错误："+cuowuJi[0].Message);toolTabs.SelectedIndex=1;xzgzq(3);return false;}
            string? mulu=chooseDirectory?null:generatedDirectory;
            if(mulu is null)
            {
                var dirs=await StorageProvider.OpenFolderPickerAsync(new(){Title="选择生成工程的目录"});
                mulu=dirs.FirstOrDefault()?.TryGetLocalPath();
                if(mulu is null)return false;
            }
            if(!StillCurrent()){SetStatus("工程或时钟输入已变化，请重新生成预检。");return false;}
            mulu=Path.GetFullPath(mulu);
            string targetFile=Path.Combine(mulu,"project.espmx");
            if(SameProjectPath(projectFile,targetFile))
            {
                if(_savedProjectFingerprint is null||!string.Equals(ProjectStore.Fingerprint(targetFile),_savedProjectFingerprint,StringComparison.Ordinal))
                {SetStatus("原生成工程已发生外部变化，未覆盖文件。请使用“生成到新目录…”或重新打开工程。");return false;}
            }
            else if(File.Exists(targetFile)&&!await ConfirmAsync("输出目录已有工程","此目录已包含配置文件。确认后将按已有生成文件保护规则更新工程；也可取消并选择其他目录。"))
                return false;
            if(!StillCurrent()){SetStatus("工程或时钟输入已变化，请重新生成预检。");return false;}

            var plan=ProjectGenerator.Plan(candidate,mulu);
            if(!await GenerationPlanWindow.ConfirmAsync(this,plan)||!plan.CanExecute)
            {SetStatus(plan.CanExecute?"已取消生成，未写入文件。":"生成预检存在冲突，未写入文件。");return false;}
            if(!StillCurrent()){SetStatus("预检期间工程或时钟输入已变化，请重新预检。未写入文件。");return false;}
            try{ProjectGenerator.ExecutePlan(candidate,plan);}
            catch(Exception error) when(error is IOException or UnauthorizedAccessException or InvalidOperationException)
            {SetStatus(error.Message);return false;}

            if(pendingClock)CommitClockCandidate(candidate);
            generatedDirectory=mulu;projectFile=targetFile;_savedProjectFingerprint=ProjectStore.Fingerprint(targetFile);dirty=false;
            savedSnapshot=xlhgc();Title=$"SECubemx — {project.Name}";
            RecentProjectStore.Default.Remember(targetFile,ProjectHistoryKind.Esp32,project.Name);
            SetStatus("工程生成完成 · "+generatedDirectory);
            return true;
        }
        finally{generatingProject=false;}
    }

    public Task<bool> ConfirmAsync(string title,string message) =>
        WorkspaceDialogs.ConfirmAsync(this,title,message,espLayout:true);

    public void SetStatus(string text)=>Dispatcher.UIThread.Post(()=>status.Text=text);
    private string xlhgc()=>System.Text.Json.JsonSerializer.Serialize(project);
    private void gxlsan(){if(undoButton is not null)undoButton.IsEnabled=undoHistory.Count>0;if(redoButton is not null)redoButton.IsEnabled=redoHistory.Count>0;}
    private bool hfls(Stack<string> source,Stack<string> destination)
    {
        if(source.Count==0||!ClockDraftAllowsReplacement("撤销或重做已应用的配置"))return false;
        string previousTarget=project.Target;destination.Push(xlhgc());snapshot=source.Pop();project=System.Text.Json.JsonSerializer.Deserialize<ProjectConfig>(snapshot)!;
        if(previousTarget!=project.Target)generatedDirectory=null;
        selectedPin=-1;selectedPhysical=null;activeResource="GPIO";dirty=snapshot!=savedSnapshot;Title=$"SECubemx — {project.Name}{(dirty?" *":"")}";sxqb();gxlsan();return true;
    }
    private void bjybg()
    {
        string xiayiXiang=xlhgc();if(snapshot.Length>0&&xiayiXiang!=snapshot){undoHistory.Push(snapshot);redoHistory.Clear();}snapshot=xiayiXiang;dirty=snapshot!=savedSnapshot;
        Title=$"SECubemx — {project.Name}{(dirty?" *":"")}";gxlsan();
    }
    private async Task RunGuarded(Func<Task> action){try{await action();}catch(Exception yichang){SetStatus(yichang.Message);}}
    private Task InvokeAction(Func<MainWindow,Task>? action)=>action?.Invoke(this)??Task.CompletedTask;
    // Lucian UX/UI Prompt #416 · MIT License (c) 2026 Seokwoooo · https://lucianlabs.dev/uxui-prompt/#416
    private Control gjylym()
    {
        var head=new Grid{ColumnDefinitions=new("*,Auto"),ColumnSpacing=12};
        head.Children.Add(previewFiles);var reload=QuietButton("刷新预览",()=>{sxyl();return Task.CompletedTask;});
        Grid.SetColumn(reload,1);head.Children.Add(reload);
        previewFiles.SelectionChanged+=(_,_)=>{if(previewFiles.SelectedItem is string mingcheng&&previewContents.TryGetValue(mingcheng,out var daima))previewCode.Text=daima;};
        var yemian=new Grid{RowDefinitions=new("Auto,*"),RowSpacing=12};
        yemian.Children.Add(head);Grid.SetRow(previewCode,1);yemian.Children.Add(previewCode);return Card(yemian);
    }
    private void sxyl()
    {
        if (refreshingPreview) return;
        refreshingPreview = true;
        try
        {
            previewContents.Clear();
            if(ConfigValidator.Validate(project).Any(d=>d.Severity=="错误"))
            {
                previewFiles.ItemsSource=Array.Empty<string>();previewCode.Text="请先在配置检查页面解决错误。";return;
            }
            try
            {
                foreach(var peidui in ProjectGenerator.Render(project))
                {
                    string? yiyouXiang=generatedDirectory is not null&&ProjectGenerator.IsEditableFile(peidui.Key)?System.IO.Path.Combine(generatedDirectory,peidui.Key):null;
                    previewContents[peidui.Key]=yiyouXiang is not null&&File.Exists(yiyouXiang)?File.ReadAllText(yiyouXiang):peidui.Value;
                }
            }
            catch(Exception yichang){previewCode.Text=yichang.Message;return;}
            previewFiles.ItemsSource=previewContents.Keys.ToArray();previewFiles.SelectedIndex=previewContents.Count>0?0:-1;
        }
        finally
        {
            refreshingPreview = false;
        }
    }
    private Button Button(string label,Func<Task> action)
    {
        var anniu=new Button{Content=label,Padding=new Thickness(12,7),CornerRadius=new CornerRadius(7),Background=Panel,BorderBrush=Edge,BorderThickness=new Thickness(1),Foreground=Ink,FontSize=13};
        anniu.Click+=async(_,_)=>await RunGuarded(action);return anniu;
    }
    private Button QuietButton(string label,Func<Task> action)
    {
        var anniu=Button(label,action);anniu.Background=Subtle;anniu.BorderThickness=new Thickness(0);return anniu;
    }
    private static TextBlock Heading(string text)=>new(){Text=text,FontSize=15,FontWeight=FontWeight.SemiBold,Foreground=Ink};
    private static TextBlock Sub(string text)=>new(){Text=text,Foreground=Muted,TextWrapping=TextWrapping.Wrap,FontSize=12};
    private static Control LegendSwatch(string text,string color)=>new StackPanel{Orientation=Orientation.Horizontal,Spacing=5,Margin=new Thickness(0,0,9,4),Children={new Border{Background=Brush.Parse(color),Width=9,Height=9,CornerRadius=new CornerRadius(2),VerticalAlignment=VerticalAlignment.Center},new TextBlock{Text=text,FontSize=11,Foreground=Muted,VerticalAlignment=VerticalAlignment.Center}}};
    private static StackPanel Labeled(string label,Control field)=>new(){Spacing=5,Children={Sub(label),field}};
    private static Border Card(Control child)=>new(){Background=Panel,BorderBrush=Edge,BorderThickness=new Thickness(1),Padding=new Thickness(10),CornerRadius=new CornerRadius(3),Child=child};
    private static Border PageCard(Control child){var card=Card(Scroll(child));card.Margin=new Thickness(0,10,0,0);return card;}
    private static ScrollViewer Scroll(Control control)=>new(){Content=control,HorizontalScrollBarVisibility=Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled};
    // UI Moments, Leaf Tabs (MIT): https://github.com/guanmo-ai/ui-moments
    private static TabItem Tab(string header,Control content)
    {
        var wenben=new TextBlock{Text=header,Foreground=Muted,FontSize=13,FontWeight=FontWeight.Medium};
        var surface=new Border{Padding=new Thickness(11,6),CornerRadius=new CornerRadius(5),Child=wenben};
        var tab=new TabItem{Header=surface,Content=content,Padding=new Thickness(3,3),FontSize=13};
        void xsxz(){surface.Background=tab.IsSelected?Panel:Brushes.Transparent;wenben.Foreground=tab.IsSelected?Accent:Muted;wenben.FontWeight=tab.IsSelected?FontWeight.SemiBold:FontWeight.Medium;}
        tab.PropertyChanged+=(_,e)=>{if(e.Property==TabItem.IsSelectedProperty)xsxz();};xsxz();return tab;
    }
}
