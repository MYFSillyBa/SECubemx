using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Input;
using Avalonia.Media;
using ESP32CubeMX.Core;

namespace ESP32CubeMX.Desktop;

internal sealed record NewProjectSelection(string Target, string PackageId, string Framework, string SdkPath);

internal sealed class ChipPickerPage : UserControl
{
    private static readonly IBrush Ink = Ui.Ink, Muted = Ui.Muted, Accent = Ui.Accent, Panel = Ui.Panel, Edge = Ui.Edge, Subtle = Ui.Subtle;
    private readonly TextBox searchBox = new() { Watermark = "搜索芯片型号、架构或无线能力", FontSize = 13 };
    private readonly TextBlock resultCount = new() { FontSize = 12, Foreground = Muted };
    private readonly StackPanel chipList = new() { Spacing = 6 };
    private readonly Dictionary<string, Button> chipButtons = new(StringComparer.OrdinalIgnoreCase);
    private readonly TextBlock chipTitle = new() { Text = "从左侧选择芯片", FontSize = 21, FontWeight = FontWeight.SemiBold, Foreground = Ink };
    private readonly TextBlock chipDescription = new() { FontSize = 12.5, Foreground = Muted, TextWrapping = TextWrapping.Wrap };
    private readonly StackPanel packageList = new() { Spacing = 6 };
    private readonly RadioButton espIdfRadio = new() { Content = "ESP-IDF", GroupName = "new-project-framework", IsChecked = true, FontSize = 13.5 };
    private readonly RadioButton platformIoRadio = new() { Content = "PlatformIO", GroupName = "new-project-framework", FontSize = 13.5 };
    private readonly TextBlock frameworkNote = new() { FontSize = 12, Foreground = Muted, TextWrapping = TextWrapping.Wrap };
    private readonly ComboBox _kaifabaoXuanzejihe = new() { HorizontalAlignment = HorizontalAlignment.Stretch, FontSize = 12.5, MaxDropDownHeight = 360 };
    private readonly TextBlock sdkStatus = new() { FontSize = 12, Foreground = Muted, TextWrapping = TextWrapping.Wrap };
    private readonly TextBlock sdkPath = new() { FontSize = 11, Foreground = Muted, TextWrapping = TextWrapping.Wrap, IsVisible = false };
    private readonly TextBlock compatibilityNote = new() { FontSize = 11.5, Foreground = Muted, TextWrapping = TextWrapping.Wrap, IsVisible = false };
    private readonly Button installSdkButton = new() { HorizontalAlignment = HorizontalAlignment.Left };
    private readonly Border sdkPanel;
    private readonly Button startButton = new()
    {
        Content = "开始配置", Background = Accent, Foreground = Brushes.White, BorderThickness = new Thickness(0),
        Padding = new Thickness(22, 8), CornerRadius = new CornerRadius(8), FontSize = 13, FontWeight = FontWeight.SemiBold
    };
    private readonly TextBlock summary = new() { FontSize = 12, Foreground = Muted, VerticalAlignment = VerticalAlignment.Center, TextWrapping = TextWrapping.Wrap };
    private readonly TextBlock notice = new() { FontSize = 12, Foreground = Muted, TextWrapping = TextWrapping.Wrap, IsVisible = false };
    private readonly Grid editorPanel;
    private readonly PackagePreview packagePreview=new();
    private readonly Control emptyPanel;
    private ChipDefinition? selectedChip;
    private string? _xuanzhongFengzhuang;
    private string framework = ProjectFrameworks.EspIdf;
    private SdkInstallation[] installations = [];
    private SdkInstallation? selectedSdk;
    private bool updatingSdk, updatingFramework;

    public event Action? BackRequested;
    public event Action<NewProjectSelection>? StartRequested;

