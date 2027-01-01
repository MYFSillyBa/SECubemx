using System.Diagnostics;
using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace ESP32CubeMX.Updater;

public sealed record ReleaseUpdate(string Tag, Version Version, string Notes, bool ForceUpdate, long Size, string Sha256, bool PreferMirror)
{
    public bool HasInstaller => Size > 0 && Sha256 is not null && Regex.IsMatch(Sha256, @"\A[a-fA-F0-9]{64}\z");
}

public sealed record UpdateCheckProgress(int Completed,string Source,bool Reachable,bool Cached=false);

public sealed partial class UpdateManager : IDisposable
{
    public const string GitHub = "https://github.com/MYFSillyBa/SECubemx";
    public const string Gitee = "https://gitee.com/myfsillyb/esp32cubemx";
    public const string InstallerAsset = "ESP32CubeMX-Setup.exe";
    private const string ForceMarker = "<!-- esp32cubemx:force-update -->";
    private readonly Version installed;
    private readonly string home;
    private readonly HttpClient client;
    private Settings settings;
    private sealed class Settings
    {
        public bool StartupCheckEnabled { get; set; } = true;
        public ReleaseUpdate? Scheduled { get; set; }
        public ReleaseUpdate? Installing { get; set; }
    }
    private sealed record MirrorManifest(string tag, long size, string sha256, string? notes, bool force_update);
    private sealed record GitHubRelease(string tag_name, string? body, bool draft, bool prerelease, Asset[]? assets);
    private sealed record Asset(string name, string state, long size, string? digest);

    public UpdateManager(Version installedVersion,string? dataDirectory=null,HttpMessageHandler? handler=null,TimeProvider? timeProvider=null)
    {
        installed = new(installedVersion.Major,installedVersion.Minor,Math.Max(0,installedVersion.Build));
        home = dataDirectory ?? DefaultDataDirectory;
        clock=timeProvider??TimeProvider.System;
        checkState=jzjczt();
        client = new HttpClient(handler ?? new HttpClientHandler { AllowAutoRedirect=false }) { Timeout=Timeout.InfiniteTimeSpan, MaxResponseContentBufferSize=1024*1024 };
        client.DefaultRequestHeaders.UserAgent.ParseAdd("ESP32CubeMX/"+installed);
        try { settings=File.Exists(SettingsPath)?JsonSerializer.Deserialize<Settings>(File.ReadAllText(SettingsPath))??new():new(); }
        catch (JsonException) { settings=new(); }
        var changed=false;
        if(settings.Scheduled is { } scheduled && (scheduled.Version<=installed || !sfyx(scheduled))) { settings.Scheduled=null;changed=true; }
        // A new instance still running the old version means the previous
        // restart/install did not finish. Keep the verified download and let
        // the person decide when to retry, never enter an automatic launch loop.
        if(settings.Installing is { } daichuliXiang)
        {
            if(!sfyx(daichuliXiang)){settings.Installing=null;changed=true;}
            else if(daichuliXiang.Version>installed)
            {
                if(settings.Scheduled is null||settings.Scheduled.Version<daichuliXiang.Version)settings.Scheduled=daichuliXiang;
                settings.Installing=null;
                RecoveredInterruptedInstall=true;
                changed=true;
            }
        }
        if(changed)Save();
    }

    private static string DefaultDataDirectory => ESP32CubeMX.Shared.ApplicationDataPaths.UpdatesHome;
    private string SettingsPath => Path.Combine(home,"state.json");
    public bool StartupCheckEnabled { get=>settings.StartupCheckEnabled; set {settings.StartupCheckEnabled=value;Save();} }
    public ReleaseUpdate? Scheduled => settings.Scheduled;
    public bool RecoveredInterruptedInstall { get; }
    public bool HasCompletedUpdate => settings.Installing is { } daichuliXiang && installed>=daichuliXiang.Version;
    public string? CompletedUpdateNotes => HasCompletedUpdate?settings.Installing?.Notes:null;
    public string? CompletedUpdateTag => HasCompletedUpdate?settings.Installing?.Tag:null;
    public void AcknowledgeCompletedUpdate(){settings.Installing=null;Save();}
    public void Schedule(ReleaseUpdate release){if(!sfyx(release)||release.Version<=installed)throw new ArgumentException("无效的更新。");settings.Scheduled=release;Save();}
    public void ClearScheduled(){settings.Scheduled=null;Save();}

