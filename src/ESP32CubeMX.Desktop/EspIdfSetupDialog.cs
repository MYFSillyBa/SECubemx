using System.Diagnostics;
using System.Text;
using System.Text.RegularExpressions;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using ESP32CubeMX.Core;

namespace ESP32CubeMX.Desktop;

internal sealed class EspIdfSetupDialog : Window
{
    private static readonly IBrush Ink = Ui.Ink, Muted = Ui.Muted, Accent = Ui.Accent, Panel = Ui.Panel, Edge = Ui.Edge, Subtle = Ui.Subtle;
    private readonly ComboBox versionBox = new() { HorizontalAlignment = HorizontalAlignment.Stretch, FontSize = 12.5, MaxDropDownHeight = 360 };
    private readonly TextBox pathBox = new() { Text = EspIdfInstaller.DefaultBasePath, FontSize = 12.5 };
    private readonly CheckBox consent = new() { Content = "我同意下载并安装 ESP-IDF 及相关工具链", FontSize = 12.5, Foreground = Ink };
    private readonly Button installButton = new() { Content = "下载并安装" };
    private readonly Button cancelButton = new() { Content = "取消" };
    private readonly TextBlock versionNote = new() { FontSize = 12, Foreground = Muted, TextWrapping = TextWrapping.Wrap };
    private readonly TextBlock setupError = new() { FontSize = 12, Foreground = Brush.Parse("#B4402F"), TextWrapping = TextWrapping.Wrap, IsVisible = false };
    private readonly string? target;
    private readonly List<string> logLines = [];
    private readonly CancellationTokenSource lifetime = new();
    private ProgressBar? progressBar;
    private TextBlock? progressStatus;
    private TextBlock? progressError;
    private Button? closeButton;
    private TextBlock? logText;
    private ScrollViewer? logScroll;
    private bool installing;

    public static async Task<string?> InstallAsync(Window owner, string? initialVersion = null, string? target = null)
    {
        var duihuakuang = new EspIdfSetupDialog(initialVersion, target);
        return await duihuakuang.ShowDialog<string?>(owner);
    }