    public ChipPickerPage()
    {
        var kaifabaoZhan = new StackPanel { Spacing = 8 };
        kaifabaoZhan.Children.Add(new TextBlock { Text = "ESP-IDF SDK", FontSize = 14, FontWeight = FontWeight.SemiBold, Foreground = Ink });
        kaifabaoZhan.Children.Add(new TextBlock { Text = "选择已安装的版本，或下载安装新的 ESP-IDF。", FontSize = 12, Foreground = Muted, TextWrapping = TextWrapping.Wrap });
        kaifabaoZhan.Children.Add(sdkStatus);
        kaifabaoZhan.Children.Add(_kaifabaoXuanzejihe);
        kaifabaoZhan.Children.Add(sdkPath);
        kaifabaoZhan.Children.Add(compatibilityNote);
        kaifabaoZhan.Children.Add(installSdkButton);
        sdkPanel = new Border
        {
            Background = Subtle, BorderBrush = Edge, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(10),
            Padding = new Thickness(14), Child = kaifabaoZhan
        };
        Secondary(installSdkButton);

        // Selection hierarchy: family, exact model, then preview and toolchain. Only the final action is prominent.
        var xinpianZhan = new Grid { RowDefinitions=new("Auto,Auto,*"),RowSpacing = 10 };
        xinpianZhan.Children.Add(new StackPanel
        {
            Spacing = 3,
            Children =
            {
                chipTitle,
                chipDescription
            }
        });
        var fengzhuangBiaoti=new TextBlock { Text = "具体型号与封装", FontSize = 14, FontWeight = FontWeight.SemiBold, Foreground = Ink };
        Grid.SetRow(fengzhuangBiaoti,1);xinpianZhan.Children.Add(fengzhuangBiaoti);
        var packageScroll=new ScrollViewer{Content=packageList,HorizontalScrollBarVisibility=Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled};
        Grid.SetRow(packageScroll,2);xinpianZhan.Children.Add(packageScroll);
        var yulanZhan=new StackPanel{Spacing=12,Children={packagePreview,new Border{Height=1,Background=Edge}}};
        yulanZhan.Children.Add(new StackPanel
        {
            Spacing = 6,
            Children =
            {
                new TextBlock { Text = "开发框架", FontSize = 14, FontWeight = FontWeight.SemiBold, Foreground = Ink },
                new StackPanel
                {
                    Orientation = Orientation.Horizontal, Spacing = 18,
                    Children = { espIdfRadio, platformIoRadio }
                },
                frameworkNote
            }
        });
        yulanZhan.Children.Add(sdkPanel);
        var yulanKapian=new Border{Background=Subtle,BorderBrush=Edge,BorderThickness=new Thickness(1),CornerRadius=new CornerRadius(10),Padding=new Thickness(12),Child=new ScrollViewer{Content=yulanZhan,HorizontalScrollBarVisibility=Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled}};
        editorPanel=new Grid{ColumnDefinitions=new("*,340"),ColumnSpacing=16,IsVisible=false};
        editorPanel.Children.Add(xinpianZhan);Grid.SetColumn(yulanKapian,1);editorPanel.Children.Add(yulanKapian);
        emptyPanel = new StackPanel
        {
            Spacing = 8, VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center,
            Margin = new Thickness(20),
            Children =
            {
                new TextBlock { Text = "选择一款芯片开始", FontSize = 20, FontWeight = FontWeight.SemiBold, Foreground = Ink, HorizontalAlignment = HorizontalAlignment.Center },
                new TextBlock { Text = "可以按芯片型号、架构或无线能力搜索。选择芯片后，这里会显示对应封装、开发框架和 ESP-IDF 版本。", FontSize = 12.5, Foreground = Muted, TextWrapping = TextWrapping.Wrap, TextAlignment = TextAlignment.Center, MaxWidth = 420 }
            }
        };
        var rightBody = new Grid { Children = { emptyPanel, editorPanel } };
        var rightFooter = new Grid { ColumnDefinitions = new("*,Auto"), ColumnSpacing = 14 };
        rightFooter.Children.Add(summary);
        Grid.SetColumn(startButton, 1);
        rightFooter.Children.Add(startButton);
        var rightContent = new Grid { RowDefinitions = new("Auto,*,Auto"), RowSpacing = 10 };
        rightContent.Children.Add(notice);
        Grid.SetRow(rightBody, 1);
        rightContent.Children.Add(rightBody);
        Grid.SetRow(rightFooter, 2);
        rightContent.Children.Add(rightFooter);
        var rightCard = new Border
        {
            Background = Panel, BorderBrush = Edge, BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(12), Padding = new Thickness(20), Child = rightContent
        };

        var leftContent = new Grid { RowDefinitions = new("Auto,Auto,*"), RowSpacing = 8 };
        leftContent.Children.Add(searchBox);
        Grid.SetRow(resultCount, 1);
        leftContent.Children.Add(resultCount);
        var chipScroll = new ScrollViewer
        {
            Content = chipList,
            HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled
        };
        Grid.SetRow(chipScroll, 2);
        leftContent.Children.Add(chipScroll);
        var leftCard = new Border
        {
            Background = Panel, BorderBrush = Edge, BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(12), Padding = new Thickness(18), Child = leftContent
        };
        var zhuti = new Grid { ColumnDefinitions = new("280,*"), ColumnSpacing = 16 };
        zhuti.Children.Add(leftCard);
        Grid.SetColumn(rightCard, 1);
        zhuti.Children.Add(rightCard);

        var toubu = new Grid { ColumnDefinitions = new("Auto,*"), ColumnSpacing = 14 };
        var back = new Button
        {
            Content = "返回", Background = Subtle, BorderThickness = new Thickness(0), Foreground = Ink,
            Padding = new Thickness(12, 6), CornerRadius = new CornerRadius(8), FontSize = 12.5, VerticalAlignment = VerticalAlignment.Center
        };
        back.Click += (_, _) => BackRequested?.Invoke();
        toubu.Children.Add(back);
        var biaoti = new StackPanel
        {
            Spacing = 2,
            Children =
            {
                new TextBlock { Text = "新建工程", FontSize = 23, FontWeight = FontWeight.SemiBold, Foreground = Ink },
                new TextBlock { Text = "先搜索并选择芯片，再选择对应的封装和开发框架。", FontSize = 12, Foreground = Muted }
            }
        };
        Grid.SetColumn(biaoti, 1);
        toubu.Children.Add(biaoti);

        var gen = new Grid { RowDefinitions = new("Auto,*"), RowSpacing = 14, Margin = new Thickness(24, 16, 24, 16) };
        gen.Children.Add(toubu);
        Grid.SetRow(zhuti, 1);
        gen.Children.Add(zhuti);
        Content = gen;

        AutomationProperties.SetName(searchBox, "搜索芯片或封装");
        searchBox.TextChanged += (_, _) => scxplb();
        searchBox.KeyDown += (_, e) =>
        {
            if (e.Key != Key.Enter) return;
            string chaxun = searchBox.Text?.Trim() ?? "";
            if (chaxun.Length == 0) return;
            var pipeiJieguoJi = MatchingChips(chaxun);
            var jingquePipei = pipeiJieguoJi.Where(chip => Same(chip.Name, chaxun) || Same(chip.Target, chaxun)
                || PackageCatalog.ForTarget(chip.Target).Any(p => Same(p.Name, chaxun))).ToArray();
            ChipDefinition? xinpian = jingquePipei.Length == 1 ? jingquePipei[0] : pipeiJieguoJi.Length == 1 ? pipeiJieguoJi[0] : null;
            if (xinpian is null) return; // Never silently pick from ambiguous results.
            xzxp(xinpian);
            e.Handled = true;
        };
        _kaifabaoXuanzejihe.SelectionChanged += (_, _) =>
        {
            if (updatingSdk) return;
            selectedSdk = (_kaifabaoXuanzejihe.SelectedItem as SdkChoice)?.Installation;
            gxkfbxq();
        };
        installSdkButton.Click += async (_, _) => await ybazkfb();
        espIdfRadio.IsCheckedChanged += (_, _) =>
        {
            if (updatingFramework || espIdfRadio.IsChecked != true) return;
            framework = ProjectFrameworks.EspIdf;
            UpdateFrameworkUi();
        };
        platformIoRadio.IsCheckedChanged += (_, _) =>
        {
            if (updatingFramework || platformIoRadio.IsChecked != true) return;
            framework = ProjectFrameworks.PlatformIO;
            UpdateFrameworkUi();
        };
        startButton.Click += (_, _) => qdpz();
        scxplb();
        sxkfbxx();
        gxbjq();
    }

