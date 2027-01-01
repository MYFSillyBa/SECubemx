using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Styling;
using Avalonia.Themes.Fluent;
using Avalonia.Media;
using Avalonia.Threading;
using System.Diagnostics;
using System.Reflection;

namespace ESP32CubeMX.Desktop;

public sealed class App : Application
{
    public override void Initialize()
    {
        Styles.Add(new FluentTheme());
        RequestedThemeVariant = ThemeVariant.Light;
        Resources["SystemAccentColor"] = Color.Parse("#28778C");
    }

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            var banben=Assembly.GetExecutingAssembly().GetName().Version??new Version(0,1,0);
            var splash=new SplashWindow(banben);
            bool handoff=false;
            // Closing the temporary splash must never trigger the application's shutdown.
            desktop.ShutdownMode=ShutdownMode.OnExplicitShutdown;
            desktop.MainWindow=splash;
            splash.Closed+=(_,_)=>{if(!handoff)desktop.Shutdown();};
            splash.Opened+=async (_,_)=>
            {
                long started=Stopwatch.GetTimestamp();
                // Let the splash paint before preparing the main window.
                await Dispatcher.UIThread.InvokeAsync(()=>{},DispatcherPriority.Background);
                if(!splash.IsVisible)return;
                var chuangkou=new MainWindow();
                string? startup=desktop.Args?.FirstOrDefault(File.Exists);
                bool stm32=ProjectFileTypes.IsStm32(startup);
                Exception? startupFailure=null;
                if(startup is not null&&!stm32)
                {
                    try{chuangkou.OpenProject(startup);}
                    catch(Exception cuowu) when(cuowu is not OutOfMemoryException and not AccessViolationException)
                    {
                        // A damaged shell-opened project must not strand the application on its splash,
                        // or leave a partly populated model in a window the user could accidentally save.
                        startupFailure=cuowu;
                        chuangkou.CloseAfterPreparation();
                        chuangkou=new MainWindow();
                    }
                }
                var remaining=TimeSpan.FromSeconds(1)-Stopwatch.GetElapsedTime(started);
                if(remaining>TimeSpan.Zero)await Task.Delay(remaining);
                if(!splash.IsVisible)return;
                AppIntegration.Attach(chuangkou);
                desktop.MainWindow=chuangkou;
                handoff=true;
                chuangkou.Show();
                splash.Close();
                desktop.ShutdownMode=ShutdownMode.OnMainWindowClose;
                if(startupFailure!=null)await ShowProjectOpenFailure(chuangkou,startup!,startupFailure);
                else if(stm32) _=chuangkou.OpenStm32Async(startup);
            };
        }

        base.OnFrameworkInitializationCompleted();
    }

    private static async Task ShowProjectOpenFailure(MainWindow owner,string path,Exception error)
    {
        string yuanyin=error switch
        {
            System.Text.Json.JsonException jsonShuju => jsonShuju.LineNumber is long hangWenben
                ? $"工程 JSON 格式不正确（第 {hangWenben+1} 行）。"
                : "工程 JSON 格式不正确，文件可能未完整保存。",
            InvalidDataException invalid => invalid.Message,
            UnauthorizedAccessException => "没有读取文件的权限。",
            IOException => "无法读取文件；请确认文件存在且可以访问。",
            _ => error.Message
        };
        if(yuanyin.Length>400)yuanyin=yuanyin[..400]+"…";
        owner.SetStatus("工程未打开，原文件未修改。");
        var duihuakuang=new Window{Title="无法打开工程",Icon=Ui.AppIcon,Width=480,SizeToContent=SizeToContent.Height,
            WindowStartupLocation=WindowStartupLocation.CenterOwner,CanResize=false,ShowInTaskbar=false,Background=Ui.Panel,Foreground=Ui.Ink};
        var back=new Button{Content="返回欢迎页",IsDefault=true,IsCancel=true,HorizontalAlignment=Avalonia.Layout.HorizontalAlignment.Right,
            Background=Ui.Accent,Foreground=Brushes.White,Padding=new Thickness(14,7)};
        back.Click+=(_,_)=>duihuakuang.Close();
        duihuakuang.Content=new StackPanel{Spacing=12,Margin=new Thickness(22),Children={
            new TextBlock{Text=Path.GetFileName(path),FontSize=17,FontWeight=FontWeight.SemiBold,TextWrapping=TextWrapping.Wrap},
            new TextBlock{Text=yuanyin,TextWrapping=TextWrapping.Wrap},
            new TextBlock{Text="原文件未修改。你可以返回欢迎页，打开备份或其他工程。",Foreground=Ui.Muted,TextWrapping=TextWrapping.Wrap},back}};
        await duihuakuang.ShowDialog(owner);
    }
}