    private EspIdfSetupDialog(string? initialVersion, string? target)
    {
        this.target = target;
        Title = "安装 ESP-IDF";
        Icon = Ui.AppIcon;
        Width = 720;
        SizeToContent = SizeToContent.Height;
        CanResize = false;
        ShowInTaskbar = false;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        Background = Panel;
        Foreground = Ink;
        FontFamily = new("Segoe UI Variable Text, Segoe UI, Microsoft YaHei UI");

        var available = EspIdfInstaller.VersionOptions
            .Where(option => target is null || IdfVersionSupport.SupportsTarget(option.Version, target))
            .ToArray();
        if (available.Length == 0) available = EspIdfInstaller.VersionOptions.ToArray();
        versionBox.ItemsSource = available;
        EspIdfVersionOption? initial = null;
        if (!string.IsNullOrWhiteSpace(initialVersion))
        {
            initial = available.FirstOrDefault(option => string.Equals(option.Version, initialVersion.Trim(), StringComparison.OrdinalIgnoreCase));
        }
        versionBox.SelectedItem = initial ?? available[0];

        Secondary(installButton);
        Secondary(cancelButton);
        installButton.Background = Accent;
        installButton.Foreground = Brushes.White;
        installButton.BorderThickness = new Thickness(0);
        installButton.FontWeight = FontWeight.SemiBold;
        installButton.Padding = new Thickness(18, 8);
        cancelButton.Padding = new Thickness(16, 8);
        cancelButton.IsCancel = true;
        installButton.IsDefault = true;

        var heading = new StackPanel
        {
            Spacing = 4,
            Children =
            {
                new TextBlock { Text = "安装 ESP-IDF", FontSize = 23, FontWeight = FontWeight.SemiBold, Foreground = Ink },
                new TextBlock { Text = $"由 Espressif 官方 ESP-IDF Installation Manager 自动下载并安装。软件已适配 ESP-IDF {IdfVersionSupport.SupportedRange}。", FontSize = 12.5, Foreground = Muted, TextWrapping = TextWrapping.Wrap }
            }
        };

        var fields = new StackPanel { Spacing = 9 };
        fields.Children.Add(Label("ESP-IDF 版本"));
        fields.Children.Add(versionBox);
        fields.Children.Add(versionNote);
        if (target is not null)
            fields.Children.Add(new TextBlock { Text = $"仅列出支持 {ChipCatalog.Get(target).Name} 的版本。安装后，软件会按所选版本生成对应的依赖、构建配置与源码。", FontSize = 11.5, Foreground = Muted, TextWrapping = TextWrapping.Wrap });
        fields.Children.Add(new Border { Height = 1, Background = Edge, Margin = new Thickness(0, 4) });
        fields.Children.Add(Label("安装根目录"));
        var browse = SecondaryButton("更改…");
        var pathRow = new Grid { ColumnDefinitions = new("*,Auto"), ColumnSpacing = 8 };
        pathRow.Children.Add(pathBox);
        Grid.SetColumn(browse, 1);
        pathRow.Children.Add(browse);
        fields.Children.Add(pathRow);
        fields.Children.Add(new TextBlock { Text = "ESP-IDF 版本文件与工具链会安装到该目录下，不会覆盖其他已安装的版本。", FontSize = 11.5, Foreground = Muted, TextWrapping = TextWrapping.Wrap });

        var laiyuan = new StackPanel { Spacing = 8 };
        laiyuan.Children.Add(Label("下载地址（自动选择）"));
        laiyuan.Children.Add(new TextBlock { Text = "开始下载时先 ping www.google.com：连通时使用官方源，不通时自动使用国内镜像，不需要用户手动选择。", FontSize = 12, Foreground = Muted, TextWrapping = TextWrapping.Wrap });
        laiyuan.Children.Add(LinkRow("官方地址", EspIdfInstaller.Official.EimCliUrl));
        laiyuan.Children.Add(new Border { Height = 1, Background = Edge });
        laiyuan.Children.Add(LinkRow("国内镜像", EspIdfInstaller.Mirror.EimCliUrl));

        var anniuJi = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 2, 0, 0) };
        anniuJi.Children.Add(cancelButton);
        anniuJi.Children.Add(installButton);

        var zhuti = new StackPanel { Margin = new Thickness(26, 22, 26, 22), Spacing = 13 };
        zhuti.Children.Add(heading);
        zhuti.Children.Add(Group(fields));
        zhuti.Children.Add(Group(laiyuan));
        zhuti.Children.Add(new TextBlock { Text = "安装可能需要下载数 GB 的源码和工具链，并等待几分钟。请保持网络连接，安装期间请勿关闭窗口。", FontSize = 12, Foreground = Muted, TextWrapping = TextWrapping.Wrap });
        zhuti.Children.Add(consent);
        zhuti.Children.Add(setupError);
        zhuti.Children.Add(anniuJi);
        Content = zhuti;

        versionBox.SelectionChanged += (_, _) =>
        {
            UpdateVersionNote();
            UpdateSetupState();
        };
        pathBox.TextChanged += (_, _) => UpdateSetupState();
        consent.IsCheckedChanged += (_, _) => UpdateSetupState();
        browse.Click += async (_, _) => await BrowseAsync();
        installButton.Click += (_, _) => StartInstall();
        cancelButton.Click += (_, _) => Close(null);
        Closing += (_, args) => { if (installing) args.Cancel = true; };
        Closed += (_, _) => lifetime.Dispose();
        UpdateVersionNote();
        UpdateSetupState();
    }

    private void UpdateVersionNote()
    {
        versionNote.Text = versionBox.SelectedItem is EspIdfVersionOption xuanxiang
            ? $"{xuanxiang.Description}。软件会按此版本生成对应的工程配置与源码。"
            : "";
    }

    private void UpdateSetupState()
    {
        setupError.IsVisible = false;
        installButton.IsEnabled = consent.IsChecked == true && versionBox.SelectedItem is EspIdfVersionOption && !string.IsNullOrWhiteSpace(pathBox.Text);
    }

    private async Task BrowseAsync()
    {
        try
        {
            var folders = await StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions { Title = "选择 ESP-IDF 安装根目录", AllowMultiple = false });
            if (folders.FirstOrDefault()?.TryGetLocalPath() is string wenjianjia) pathBox.Text = wenjianjia;
        }
        catch (Exception yichang)
        {
            ShowSetupError("无法打开文件夹选择器：" + yichang.Message);
        }
    }

    private void ShowSetupError(string message)
    {
        setupError.Text = message;
        setupError.IsVisible = true;
    }

    private void StartInstall()
    {
        if (installing || versionBox.SelectedItem is not EspIdfVersionOption xuanxiang) return;
        string rawPath = pathBox.Text?.Trim() ?? "";
        if (rawPath.Length == 0 || consent.IsChecked != true) return;
        string jichuLujing;
        try { jichuLujing = Path.GetFullPath(rawPath); }
        catch (Exception yichang) when (yichang is ArgumentException or NotSupportedException or PathTooLongException)
        {
            ShowSetupError("安装目录路径无效。");
            return;
        }
        string trimmed = jichuLujing.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        string? gen = Path.GetPathRoot(jichuLujing)?.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        if (string.Equals(trimmed, gen, StringComparison.OrdinalIgnoreCase))
        {
            ShowSetupError("请不要直接安装到磁盘根目录，请选择专用文件夹。");
            return;
        }
        if (File.Exists(jichuLujing))
        {
            ShowSetupError("安装目录指向了一个文件，请选择文件夹。");
            return;
        }
        installing = true;
        Title = "正在安装 ESP-IDF";
        Content = BuildProgressContent();
        _ = InstallCoreAsync(jichuLujing, xuanxiang);
    }

    private Control BuildProgressContent()
    {
        progressBar = new ProgressBar { Height = 10, Minimum = 0, Maximum = 100, IsIndeterminate = true };
        progressStatus = new TextBlock { Text = "准备中…", FontSize = 13, Foreground = Ink, TextWrapping = TextWrapping.Wrap };
        progressError = new TextBlock { FontSize = 12, Foreground = Brush.Parse("#B4402F"), TextWrapping = TextWrapping.Wrap, IsVisible = false };
        logText = new TextBlock { FontFamily = new("Cascadia Mono, Consolas"), FontSize = 10.5, Foreground = Brush.Parse("#D8E6EC"), TextWrapping = TextWrapping.Wrap };
        logScroll = new ScrollViewer
        {
            Content = logText, Height = 210, HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled,
            VerticalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Auto
        };
        closeButton = SecondaryButton("关闭");
        closeButton.IsVisible = false;
        closeButton.HorizontalAlignment = HorizontalAlignment.Right;
        closeButton.Click += (_, _) => Close(null);
        var stack = new StackPanel { Margin = new Thickness(26, 22, 26, 22), Spacing = 12 };
        stack.Children.Add(new TextBlock { Text = "正在安装 ESP-IDF", FontSize = 23, FontWeight = FontWeight.SemiBold, Foreground = Ink });
        stack.Children.Add(progressStatus);
        stack.Children.Add(progressBar);
        stack.Children.Add(progressError);
        stack.Children.Add(new Border
        {
            Background = Brush.Parse("#0F1B23"), BorderBrush = Brush.Parse("#263846"), BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(8), Padding = new Thickness(12), Child = logScroll
        });
        stack.Children.Add(closeButton);
        return stack;
    }

    private async Task InstallCoreAsync(string basePath, EspIdfVersionOption option)
    {
        try
        {
            SetProgress("正在检测下载源（ping www.google.com）…");
            EspIdfDownloadSource preferred = await EspIdfInstaller.SelectSourceAsync(lifetime.Token);
            AppendLog($"www.google.com {(preferred == EspIdfInstaller.Official ? "可达" : "不可达")}，优先使用{preferred.Name}。");
            Directory.CreateDirectory(basePath);
            EspIdfDownloadSource laiyuan = await EnsureEimCliAsync(preferred);
            AppendLog($"ESP-IDF 安装器 v{EspIdfInstaller.EimVersion} 已就绪，使用{laiyuan.Name}。");
            bool versionDirectoryExisted = Directory.Exists(Path.Combine(basePath, option.Version));
            Exception? lastError = null;
            bool installed = false;
            for (int attempt = 0; attempt < 2; attempt++)
            {
                try
                {
                    if (attempt > 0)
                    {
                        laiyuan = laiyuan == EspIdfInstaller.Official ? EspIdfInstaller.Mirror : EspIdfInstaller.Official;
                        AppendLog($"正在自动改用{laiyuan.Name}重试安装。");
                        if (!versionDirectoryExisted)
                        {
                            string partial = Path.Combine(basePath, option.Version);
                            if (Directory.Exists(partial)) Directory.Delete(partial, true);
                        }
                    }
                    await RunEimInstallAsync(basePath, option, laiyuan);
                    installed = true;
                    break;
                }
                catch (Exception exception) when (exception is not OperationCanceledException)
                {
                    lastError = exception;
                    AppendLog($"{laiyuan.Name}安装失败：{exception.Message}");
                    if (attempt == 0)
                    {
                        EspIdfDownloadSource next = laiyuan == EspIdfInstaller.Official ? EspIdfInstaller.Mirror : EspIdfInstaller.Official;
                        SetProgress($"{laiyuan.Name}安装失败，正在自动改用{next.Name}重试…");
                    }
                }
            }
            if (!installed) throw lastError ?? new InvalidOperationException("ESP-IDF 安装失败。");

            string idfPath = EspIdfInstaller.FindInstalledIdfPath(basePath, option.Version)
                ?? throw new InvalidOperationException("安装程序已结束，但没有找到 ESP-IDF 安装目录。");
            string shijiBanben = SdkRunner.ReadVersion(idfPath) ?? "未知版本";
            if (!IdfVersionSupport.IsSupported(shijiBanben))
                throw new InvalidOperationException($"安装结果为 {shijiBanben}，不在软件适配范围（{IdfVersionSupport.SupportedRange}）内。");
            if (target is not null && !IdfVersionSupport.SupportsTarget(shijiBanben, target))
                throw new InvalidOperationException($"ESP-IDF {shijiBanben} 不支持当前目标 {target}。");
            AppSettings.RememberInstalledIdf(idfPath);
            if (progressBar is not null) { progressBar.IsIndeterminate = false; progressBar.Value = 100; }
            SetProgress($"安装完成：ESP-IDF {shijiBanben} 已就绪（{laiyuan.Name}）。");
            AppendLog("安装完成：" + idfPath);
            await Task.Delay(800, lifetime.Token);
            installing = false;
            Close(idfPath);
        }
        catch (OperationCanceledException)
        {
            installing = false;
            Close(null);
        }
        catch (Exception exception)
        {
            installing = false;
            SetProgress("安装失败");
            if (progressBar is not null) progressBar.IsIndeterminate = false;
            if (progressError is not null)
            {
                progressError.IsVisible = true;
                progressError.Text = "安装失败：" + exception.Message;
            }
            AppendLog("错误：" + exception.Message);
            if (closeButton is not null) closeButton.IsVisible = true;
        }
    }

    private async Task<EspIdfDownloadSource> EnsureEimCliAsync(EspIdfDownloadSource preferred)
    {
        string cliPath = EspIdfInstaller.EimCliCachePath;
        if (EspIdfInstaller.VerifyEimCli(cliPath))
        {
            if (progressBar is not null) { progressBar.IsIndeterminate = false; progressBar.Value = 100; }
            AppendLog("已使用校验通过的 ESP-IDF 安装器缓存。");
            return preferred;
        }
        EspIdfDownloadSource laiyuan = preferred;
        for (int attempt = 0; attempt < 2; attempt++)
        {
            try
            {
                if (progressBar is not null) { progressBar.IsIndeterminate = false; progressBar.Value = 0; }
                SetProgress($"正在从{laiyuan.Name}下载 ESP-IDF 安装器…");
                var jindu = new Progress<long>(bytes =>
                {
                    double percent = Math.Min(100, bytes * 100.0 / EspIdfInstaller.EimCliSize);
                    if (progressBar is not null) { progressBar.IsIndeterminate = false; progressBar.Value = percent; }
                    if (progressStatus is not null) progressStatus.Text = $"正在从{laiyuan.Name}下载 ESP-IDF 安装器… {percent:0}%";
                });
                await EspIdfInstaller.DownloadEimCliAsync(laiyuan, cliPath, jindu, lifetime.Token);
                if (progressBar is not null) { progressBar.IsIndeterminate = false; progressBar.Value = 100; }
                return laiyuan;
            }
            catch (Exception yichang) when (yichang is not OperationCanceledException)
            {
                AppendLog($"{laiyuan.Name}下载安装器失败：{yichang.Message}");
                if (attempt == 0)
                {
                    laiyuan = laiyuan == EspIdfInstaller.Official ? EspIdfInstaller.Mirror : EspIdfInstaller.Official;
                    AppendLog($"正在自动改用{laiyuan.Name}重试下载。");
                    continue;
                }
                throw;
            }
        }
        throw new InvalidOperationException("ESP-IDF 安装器下载失败。");
    }

    private async Task RunEimInstallAsync(string basePath, EspIdfVersionOption option, EspIdfDownloadSource source)
    {
        string gongjuMulu = EspIdfInstaller.ToolsDirectory(basePath);
        Directory.CreateDirectory(gongjuMulu);
        string peizhiLujing = EspIdfInstaller.ConfigPath(basePath);
        File.WriteAllText(peizhiLujing, EspIdfInstaller.RenderConfig(basePath, source, option.Version), new UTF8Encoding(false));
        AppendLog($"使用{source.Name}安装 ESP-IDF {option.Version}（配置：{peizhiLujing}）。");
        if (progressBar is not null) { progressBar.IsIndeterminate = true; progressBar.Value = 0; }
        SetProgress($"正在使用{source.Name}下载并安装 ESP-IDF {option.Version} 及所需工具链，请稍候…");

        var psi = new ProcessStartInfo
        {
            FileName = EspIdfInstaller.EimCliCachePath,
            WorkingDirectory = basePath,
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8
        };
        psi.ArgumentList.Add("--do-not-track");
        psi.ArgumentList.Add("true");
        psi.ArgumentList.Add("--esp-idf-json-path");
        psi.ArgumentList.Add(gongjuMulu);
        psi.ArgumentList.Add("--log-file");
        psi.ArgumentList.Add(Path.Combine(basePath, "eim-install.log"));
        psi.ArgumentList.Add("install");
        psi.ArgumentList.Add("--config");
        psi.ArgumentList.Add(peizhiLujing);
        foreach (string jian in psi.Environment.Keys.Where(key =>
                     key.StartsWith("ESP_", StringComparison.OrdinalIgnoreCase)
                     || key.Equals("IDF_PATH", StringComparison.OrdinalIgnoreCase)
                     || key.Equals("IDF_TOOLS_PATH", StringComparison.OrdinalIgnoreCase)
                     || key.Equals("IDF_PYTHON_ENV_PATH", StringComparison.OrdinalIgnoreCase)).ToArray())
            psi.Environment.Remove(jian);
        psi.Environment["PYTHONUTF8"] = "1";

        using var process = new Process { StartInfo = psi };
        if (!process.Start()) throw new InvalidOperationException("无法启动 ESP-IDF 安装程序。");
        var shuchu = PumpAsync(process.StandardOutput);
        var cuowu = PumpAsync(process.StandardError);
        await process.WaitForExitAsync(lifetime.Token);
        await Task.WhenAll(shuchu, cuowu);
        if (process.ExitCode != 0) throw new InvalidOperationException($"ESP-IDF 安装程序退出码为 {process.ExitCode}，请查看上方日志末尾。");
    }

    private async Task PumpAsync(StreamReader reader)
    {
        while (await reader.ReadLineAsync() is string hangWenben) AppendLog(hangWenben);
    }

    private void AppendLog(string line)
    {
        string clean = Regex.Replace(line, @"\x1B\[[0-?]*[ -/]*[@-~]", "").TrimEnd();
        if (clean.Length == 0) return;
        logLines.Add(clean);
        if (logLines.Count > 200) logLines.RemoveRange(0, logLines.Count - 200);
        if (logText is not null) logText.Text = string.Join('\n', logLines);
        logScroll?.ScrollToEnd();
    }

    private void SetProgress(string message)
    {
        if (progressStatus is not null) progressStatus.Text = message;
    }

    private static TextBlock Label(string text) => new() { Text = text, FontSize = 12.5, FontWeight = FontWeight.SemiBold, Foreground = Ink };

    private static Border Group(Control child) => new()
    {
        Background = Subtle, BorderBrush = Edge, BorderThickness = new Thickness(1),
        CornerRadius = new CornerRadius(10), Padding = new Thickness(14), Child = child
    };

    private static Control LinkRow(string label, string url)
    {
        var hang = new Grid { ColumnDefinitions = new("*,Auto"), ColumnSpacing = 10 };
        var info = new StackPanel
        {
            Spacing = 2,
            Children =
            {
                new TextBlock { Text = label, FontSize = 12, FontWeight = FontWeight.SemiBold, Foreground = Ink },
                new TextBlock { Text = url, FontSize = 11, Foreground = Muted, TextWrapping = TextWrapping.Wrap }
            }
        };
        hang.Children.Add(info);
        var open = SecondaryButton("打开链接");
        open.Padding = new Thickness(10, 5);
        open.FontSize = 11.5;
        open.Click += (_, _) => Ui.OpenUrl(url);
        Grid.SetColumn(open, 1);
        hang.Children.Add(open);
        return hang;
    }

    private static Button SecondaryButton(string text)
    {
        var anniu = new Button { Content = text };
        Secondary(anniu);
        return anniu;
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
}