    private void scxplb()
    {
        string chaxun = searchBox.Text?.Trim() ?? "";
        chipList.Children.Clear();
        chipButtons.Clear();
        var pipeiJieguoJi = MatchingChips(chaxun);
        if (selectedChip is not null && !pipeiJieguoJi.Any(chip => chip.Target == selectedChip.Target))
        {
            selectedChip = null;
            _xuanzhongFengzhuang = null;
            szts(null);
            _ = packagePreview.ShowAsync(null);
        }
        // The result list, package editor and primary action must represent the same query.
        // Otherwise an empty result or a different family can still start the previously selected chip.
        tbfz(chaxun);
        gxbjq();
        resultCount.Text = $"{pipeiJieguoJi.Length} 个芯片";
        if (pipeiJieguoJi.Length == 0)
        {
            chipList.Children.Add(new TextBlock { Text = "没有匹配的芯片，试试其他关键词。", FontSize = 12.5, Foreground = Muted, TextWrapping = TextWrapping.Wrap });
            return;
        }
        foreach (ChipDefinition xinpian in pipeiJieguoJi)
        {
            var biaoti = new TextBlock { Text = xinpian.Name, FontSize = 14, FontWeight = FontWeight.SemiBold, Foreground = Ink };
            var mubiao = new TextBlock { Text = xinpian.Target.ToUpperInvariant(), FontSize = 10.5, Foreground = Muted, VerticalAlignment = VerticalAlignment.Center };
            var top = new Grid { ColumnDefinitions = new("*,Auto") };
            top.Children.Add(biaoti);
            Grid.SetColumn(mubiao, 1);
            top.Children.Add(mubiao);
            var neirong = new StackPanel { Spacing = 2, Children = { top, new TextBlock { Text = xinpian.Description, FontSize = 11.5, Foreground = Muted, TextWrapping = TextWrapping.Wrap } } };
            var anniu = new Button
            {
                Content = neirong, Padding = new Thickness(12, 9), CornerRadius = new CornerRadius(8),
                BorderThickness = new Thickness(1), HorizontalAlignment = HorizontalAlignment.Stretch,
                HorizontalContentAlignment = HorizontalAlignment.Stretch
            };
            AutomationProperties.SetName(anniu, "选择芯片 " + xinpian.Name);
            anniu.Click += (_, _) => xzxp(xinpian);
            chipButtons[xinpian.Target] = anniu;
            chipList.Children.Add(anniu);
        }
        gxxpxzys();
    }

