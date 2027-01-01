using System.Reflection;
using Avalonia.Threading;
using ESP32CubeMX.Updater;
using ESP32CubeMX.Core;

namespace ESP32CubeMX.Desktop;

internal static class AppIntegration
{
    public static void Attach(MainWindow window)
    {
        var lifetime = new CancellationTokenSource();
        var lifetimeToken=lifetime.Token;
        var gengxinMenkong=new SemaphoreSlim(1,1);
        bool shezhiDakai=false;
        string? notifiedTag=null;
        var banben=Assembly.GetExecutingAssembly().GetName().Version??new Version(0,1,0);
        var updater=new UpdateManager(banben,dataDirectory:ProductIdentity.UpdatesHome);
        // This is a lightweight heartbeat only. The persisted updater due time
        // controls network checks and backs off after rate limits or failures.
        var dingshiqi=new DispatcherTimer{Interval=TimeSpan.FromSeconds(5)};
        dingshiqi.Tick+=async (_,_)=>await jczdgx(window,false);
        window.SettingsRequested+=w=>dksz(w);
        window.AiSettingsRequested+=w=>dksz(w,true);
        window.Opened+=async (_,_)=>{dingshiqi.Start();await jczdgx(window,true);};
        window.Closed+=(_,_)=>{dingshiqi.Stop();lifetime.Cancel();updater.Dispose();lifetime.Dispose();};

        async Task dksz(MainWindow w,bool openAi=false)
        {
            if(shezhiDakai||lifetimeToken.IsCancellationRequested)return;
            shezhiDakai=true;
            try
            {
                var dialog=new SettingsDialog(updater,banben,w,jcsdgx,lifetimeToken,openAi);
                var qingqiu=await dialog.ShowForResultAsync(w);
                if(qingqiu is not null)await InstallDownloadedUpdate(w,qingqiu.Release,qingqiu.InstallerPath,qingqiu.InstallAuthorized);
            }
            catch(Exception cuowu)
            {
                if(!lifetimeToken.IsCancellationRequested)await new UpdateNotesDialog("更新失败","更新未完成",cuowu.Message,null,false).ShowForOwnerAsync(w);
            }
            finally{shezhiDakai=false;}
        }

        async Task<ReleaseUpdate?> jcsdgx(IProgress<UpdateCheckProgress> progress,CancellationToken token)
        {

            await gengxinMenkong.WaitAsync(token);
            try
            {
                var release=await updater.CheckAsync(token,progress);
                if(release is not null)notifiedTag=release.Tag;
                return release;
            }
            finally{gengxinMenkong.Release();}
        }

        async Task InstallDownloadedUpdate(MainWindow w,ReleaseUpdate release,string installerPath,bool installAuthorized)
        {

            if(!installAuthorized||!await w.PrepareForCloseAsync("更新软件"))return;
            await Task.Run(()=>updater.Install(release,installerPath,installAuthorized),lifetimeToken);w.CloseAfterPreparation();
        }

        async Task jczdgx(MainWindow w,bool startup)
        {
            if(lifetimeToken.IsCancellationRequested||shezhiDakai||!w.IsEnabled||w.IsAiBusy)return;
            if(!startup&&(!updater.StartupCheckEnabled||updater.Scheduled is not null||!updater.AutomaticCheckDue))return;
            if(startup&&!updater.HasCompletedUpdate&&updater.Scheduled is null&&(!updater.StartupCheckEnabled||!updater.AutomaticCheckDue))return;
            if(!gengxinMenkong.Wait(0))return;
            bool presented=false;
            try
            {
                if(startup&&updater.HasCompletedUpdate)
                {
                    await new UpdateNotesDialog("更新完成","SECubemx 已升级至 "+banben.ToString(3),updater.CompletedUpdateNotes??"",updater.CompletedUpdateTag,true).ShowForOwnerAsync(w);
                    updater.AcknowledgeCompletedUpdate();
                }
                bool scheduled=startup&&updater.Scheduled is not null;
                if(!scheduled&&(!updater.StartupCheckEnabled||!updater.AutomaticCheckDue))return;
                var release=startup?await updater.CheckStartupAsync(lifetimeToken):await updater.CheckAsync(lifetimeToken);
                if(release is null||lifetimeToken.IsCancellationRequested||shezhiDakai||!w.IsEnabled)return;
                if(!startup&&notifiedTag==release.Tag)return; // no repeated offers after Later/Cancel
                notifiedTag=release.Tag;
                presented=true;
                var dialog=new UpdateDialog(updater,release,banben,lifetimeToken,scheduled);
                var jieguo=await dialog.ShowForResultAsync(w);
                if(jieguo.Choice==UpdateChoice.Cancel)
                {
                    if(updater.Scheduled?.Version==release.Version)updater.ClearScheduled();
                    return;
                }
                if(jieguo.InstallerPath is null){await new UpdateNotesDialog("更新失败","更新未完成","安装包未下载完成。",null,false).ShowForOwnerAsync(w);return;}
                if(jieguo.Choice==UpdateChoice.InstallLater)
                {
                    updater.Schedule(release);
                    return;
                }
                await InstallDownloadedUpdate(w,release,jieguo.InstallerPath,jieguo.InstallAuthorized);
            }
            catch(OperationCanceledException) when(lifetimeToken.IsCancellationRequested){}
            catch(Exception e){if(!lifetimeToken.IsCancellationRequested&&!shezhiDakai&&(presented||startup&&updater.Scheduled is not null))await new UpdateNotesDialog("更新失败","更新未完成",e.Message,null,false).ShowForOwnerAsync(w);}
            finally{gengxinMenkong.Release();}
        }
    }
}