    private void Save()
    {
        Directory.CreateDirectory(home);
        string temp=SettingsPath+"."+Guid.NewGuid().ToString("N")+".tmp";
        try { File.WriteAllText(temp,JsonSerializer.Serialize(settings));File.Move(temp,SettingsPath,true);}
        finally{if(File.Exists(temp))File.Delete(temp);}
    }

    private static bool sfyx(ReleaseUpdate release)=>release.HasInstaller&&release.Size<=1024L*1024*1024&&Regex.IsMatch(release.Tag,@"\A[vV]?[0-9]+\.[0-9]+\.[0-9]+\z")&&Version.TryParse(release.Tag.TrimStart('v','V'),out var banben)&&banben==release.Version;
    public static bool Verify(ReleaseUpdate release,string path)
    {
        if(!sfyx(release)||!File.Exists(path))return false;
        try{using var shujuliu=File.OpenRead(path);return shujuliu.Length==release.Size&&Convert.ToHexString(SHA256.HashData(shujuliu)).Equals(release.Sha256,StringComparison.OrdinalIgnoreCase);}
        catch(IOException){return false;}
        catch(UnauthorizedAccessException){return false;}
    }

    public string? CachedInstaller(ReleaseUpdate release)
    {
        if(!sfyx(release)||release.Version<=installed)return null;
        var lujing=Path.Combine(home,release.Version.ToString(3),InstallerAsset);
        return Verify(release,lujing)?lujing:null;
    }
    public static InstallerInspection InspectInstaller(ReleaseUpdate release,string path)
    {
        if(!Verify(release,path))
            return new(false,InstallerSignatureStatus.Unavailable,null,"安装包大小或 SHA-256 与发布记录不符。");
        return InstallerTrust.VerifyWindows(path);
    }

    // The downloaded file must retain its Internet zone. If a previous cache
    // entry lacks the mark, repair it; do not overwrite a stronger zone.
    private static void qbhlwbj(string path)
    {
        if(!OperatingSystem.IsWindows())return;
        string biaoji=path+":Zone.Identifier";
        string xianqianXiang;
        try { xianqianXiang=File.ReadAllText(biaoji); }
        catch(FileNotFoundException){ xianqianXiang=""; }
        if(Regex.IsMatch(xianqianXiang,@"(?mi)^ZoneId\s*=\s*[34]\s*$"))return;
        File.WriteAllText(biaoji,"[ZoneTransfer]\r\nZoneId=3\r\n");
    }

    public async Task<string> DownloadAsync(ReleaseUpdate release,IProgress<long>? progress=null,CancellationToken token=default)
    {
        if(!sfyx(release)||release.Version<=installed)throw new ArgumentException("更新安装包信息不完整。");
        string wenjianjia=Path.Combine(home,release.Version.ToString(3));Directory.CreateDirectory(wenjianjia);
        string lujing=Path.Combine(wenjianjia,InstallerAsset);
        if(Verify(release,lujing)){qbhlwbj(lujing);progress?.Report(release.Size);return lujing;}
        var sites=release.PreferMirror?new[]{Gitee,GitHub}:new[]{GitHub,Gitee};
        Exception? last=null;
        foreach(var site in sites)
        {
            string temporary=lujing+"."+Guid.NewGuid().ToString("N")+".part";
            try
            {
                using var chaoshiShijian=CancellationTokenSource.CreateLinkedTokenSource(token);chaoshiShijian.CancelAfter(TimeSpan.FromMinutes(10));
                using var xiangying=await Get(new Uri(site+"/releases/download/"+Uri.EscapeDataString(release.Tag)+"/"+InstallerAsset),HttpCompletionOption.ResponseHeadersRead,chaoshiShijian.Token);
                xiangying.EnsureSuccessStatusCode();
                await using(var shujuliu=await xiangying.Content.ReadAsStreamAsync(chaoshiShijian.Token))
                await using(var mubiao=new FileStream(temporary,FileMode.CreateNew,FileAccess.Write,FileShare.None,65536,true))
                {
                    byte[] huanchongqu=new byte[65536];long zijie=0;
                    while(true)
                    {
                        int n=await shujuliu.ReadAsync(huanchongqu,chaoshiShijian.Token);if(n==0)break;
                        zijie+=n;if(zijie>release.Size)throw new IOException("下载包大小与发布记录不符。");
                        await mubiao.WriteAsync(huanchongqu.AsMemory(0,n),chaoshiShijian.Token);progress?.Report(zijie);
                    }
                }
                if(!Verify(release,temporary))throw new IOException("更新 SHA-256 或大小校验失败。");
                File.Move(temporary,lujing,true);
                qbhlwbj(lujing);
                return lujing;
            }
            catch(Exception yichang) when(yichang is HttpRequestException or OperationCanceledException or IOException){token.ThrowIfCancellationRequested();last=yichang;progress?.Report(0);}
            finally{if(File.Exists(temporary))File.Delete(temporary);}
        }
        throw new IOException("更新下载失败，两个平台均不可用。",last);
    }