    private void gxxpxzys()
    {
        foreach ((string mubiao, Button anniu) in chipButtons)
        {
            bool yiXuanxiang = string.Equals(mubiao, selectedChip?.Target, StringComparison.OrdinalIgnoreCase);
            anniu.Background = yiXuanxiang ? Brush.Parse("#E8F4F6") : Panel;
            anniu.BorderBrush = yiXuanxiang ? Accent : Edge;
            anniu.BorderThickness = new Thickness(yiXuanxiang ? 1.5 : 1);
        }
    }

    private static bool Same(string left,string right) => left.Equals(right,StringComparison.OrdinalIgnoreCase);
    private static bool Contains(string left,string right) => left.Contains(right,StringComparison.OrdinalIgnoreCase);
    private static bool FamilyMatches(ChipDefinition chip,string query) =>
        query.Length == 0 || Contains(chip.Name,query) || Contains(chip.Target,query) || Contains(chip.Description,query);
    private static ChipDefinition[] MatchingChips(string query) =>
        ChipCatalog.All.Where(chip => FamilyMatches(chip,query)
            || PackageCatalog.ForTarget(chip.Target).Any(p => Contains(p.Name,query))).ToArray();
    private static DevicePackage[] MatchingPackages(ChipDefinition chip,string query) =>
        PackageCatalog.ForTarget(chip.Target)
            .Where(p => FamilyMatches(chip,query) || Contains(p.Name,query))
            .OrderByDescending(p => query.Length > 0 && Same(p.Name,query))
            .ThenByDescending(p => query.Length > 0 && Contains(p.Name,query))
            .ToArray();

