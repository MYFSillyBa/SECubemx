using Avalonia;
using Avalonia.Controls;
using Avalonia.Automation;
using Avalonia.Layout;
using Avalonia.Media;
using ESP32CubeMX.Updater;

namespace ESP32CubeMX.Desktop;

internal enum UpdateChoice
{
    Cancel,
    InstallNow,
    InstallLater
}

internal sealed record UpdateDialogResult(UpdateChoice Choice, string? InstallerPath = null, string? Error = null, bool DownloadStarted = false, bool ConfirmUnsigned = false);

internal sealed class UpdateDialog : Window
{
    private static readonly IBrush Ink = Ui.Ink, Muted = Ui.Muted, Accent = Ui.Accent, Panel = Ui.Panel, Edge = Ui.Edge, Subtle = Ui.Subtle;
    private readonly UpdateManager updater;
    private readonly ReleaseUpdate release;
    private readonly Version current;
    private readonly CancellationToken lifetime;
    private readonly bool resumePrepared;
    private readonly TaskCompletionSource<UpdateDialogResult> completion = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private CancellationTokenSource? downloadCts;
    private ProgressBar? progressBar;
    private TextBlock? progressDetail, progressCounter, progressHint, errorText;
    private Button? progressButton;
     private bool downloading, downloadStarted, allowClose;
    private string? error;

    public UpdateDialog(UpdateManager updater, ReleaseUpdate release, Version current, CancellationToken lifetime, bool resumePrepared)
    {
        this.updater = updater;
        this.release = release;
        this.current = current;
        this.lifetime = lifetime;
        this.resumePrepared = resumePrepared;
        Title = release.ForceUpdate ? "发现重要更新" : "软件更新";
        Icon = Ui.AppIcon;
        Width = 600;
        SizeToContent = SizeToContent.Height;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        CanResize = false;
        ShowInTaskbar = false;
        Background = Panel;
        Foreground = Ink;
        FontFamily = new("Segoe UI Variable Text, Segoe UI, Microsoft YaHei UI");
        Content = BuildPrompt();
        Closing += (_, e) =>
        {
            if (allowClose) return;
            if (downloading)
            {
                e.Cancel = true;
                if (progressButton is not null)
                {
                    progressButton.IsEnabled = false;
                    progressButton.Content = "正在取消…";
                }
                downloadCts?.Cancel();
                return;
            }
            allowClose = true;
            completion.TrySetResult(new UpdateDialogResult(UpdateChoice.Cancel, null, error, downloadStarted));
        };
        Closed += (_, _) => downloadCts?.Dispose();
        if (resumePrepared) Opened += (_, _) => BeginCacheRecovery();
    }

    public async Task<UpdateDialogResult> ShowForResultAsync(Window owner)
    {
        try
        {
            await ShowDialog(owner);
        }
        catch (Exception e)
        {
            if (completion.Task.IsCompletedSuccessfully) return await completion.Task;
            return new UpdateDialogResult(UpdateChoice.Cancel, null, e.Message, downloadStarted);
        }
        if (completion.Task.IsCompletedSuccessfully) return await completion.Task;
        return new UpdateDialogResult(UpdateChoice.Cancel, null, error, downloadStarted);
    }