    public void Install(ReleaseUpdate release,string installerPath,bool installationConfirmed=false)
    {
        if(!OperatingSystem.IsWindows())throw new PlatformNotSupportedException("当前更新安装包适用于 Windows。");
        if(release.Version<=installed||!Verify(release,installerPath))throw new IOException("安装前校验失败。");
        // The actual Restart and update button is the explicit authorization,
        // for every package. Neither deferred updates nor startup/download
        // completion grant authorization. Preserve Windows' own shell checks.
        if(!installationConfirmed)
            throw new InvalidOperationException("需要用户点击“重启并更新”确认本次安装。");
        var inspection=InspectInstaller(release,installerPath);
        if(!inspection.IntegrityVerified)throw new IOException("安装前校验失败。");
        if(inspection.Signature is not (InstallerSignatureStatus.Trusted or InstallerSignatureStatus.Unsigned))
            throw new IOException(inspection.Detail??"Windows 未能验证安装包签名。");
        qbhlwbj(installerPath);
        string dangqianZhi=AppContext.BaseDirectory.TrimEnd(Path.DirectorySeparatorChar);
        if(!File.Exists(Path.Combine(dangqianZhi,"ESP32CubeMX.exe")))throw new IOException("当前安装位置无有效程序。");
        settings.Installing=release;settings.Scheduled=null;Save();
        try
        {
            var psi=new ProcessStartInfo(installerPath){UseShellExecute=true,Arguments="/S /UPDATEPID="+Environment.ProcessId+" /D="+dangqianZhi};
            using var process=Process.Start(psi)??throw new IOException("未能启动 Windows 安装程序。");
        }
        catch{settings.Installing=null;settings.Scheduled=release;Save();throw;}
    }

    private async Task<HttpResponseMessage> Get(Uri uri,HttpCompletionOption completion,CancellationToken token)
    {
        for(int redirect=0;redirect<5;redirect++)
        {
            if(!Allowed(uri))throw new IOException("更新服务器地址或跳转无效。");
            var xiangying=await client.GetAsync(uri,completion,token);
            if(xiangying.IsSuccessStatusCode||xiangying.StatusCode==HttpStatusCode.NotFound)return xiangying;
            using(xiangying)
            {
                if((int)xiangying.StatusCode<300||(int)xiangying.StatusCode>=400)xiangying.EnsureSuccessStatusCode();
                if(xiangying.Headers.Location is not Uri xiayiXiang)throw new IOException("更新跳转缺少地址。");
                uri=new Uri(uri,xiayiXiang);
            }
        }
        throw new IOException("更新服务器跳转过多。");
    }

    private static bool Allowed(Uri uri)=>uri.Scheme=="https"&&uri.IsDefaultPort&&string.IsNullOrEmpty(uri.UserInfo)&&
        (uri.Host is "api.github.com" or "github.com" or "release-assets.githubusercontent.com" or "objects.githubusercontent.com" or "gitee.com" or "foruda.gitee.com" or "giteeusercontent.com" || uri.Host.EndsWith(".giteeusercontent.com",StringComparison.Ordinal));
    public void Dispose()=>client.Dispose();
}