    private void tbfz(string query)
    {
        if (selectedChip is null) return;
        var visible = MatchingPackages(selectedChip, query);
        var jingquePipei = visible.Where(p => query.Length > 0 && Same(p.Name, query)).ToArray();
        if (jingquePipei.Length == 1) _xuanzhongFengzhuang = jingquePipei[0].Id;
        else if (!visible.Any(p => p.Id == _xuanzhongFengzhuang)) _xuanzhongFengzhuang = null;
    }

    private void xzxp(ChipDefinition chip)
    {
        if (selectedChip?.Target == chip.Target) return;
        selectedChip = chip;
        var fengzhuangJi = PackageCatalog.ForTarget(chip.Target);
        _xuanzhongFengzhuang = fengzhuangJi.Count == 1 ? fengzhuangJi[0].Id : null;
        tbfz(searchBox.Text?.Trim() ?? "");
        if (framework == ProjectFrameworks.PlatformIO && !ProjectFrameworks.SupportsPlatformIO(chip.Target))
            framework = ProjectFrameworks.EspIdf;
        szts(null);
        gxxpxzys();
        gxbjq();
    }

    private void gxbjq()
    {
        if (selectedChip is null)
        {
            emptyPanel.IsVisible = true;
            editorPanel.IsVisible = false;
            summary.Text = "请选择芯片和封装";
            startButton.IsEnabled = false;
            return;
        }
        emptyPanel.IsVisible = false;
        editorPanel.IsVisible = true;
        chipTitle.Text = selectedChip.Name;
        chipDescription.Text = $"{selectedChip.Description} · {selectedChip.CoreCount} 核心";
        scfzjh();
        _=packagePreview.ShowAsync(_xuanzhongFengzhuang is null?null:PackageCatalog.ForTarget(selectedChip.Target).FirstOrDefault(p=>p.Id==_xuanzhongFengzhuang));
        platformIoRadio.IsEnabled = ProjectFrameworks.SupportsPlatformIO(selectedChip.Target);
        UpdateFrameworkUi();
    }

    private void scfzjh()
    {
        packageList.Children.Clear();
        if (selectedChip is null) return;
        string chaxun=searchBox.Text?.Trim()??"";
        Button? previousButton = null;
        foreach (DevicePackage fengzhuang in MatchingPackages(selectedChip,chaxun))
        {
            bool yiXuanxiang = fengzhuang.Id == _xuanzhongFengzhuang;
            var geometry = fengzhuang.Geometry;
            var neirong = new StackPanel
            {
                Spacing = 2,
                Children =
                {
                    new TextBlock { Text = fengzhuang.Name, FontSize = 13, FontWeight = FontWeight.SemiBold, Foreground = Ink },
                    new TextBlock
                    {
                        Text = $"{fengzhuang.PackageType} · {fengzhuang.Pins.Count} 引脚 · {geometry.WidthMm:0.##} × {geometry.HeightMm:0.##} mm"+(fengzhuang.IntegratedFlashMb>0?$" · {fengzhuang.IntegratedFlashMb} MB Flash":"")+(fengzhuang.IntegratedPsramMb>0?$" · {fengzhuang.IntegratedPsramMb} MB PSRAM":""),
                        FontSize = 11.5, Foreground = Muted,TextWrapping=TextWrapping.Wrap
                    }
                }
            };
            var anniu = new Button
            {
                Content = neirong, Padding = new Thickness(12, 8), CornerRadius = new CornerRadius(8),
                BorderThickness = new Thickness(1), HorizontalAlignment = HorizontalAlignment.Stretch,
                HorizontalContentAlignment = HorizontalAlignment.Stretch,
                Background = yiXuanxiang ? Brush.Parse("#E8F4F6") : Panel, BorderBrush = yiXuanxiang ? Accent : Edge
            };
            AutomationProperties.SetName(anniu, "选择封装 " + fengzhuang.Name);
            if (yiXuanxiang) previousButton = anniu;
            anniu.Click += (_, _) =>
            {
                if (previousButton is not null && !ReferenceEquals(previousButton,anniu))
                {
                    previousButton.Background = Panel;
                    previousButton.BorderBrush = Edge;
                }
                // Keep the activated control alive. Rebuilding the list on each click loses
                // keyboard focus and makes the next Tab restart from the window header.
                previousButton = anniu;
                anniu.Background = Brush.Parse("#E8F4F6");
                anniu.BorderBrush = Accent;
                _xuanzhongFengzhuang = fengzhuang.Id;
                _=packagePreview.ShowAsync(fengzhuang);
                gxqdzt();
            };
            packageList.Children.Add(anniu);
        }
    }

