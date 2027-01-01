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
        var updateGate=new SemaphoreSlim(1,1);
        bool settingsOpen=false;
        string? notifiedTag=null;
        var version=Assembly.GetExecutingAssembly().GetName().Version??new Version(0,1,0);
        var updater=new UpdateManager(version,dataDirectory:Path.Combine(ProductIdentity.DataHome,"Updates"));
        // This is a lightweight heartbeat only. The persisted updater due time
        // controls network checks and backs off after rate limits or failures.
        var timer=new DispatcherTimer{Interval=TimeSpan.FromSeconds(5)};
        timer.Tick+=async (_,_)=>await CheckAutomaticUpdate(window,false);
        window.SettingsRequested+=w=>OpenSettings(w);
        window.AiSettingsRequested+=w=>OpenSettings(w,true);
        window.Opened+=async (_,_)=>{timer.Start();await CheckAutomaticUpdate(window,true);};
        window.Closed+=(_,_)=>{timer.Stop();lifetime.Cancel();updater.Dispose();lifetime.Dispose();};

        async Task OpenSettings(MainWindow w,bool openAi=false)
        {
            if(settingsOpen||lifetimeToken.IsCancellationRequested)return;
            settingsOpen=true;
            try
            {
                var dialog=new SettingsDialog(updater,version,w,CheckManualUpdate,lifetimeToken,openAi);
                var request=await dialog.ShowForResultAsync(w);
                if(request is not null)await InstallDownloadedUpdate(w,request.Release,request.InstallerPath,request.InstallAuthorized);
            }
            catch(Exception error)
            {
                if(!lifetimeToken.IsCancellationRequested)await new UpdateNotesDialog("更新失败","更新未完成",error.Message,null,false).ShowForOwnerAsync(w);
            }
            finally{settingsOpen=false;}
        }

        async Task<ReleaseUpdate?> CheckManualUpdate(IProgress<UpdateCheckProgress> progress,CancellationToken token)
        {

            await updateGate.WaitAsync(token);
            try
            {
                var release=await updater.CheckAsync(token,progress);
                if(release is not null)notifiedTag=release.Tag;
                return release;
            }
            finally{updateGate.Release();}
        }

        async Task InstallDownloadedUpdate(MainWindow w,ReleaseUpdate release,string installerPath,bool installAuthorized)
        {

            if(!installAuthorized||!await w.PrepareForCloseAsync("更新软件"))return;
            await Task.Run(()=>updater.Install(release,installerPath,installAuthorized),lifetimeToken);w.CloseAfterPreparation();
        }

        async Task CheckAutomaticUpdate(MainWindow w,bool startup)
        {
            if(lifetimeToken.IsCancellationRequested||settingsOpen||!w.IsEnabled||w.IsAiBusy)return;
            if(!startup&&(!updater.StartupCheckEnabled||updater.Scheduled is not null||!updater.AutomaticCheckDue))return;
            if(startup&&!updater.HasCompletedUpdate&&updater.Scheduled is null&&(!updater.StartupCheckEnabled||!updater.AutomaticCheckDue))return;
            if(!updateGate.Wait(0))return;
            bool presented=false;
            try
            {
                if(startup&&updater.HasCompletedUpdate)
                {
                    await new UpdateNotesDialog("更新完成","SECubemx 已升级至 "+version.ToString(3),updater.CompletedUpdateNotes??"",updater.CompletedUpdateTag,true).ShowForOwnerAsync(w);
                    updater.AcknowledgeCompletedUpdate();
                }
                bool scheduled=startup&&updater.Scheduled is not null;
                if(!scheduled&&(!updater.StartupCheckEnabled||!updater.AutomaticCheckDue))return;
                var release=startup?await updater.CheckStartupAsync(lifetimeToken):await updater.CheckAsync(lifetimeToken);
                if(release is null||lifetimeToken.IsCancellationRequested||settingsOpen||!w.IsEnabled)return;
                if(!startup&&notifiedTag==release.Tag)return; // no repeated offers after Later/Cancel
                notifiedTag=release.Tag;
                presented=true;
                var dialog=new UpdateDialog(updater,release,version,lifetimeToken,scheduled);
                var result=await dialog.ShowForResultAsync(w);
                if(result.Choice==UpdateChoice.Cancel)
                {
                    if(updater.Scheduled?.Version==release.Version)updater.ClearScheduled();
                    return;
                }
                if(result.InstallerPath is null){await new UpdateNotesDialog("更新失败","更新未完成","安装包未下载完成。",null,false).ShowForOwnerAsync(w);return;}
                if(result.Choice==UpdateChoice.InstallLater)
                {
                    updater.Schedule(release);
                    return;
                }
                await InstallDownloadedUpdate(w,release,result.InstallerPath,result.InstallAuthorized);
            }
            catch(OperationCanceledException) when(lifetimeToken.IsCancellationRequested){}
            catch(Exception e){if(!lifetimeToken.IsCancellationRequested&&!settingsOpen&&(presented||startup&&updater.Scheduled is not null))await new UpdateNotesDialog("更新失败","更新未完成",e.Message,null,false).ShowForOwnerAsync(w);}
            finally{updateGate.Release();}
        }
    }
}