    private Control BuildPrompt()
    {
        var panel = new StackPanel { Margin = new Thickness(26, 24, 26, 22), Spacing = 16 };
        var heading = new StackPanel { Spacing = 6 };
        heading.Children.Add(new Border
        {
            Background = Ui.BrandYellowSoft, CornerRadius = new CornerRadius(20), Padding = new Thickness(10, 4),
            HorizontalAlignment = HorizontalAlignment.Left,
            Child = new TextBlock { Text = release.ForceUpdate ? "重要更新" : "发现新版本", FontSize = 11, FontWeight = FontWeight.SemiBold, Foreground = Ui.BrandYellowInk }
        });
        heading.Children.Add(new TextBlock { Text = $"SECubemx {release.Version.ToString(3)}", FontSize = 22, FontWeight = FontWeight.SemiBold, Foreground = Ink });
        heading.Children.Add(new TextBlock { Text = $"当前版本 {current.ToString(3)}   →   最新版本 {release.Version.ToString(3)}", FontSize = 12, Foreground = Muted });
        panel.Children.Add(heading);

        var noteText = new StackPanel { Spacing = 6 };
        AddNotes(noteText, release.Notes);
        panel.Children.Add(new Border
        {
            Background = Subtle, BorderBrush = Edge, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(10),
            Padding = new Thickness(16, 14),
            Child = new ScrollViewer { MaxHeight = 230, Content = noteText }
        });

        panel.Children.Add(new TextBlock{Text="先下载并校验更新包；准备完成后由你确认重启和安装。软件不会自动执行下载的安装程序。",TextWrapping=TextWrapping.Wrap,Foreground=Muted,FontSize=12.5});
        if(error is not null)panel.Children.Add(new TextBlock{Text=error,TextWrapping=TextWrapping.Wrap,Foreground=Brush.Parse("#B4402F"),FontSize=12});
        var startup = new CheckBox { Content = "每 1 分钟自动检测更新", IsChecked = updater.StartupCheckEnabled, FontSize = 12.5, Foreground = Ink };
        startup.IsCheckedChanged += (_, _) => updater.StartupCheckEnabled = startup.IsChecked == true;
        panel.Children.Add(startup);

        var footer = new Grid { ColumnDefinitions = new("*,Auto"), ColumnSpacing = 16 };
        if (!release.HasInstaller)
            footer.Children.Add(new TextBlock { Text = "该版本暂未提供可用安装包。", FontSize = 12, Foreground = Muted, VerticalAlignment = VerticalAlignment.Center, TextWrapping = TextWrapping.Wrap });
        var actions = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, HorizontalAlignment = HorizontalAlignment.Right };
        var cancel = SecondaryButton("取消");
        cancel.IsCancel = true;
        cancel.Click += (_, _) => Finish(new UpdateDialogResult(UpdateChoice.Cancel));
        var later = SecondaryButton("稍后");
        AutomationProperties.SetAutomationId(later,"UpdateDeferBeforeDownload");
        later.Click += (_, _) => Finish(new UpdateDialogResult(UpdateChoice.Cancel));
        var now = PrimaryButton("下载并校验");
        AutomationProperties.SetAutomationId(now,"UpdateDownload");
        now.IsEnabled = release.HasInstaller;
        now.Click += (_, _) => StartDownload();
        actions.Children.Add(cancel);
        actions.Children.Add(later);
        actions.Children.Add(now);
        Grid.SetColumn(actions, 1);
        footer.Children.Add(actions);
        panel.Children.Add(footer);
        return panel;
    }

    private Control BuildProgress(bool recovering=false)
    {
        var panel = new StackPanel { Margin = new Thickness(26, 24, 26, 22), Spacing = 14 };
        panel.Children.Add(new TextBlock { Text = recovering?"检查已准备的更新":"正在下载更新", FontSize = 20, FontWeight = FontWeight.SemiBold, Foreground = Ink });
        panel.Children.Add(new TextBlock { Text = $"SECubemx {release.Version.ToString(3)}   ·   当前版本 {current.ToString(3)}", FontSize = 12, Foreground = Muted });
        progressDetail = new TextBlock { Text = recovering?"正在检查本地缓存…":"正在连接更新服务器…", FontSize = 13, Foreground = Ink };
        progressCounter = new TextBlock { Text = $"0% · 0.0 / {release.Size / 1048576.0:F1} MB", FontSize = 12, Foreground = Muted, HorizontalAlignment = HorizontalAlignment.Right };
        var labels = new Grid { ColumnDefinitions = new("*,Auto"), ColumnSpacing = 12 };
        labels.Children.Add(progressDetail);
        Grid.SetColumn(progressCounter, 1);
        labels.Children.Add(progressCounter);
        panel.Children.Add(labels);
        progressBar = new ProgressBar { Minimum = 0, Maximum = 100, Value = 0, Height = 8, MinHeight = 8, Foreground = Accent, Background = Brush.Parse("#E4EEF1") };
        panel.Children.Add(progressBar);
        progressHint = new TextBlock
        {
            Text = recovering?"只检查本地文件，不会自动下载或安装。":"下载完成后检查完整性和数字签名，等待你的安装确认。",
            FontSize = 12, Foreground = Muted, TextWrapping = TextWrapping.Wrap
        };
        panel.Children.Add(progressHint);
        errorText = new TextBlock { Text = "", FontSize = 12, Foreground = Brush.Parse("#B4402F"), TextWrapping = TextWrapping.Wrap, IsVisible = false };
        panel.Children.Add(errorText);
        var actions = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
        progressButton = SecondaryButton(recovering?"取消":"取消下载");
        progressButton.Click += (_, _) => OnProgressButtonClick();
        actions.Children.Add(progressButton);
        panel.Children.Add(actions);
        return panel;
    }

    // "Later" never triggers a download. Even a scheduled startup recovery checks
    // the cached file only, and cannot make the final install choice for the user.
    private void StartDownload()=>BeginPreparation(false);
    private void BeginCacheRecovery()=>BeginPreparation(true);
    private void BeginPreparation(bool recovering)
    {
        if(downloading||allowClose)return;
        downloading=true;error=null;if(!recovering)downloadStarted=true;
        downloadCts?.Dispose();downloadCts=CancellationTokenSource.CreateLinkedTokenSource(lifetime);
        Title=recovering?"软件更新":"正在下载更新";
        Content=BuildProgress(recovering);
        _=PrepareAsync(recovering);
    }
    private async Task PrepareAsync(bool recovering)
    {
        try
        {
            var token=downloadCts!.Token;
            string? path;
            if(recovering)
            {
                path=await Task.Run(()=>updater.CachedInstaller(release),token);
                token.ThrowIfCancellationRequested();
                if(path is null)
                {
                    downloading=false;
                    error="之前准备的更新文件不存在或校验失败。若仍需更新，请手动重新下载。";
                    Content=BuildPrompt();return;
                }
            }
            else path=await updater.DownloadAsync(release,new Progress<long>(UpdateProgress),token);
            if(progressDetail!=null)progressDetail.Text="已下载 · 正在验证完整性与签名…";
            if(progressBar!=null){progressBar.Value=100;progressBar.IsIndeterminate=true;}
            var inspection=await Task.Run(()=>UpdateManager.InspectInstaller(release,path),token);
            token.ThrowIfCancellationRequested();downloading=false;
            if(!inspection.IntegrityVerified){ShowFailure("更新包完整性校验未通过，不能安装。");return;}
            Title="软件更新";Content=BuildReady(path,inspection);
        }
        catch(OperationCanceledException){Finish(new UpdateDialogResult(UpdateChoice.Cancel,null,null,downloadStarted));}
        catch(Exception ex){ShowFailure(ex.Message);}
    }

    private Control BuildReady(string path,InstallerInspection inspection)
    {
        var panel=new StackPanel{Margin=new Thickness(26,24,26,22),Spacing=15};
        var heading=new TextBlock{Text="更新已下载",FontSize=22,FontWeight=FontWeight.SemiBold,Foreground=Ink};
        AutomationProperties.SetAutomationId(heading,"UpdateReady");
        panel.Children.Add(heading);
        if(resumePrepared&&updater.RecoveredInterruptedInstall)panel.Children.Add(new TextBlock{Text=$"上次重启更新未完成，当前仍运行 {current.ToString(3)}。请重新确认后再安装。",TextWrapping=TextWrapping.Wrap,Foreground=Muted,FontSize=12});
        panel.Children.Add(new TextBlock{Text=$"当前 {current.ToString(3)}  →  待安装 {release.Version.ToString(3)}",Foreground=Muted,FontSize=12});
        var trusted=inspection.Signature==InstallerSignatureStatus.Trusted;
        var unsigned=inspection.Signature==InstallerSignatureStatus.Unsigned;
        var status=new StackPanel{Spacing=8};
        status.Children.Add(new TextBlock{Text="✓  SHA-256 完整性校验通过",Foreground=Brush.Parse("#176D55"),FontWeight=FontWeight.SemiBold});
        string signature=inspection.Signature switch{
            InstallerSignatureStatus.Trusted=>"数字签名已通过 Windows 验证",
            InstallerSignatureStatus.Unsigned=>"未签名 · Windows 无法验证发布者",
            InstallerSignatureStatus.Invalid=>"数字签名无效 · 已阻止安装",
            _=>"数字签名无法验证 · 已阻止安装"};
        var sig=new TextBlock{Text=signature,TextWrapping=TextWrapping.Wrap,Foreground=trusted?Brush.Parse("#176D55"):Brush.Parse("#9D4D20"),FontWeight=FontWeight.SemiBold};
        AutomationProperties.SetAutomationId(sig,"UpdateSignature");status.Children.Add(sig);
        if(!string.IsNullOrWhiteSpace(inspection.Publisher))status.Children.Add(new TextBlock{Text="发布者："+inspection.Publisher,TextWrapping=TextWrapping.Wrap,Foreground=Muted,FontSize=12});
        status.Children.Add(new TextBlock{Text="SHA-256 只确认文件与发布信息一致，不能证明发布者可信。安装时仍由 Windows 执行正常的安全检查。",TextWrapping=TextWrapping.Wrap,Foreground=Muted,FontSize=12});
        if(!trusted&&!unsigned&&!string.IsNullOrWhiteSpace(inspection.Detail))
            status.Children.Add(new TextBlock{Text=inspection.Detail,TextWrapping=TextWrapping.Wrap,Foreground=Muted,FontSize=11});
        panel.Children.Add(new Border{Child=status,Background=Subtle,BorderBrush=Edge,BorderThickness=new Thickness(1),Padding=new Thickness(15),CornerRadius=new CornerRadius(8)});
        panel.Children.Add(new TextBlock{Text=trusted||unsigned?"确认后将先请求保存当前工程并启动 Windows 安装程序；完成后重新打开 SECubemx。选择稍后将保留已校验的更新包，软件可继续使用；下次打开时仍需确认。":"请从项目发布渠道获取可验证的有效安装包。软件不会运行此文件。",TextWrapping=TextWrapping.Wrap,Foreground=Muted,FontSize=12});
        var actions=new StackPanel{Orientation=Orientation.Horizontal,Spacing=8,HorizontalAlignment=HorizontalAlignment.Right};
        var cancel=SecondaryButton("取消");cancel.IsCancel=true;
        cancel.Click+=(_,_)=>Finish(new UpdateDialogResult(UpdateChoice.Cancel,null,null,downloadStarted));
        actions.Children.Add(cancel);
        var later=SecondaryButton("稍后");
        AutomationProperties.SetAutomationId(later,"UpdateDeferPrepared");
        later.IsEnabled=trusted||unsigned;
        later.Click+=(_,_)=>Finish(new UpdateDialogResult(UpdateChoice.InstallLater,path,null,downloadStarted));
        actions.Children.Add(later);
        var install=PrimaryButton("重启并更新");
        AutomationProperties.SetAutomationId(install,"UpdateRestart");
        install.IsEnabled=trusted;
        CheckBox? consent=null;
        if(unsigned)
        {
            consent=new CheckBox{Content="我已了解未签名文件的发布者无法验证，仍要继续。",FontSize=12,IsChecked=false};
            AutomationProperties.SetAutomationId(consent,"UpdateUnsignedConsent");
            consent.IsCheckedChanged+=(_,_)=>install.IsEnabled=consent.IsChecked==true;
            panel.Children.Add(consent);
        }
        install.Click+=(_,_)=>{
            bool confirmUnsigned=unsigned&&consent?.IsChecked==true;
            if(!trusted&&!confirmUnsigned)return;
            Finish(new UpdateDialogResult(UpdateChoice.InstallNow,path,null,downloadStarted,confirmUnsigned));
        };
        actions.Children.Add(install);panel.Children.Add(actions);return panel;
    }

    private void UpdateProgress(long bytes)
    {
        if (allowClose || !downloading || progressBar is null || progressDetail is null || progressCounter is null) return;
        double percent = release.Size <= 0 ? 0 : Math.Clamp(bytes * 100.0 / release.Size, 0, 100);
        progressBar.Value = percent;
        progressDetail.Text = percent >= 100 ? "下载完成，正在校验更新包…" : "正在下载更新包…";
        progressCounter.Text = $"{percent:F0}% · {Math.Max(bytes, 0) / 1048576.0:F1} / {release.Size / 1048576.0:F1} MB";
    }

    private void OnProgressButtonClick()
    {
        if (downloading)
        {
            if (progressButton is not null)
            {
                progressButton.IsEnabled = false;
                progressButton.Content = "正在取消…";
            }
            downloadCts?.Cancel();
            return;
        }
        Finish(new UpdateDialogResult(UpdateChoice.Cancel, null, error, downloadStarted));
    }

    private void ShowFailure(string message)
    {
        downloading = false;
        error = message;
        if (progressDetail is not null) progressDetail.Text = "准备更新失败";
        if (progressBar is not null) progressBar.IsIndeterminate=false;
        if (progressHint is not null) progressHint.Text = "请检查网络、安装包或发布信息后重试。未执行任何安装。";
        if (errorText is not null)
        {
            errorText.Text = message;
            errorText.IsVisible = true;
        }
        if (progressButton is not null)
        {
            progressButton.Content = "关闭";
            progressButton.IsEnabled = true;
        }
    }

    private void Finish(UpdateDialogResult result)
    {
        if (completion.Task.IsCompleted) return;
        allowClose = true;
        completion.TrySetResult(result);
        Close();
    }

    private static void AddNotes(StackPanel target, string notes)
    {
        if (string.IsNullOrWhiteSpace(notes))
        {
            target.Children.Add(new TextBlock { Text = "该版本暂无详细说明。", FontSize = 13, Foreground = Muted, TextWrapping = TextWrapping.Wrap });
            return;
        }
        var lines = notes.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n').Select(line => line.Trim()).Where(line => line.Length > 0).ToList();
        if (lines.Count > 0 && lines[0].StartsWith("#")) lines.RemoveAt(0);
        foreach (var line in lines)
        {
            if (line.StartsWith("#"))
            {
                target.Children.Add(new TextBlock { Text = line.TrimStart('#').Trim(), FontSize = 13.5, FontWeight = FontWeight.SemiBold, Foreground = Ink, Margin = new Thickness(0, 4, 0, 0) });
            }
            else if (line.StartsWith("- ") || line.StartsWith("* "))
            {
                var row = new Grid { ColumnDefinitions = new("Auto,*"), ColumnSpacing = 8 };
                row.Children.Add(new TextBlock { Text = "•", FontSize = 14, Foreground = Accent, VerticalAlignment = VerticalAlignment.Top });
                var text = new TextBlock { Text = line[2..].Trim(), FontSize = 13, Foreground = Ink, TextWrapping = TextWrapping.Wrap };
                Grid.SetColumn(text, 1);
                row.Children.Add(text);
                target.Children.Add(row);
            }
            else
            {
                target.Children.Add(new TextBlock { Text = line, FontSize = 13, Foreground = Ink, TextWrapping = TextWrapping.Wrap });
            }
        }
        if (target.Children.Count == 0)
            target.Children.Add(new TextBlock { Text = "该版本暂无详细说明。", FontSize = 13, Foreground = Muted, TextWrapping = TextWrapping.Wrap });
    }

    private static Button SecondaryButton(string label) => new()
    {
        Content = label, Background = Panel, BorderBrush = Edge, BorderThickness = new Thickness(1),
        Foreground = Ink, Padding = new Thickness(14, 7), CornerRadius = new CornerRadius(8), FontSize = 12.5
    };

    private static Button PrimaryButton(string label) => new()
    {
        Content = label, Background = Accent, BorderThickness = new Thickness(0),
        Foreground = Brushes.White, Padding = new Thickness(16, 7), CornerRadius = new CornerRadius(8),
        FontSize = 12.5, FontWeight = FontWeight.SemiBold
    };
}