    private void UpdateFrameworkUi()
    {
        bool supportsPlatformIO = selectedChip is not null && ProjectFrameworks.SupportsPlatformIO(selectedChip.Target);
        if (!supportsPlatformIO && framework == ProjectFrameworks.PlatformIO) framework = ProjectFrameworks.EspIdf;
        updatingFramework = true;
        espIdfRadio.IsChecked = framework == ProjectFrameworks.EspIdf;
        platformIoRadio.IsChecked = framework == ProjectFrameworks.PlatformIO;
        updatingFramework = false;
        platformIoRadio.IsEnabled = supportsPlatformIO;
        sdkPanel.IsVisible = framework == ProjectFrameworks.EspIdf;
        frameworkNote.Text = framework == ProjectFrameworks.PlatformIO
            ? $"将生成 platformio.ini，使用官方 {ProjectFrameworks.PlatformIoPlatform}（内置 ESP-IDF 5.5.0）。"
            : selectedChip is null
                ? "请先选择芯片。"
                : supportsPlatformIO ? "使用所选 ESP-IDF SDK 生成标准 ESP-IDF 工程。" : "PlatformIO 官方平台暂不支持此芯片，请使用 ESP-IDF。";
        gxkfbxq();
    }

    private void sxkfbxx(string? preferredPath = null)
    {
        installations = SdkRunner.DiscoverAll().ToArray();
        string? wanted = preferredPath ?? selectedSdk?.Path;
        selectedSdk = installations.FirstOrDefault(item => wanted is not null && string.Equals(item.Path, wanted, StringComparison.OrdinalIgnoreCase))
            ?? installations.FirstOrDefault();
        var xuanzeXiangJi = installations.Select(item => new SdkChoice(item)).ToArray();
        updatingSdk = true;
        _kaifabaoXuanzejihe.ItemsSource = xuanzeXiangJi;
        _kaifabaoXuanzejihe.SelectedItem = xuanzeXiangJi.FirstOrDefault(choice => ReferenceEquals(choice.Installation, selectedSdk));
        updatingSdk = false;
        _kaifabaoXuanzejihe.IsEnabled = installations.Length > 0;
        _kaifabaoXuanzejihe.IsVisible = installations.Length > 0;
        sdkStatus.Text = installations.Length > 0 ? $"检测到 {installations.Length} 个 ESP-IDF 安装" : "未检测到 ESP-IDF，可点击下方按钮下载并安装。";
        installSdkButton.Content = installations.Length > 0 ? "安装其他 IDF 版本…" : "下载并安装 ESP-IDF";
        gxkfbxq();
    }

    private void gxkfbxq()
    {
        sdkPath.Text = selectedSdk?.Path ?? "";
        sdkPath.IsVisible = selectedSdk is not null;
        string? wenti = framework == ProjectFrameworks.EspIdf ? SdkIssue() : null;
        compatibilityNote.IsVisible = framework == ProjectFrameworks.EspIdf && (selectedSdk is not null || wenti is not null);
        compatibilityNote.Foreground = wenti is not null ? Brush.Parse("#A8661A") : Muted;
        compatibilityNote.Text = wenti ?? $"已适配 ESP-IDF {selectedSdk?.Version}：将生成该版本对应的工程与源码。";
        gxqdzt();
    }

    private string? SdkIssue()
    {
        if (selectedSdk is null) return "请先安装并选择 ESP-IDF，或改用 PlatformIO。";
        if (!IdfVersionSupport.TryGetProfile(selectedSdk.Version, out var peizhiZiliao))
            return $"所选 ESP-IDF {selectedSdk.Version} 不在适配范围（{IdfVersionSupport.SupportedRange}）内，请选择其他版本。";
        if (selectedChip is not null && !IdfVersionSupport.SupportsTarget(peizhiZiliao.Version, selectedChip.Target))
            return $"ESP-IDF {peizhiZiliao.Version} 不支持 {selectedChip.Name}，请选择其他版本。";
        return null;
    }

    private void gxqdzt()
    {
        bool sdkReady = framework != ProjectFrameworks.EspIdf || SdkIssue() is null;
        bool preview=selectedChip?.Target is "esp32h4" or "esp32h21";
        bool ready = selectedChip is not null && _xuanzhongFengzhuang is not null && (sdkReady||preview);
        startButton.IsEnabled = ready;
        if (selectedChip is null)
        {
            summary.Text = "请选择芯片和封装";
            return;
        }
        DevicePackage? fengzhuang = _xuanzhongFengzhuang is null ? null : PackageCatalog.ForTarget(selectedChip.Target).FirstOrDefault(item => item.Id == _xuanzhongFengzhuang);
        summary.Text = fengzhuang is null
            ? $"{selectedChip.Name} · 请选择封装"
              : preview ? $"{selectedChip.Name} · 封装预览（引脚功能及 SDK 正式支持待确认）"
              : !sdkReady
                ? $"{selectedChip.Name} · {fengzhuang.Name} · 请先选择兼容的 ESP-IDF 版本"
                : $"{selectedChip.Name} · {fengzhuang.Name} · {ProjectFrameworks.DisplayName(framework)}";
    }

    private void qdpz()
    {
        if (!startButton.IsEnabled || selectedChip is null || _xuanzhongFengzhuang is null) return;
        string kaifabaoLujingZhi = framework == ProjectFrameworks.EspIdf ? selectedSdk?.Path ?? "" : "";
        StartRequested?.Invoke(new NewProjectSelection(selectedChip.Target, _xuanzhongFengzhuang, framework, kaifabaoLujingZhi));
    }

    private async Task ybazkfb()
    {
        Window? suoyouzhe = TopLevel.GetTopLevel(this) as Window;
        if (suoyouzhe is null) return;
        szts("正在准备 ESP-IDF 安装…");
        try
        {
            string? yianzhuangXiang = await EspIdfSetupDialog.InstallAsync(suoyouzhe, selectedSdk?.Version ?? EspIdfInstaller.DefaultIdfVersion, selectedChip?.Target);
            if (yianzhuangXiang is null) { szts(null); return; }
            sxkfbxx(yianzhuangXiang);
            szts("ESP-IDF 安装完成，已自动选择新版本。");
        }
        catch (Exception yichang)
        {
            szts("ESP-IDF 安装失败：" + yichang.Message, true);
        }
    }

    private void szts(string? message, bool error = false)
    {
        notice.IsVisible = !string.IsNullOrEmpty(message);
        notice.Text = message ?? "";
        notice.Foreground = error ? Brush.Parse("#B4402F") : Muted;
    }

    private static void Secondary(Button button)
    {
        button.Background = Panel;
        button.BorderBrush = Edge;
        button.BorderThickness = new Thickness(1);
        button.Foreground = Ink;
        button.Padding = new Thickness(12, 6);
        button.CornerRadius = new CornerRadius(8);
        button.FontSize = 12.5;
    }

    private sealed record SdkChoice(SdkInstallation Installation)
    {
        public override string ToString() => $"{Installation.Version}  ·  {Installation.Path}";
    }
}
