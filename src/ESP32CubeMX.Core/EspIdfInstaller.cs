using System.Net.NetworkInformation;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

namespace ESP32CubeMX.Core;

public sealed record EspIdfDownloadSource(
    string Key,
    string Name,
    string EimCliUrl,
    string DownloadPageUrl,
    string ToolsMirror,
    string IdfMirror,
    string PypiMirror);

public sealed record EspIdfVersionOption(string Version, string Description, bool Compatible)
{
    public override string ToString() => $"{Version}  ·  {Description}";
}

public static class EspIdfInstaller
{
    public const string DefaultIdfVersion = "v5.5.4";
    public const string EimVersion = "v0.23.4";
    public const long EimCliSize = 23386936;
    public const string EimCliSha256 = "9e64ca9903ff0480cc3a6a121e001012f063e42025c9d02de489a5f6b0a7f65c";

    public static readonly EspIdfDownloadSource Official = new(
        "official",
        "官方源",
        "https://github.com/espressif/idf-im-ui/releases/download/v0.23.4/eim-cli-windows-x64.exe",
        "https://dl.espressif.com/dl/eim/",
        "https://github.com",
        "https://github.com",
        "https://pypi.org/simple");

    public static readonly EspIdfDownloadSource Mirror = new(
        "mirror",
        "国内镜像",
        "https://dl.espressif.cn/github_assets/espressif/idf-im-ui/releases/download/v0.23.4/eim-cli-windows-x64.exe",
        "https://dl.espressif.cn/dl/eim/",
        "https://dl.espressif.cn/github_assets",
        "https://git.espressif.com.cn",
        "https://pypi.tuna.tsinghua.edu.cn/simple");

    public static readonly IReadOnlyList<EspIdfVersionOption> VersionOptions =
    [
        new("v5.5.4", "推荐 · 当前生成器基准版本", true),
        new("v5.5.7", "ESP-IDF 5.5 最新补丁", true),
        new("v6.0.3", "6.0 系列", true),
        new("v6.1.1", "6.1 系列", true),
        new("v5.4.5", "5.4 系列", true),
        new("v5.3.6", "5.3 系列", true),
        new("v5.2.8", "5.2 系列", true)
    ];

    public static string DefaultBasePath => EspIdfPaths.DefaultBasePath;
    public static string EimCliCachePath => Path.Combine(ProductIdentity.ToolsHome, $"eim-cli-{EimVersion}.exe");
    public static string ToolsDirectory(string basePath) => EspIdfPaths.ToolsDirectory(basePath);
    public static string ConfigPath(string basePath) => Path.Combine(basePath, "eim-install.toml");
    public static string ExpectedIdfPath(string basePath, string version) => EspIdfPaths.VersionPath(basePath,version);

    public static string NormalizeVersion(string? version)
    {
        string zhi = (version ?? "").Trim();
        if (zhi.Length == 0) throw new ArgumentException("ESP-IDF 版本不能为空。");
        if (char.IsDigit(zhi[0])) zhi = "v" + zhi;
        if (!Regex.IsMatch(zhi, @"^(v\d+\.\d+(\.\d+)?(-[A-Za-z0-9]+)?|release/v\d+\.\d+|master|latest)$"))
            throw new ArgumentException("ESP-IDF 版本格式无效。");
        return zhi;
    }

    public static bool IsCompatibleVersion(string version) => IdfVersionSupport.IsSupported(version);

    public static async Task<EspIdfDownloadSource> SelectSourceAsync(CancellationToken token = default)
    {
        token.ThrowIfCancellationRequested();
        try
        {
            using var ping = new Ping();
            PingReply reply = await ping.SendPingAsync("www.google.com", 2500).WaitAsync(token);
            return reply.Status == IPStatus.Success ? Official : Mirror;
        }
        catch (OperationCanceledException) { throw; }
        catch (Exception) { return Mirror; }
    }

    public static string RenderConfig(string basePath, EspIdfDownloadSource source, string version)
    {
        basePath = Path.GetFullPath(basePath);
        version = NormalizeVersion(version);
        string tools = ToolsDirectory(basePath);
        string downloads = Path.Combine(basePath, "dist");
        string idf = ExpectedIdfPath(basePath, version);
        var duohangWenben = new List<string>
        {
            $"path = \"{Slash(basePath)}\"",
            $"idf_path = \"{Slash(idf)}\"",
            $"esp_idf_json_path = \"{Slash(tools)}\"",
            $"tool_install_folder_name = \"{Slash(tools)}\"",
            $"tool_download_folder_name = \"{Slash(downloads)}\"",
            $"activation_script_path_override = \"{Slash(tools)}\"",
            $"idf_versions = [\"{version}\"]",
            "target = [\"all\"]",
            "non_interactive = true",
            "cleanup = true",
            "install_all_prerequisites = true",
            $"mirror = \"{Slash(source.ToolsMirror)}\"",
            $"idf_mirror = \"{Slash(source.IdfMirror)}\"",
            $"pypi_mirror = \"{Slash(source.PypiMirror)}\""
        };
        return string.Join('\n', duohangWenben) + "\n";
    }

    public static bool VerifyEimCli(string path)
    {
        try
        {
            if (!File.Exists(path) || new FileInfo(path).Length != EimCliSize) return false;
            using var shujuliu = File.OpenRead(path);
            return Convert.ToHexString(SHA256.HashData(shujuliu)).Equals(EimCliSha256, StringComparison.OrdinalIgnoreCase);
        }
        catch (IOException) { return false; }
        catch (UnauthorizedAccessException) { return false; }
    }

    public static async Task DownloadEimCliAsync(EspIdfDownloadSource source, string destination, IProgress<long>? progress, CancellationToken token = default)
    {
        if (VerifyEimCli(destination))
        {
            progress?.Report(EimCliSize);
            return;
        }
        string? mulu = Path.GetDirectoryName(destination);
        if (mulu is not null) Directory.CreateDirectory(mulu);
        string temporary = destination + "." + Guid.NewGuid().ToString("N") + ".part";
        try
        {
            using var kehuduan = new HttpClient { Timeout = Timeout.InfiniteTimeSpan };
            kehuduan.DefaultRequestHeaders.UserAgent.ParseAdd("ESP32CubeMX/0.2");
            using var chaoshiShijian = CancellationTokenSource.CreateLinkedTokenSource(token);
            chaoshiShijian.CancelAfter(TimeSpan.FromMinutes(15));
            using var xiangying = await kehuduan.GetAsync(new Uri(source.EimCliUrl), HttpCompletionOption.ResponseHeadersRead, chaoshiShijian.Token);
            xiangying.EnsureSuccessStatusCode();
            await using (var shuru = await xiangying.Content.ReadAsStreamAsync(chaoshiShijian.Token))
            await using (var shuchu = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None, 65536, true))
            {
                byte[] huanchongqu = new byte[65536];
                long zongliang = 0;
                while (true)
                {
                    int read = await shuru.ReadAsync(huanchongqu, chaoshiShijian.Token);
                    if (read == 0) break;
                    zongliang += read;
                    await shuchu.WriteAsync(huanchongqu.AsMemory(0, read), chaoshiShijian.Token);
                    progress?.Report(zongliang);
                }
            }
            if (!VerifyEimCli(temporary)) throw new IOException("ESP-IDF 安装器下载校验失败。");
            File.Move(temporary, destination, true);
        }
        finally
        {
            if (File.Exists(temporary)) File.Delete(temporary);
        }
    }

    public static string? FindInstalledIdfPath(string basePath, string version)
    {
        basePath = Path.GetFullPath(basePath);
        version = NormalizeVersion(version);
        string yuqiZhi = ExpectedIdfPath(basePath, version);
        // A fixed release can be recognized in a legacy layout using the actual SDK version.
        // Branch/alias installs have no distinct numeric marker; only accept the configured
        // destination rather than reporting an unrelated installed release as that branch.
        bool shuziXingshi = IdfVersionSupport.TryParse(version,out var qingqiuZhi);
        bool faxingFenzhi = version.StartsWith("release/",StringComparison.Ordinal);
        Version fenzhiXilie = new(0,0);
        if(faxingFenzhi)IdfVersionSupport.TryParse(version["release/".Length..],out fenzhiXilie);
        bool Matches(string path,bool expectedDestination)
        {
            if(!EspIdfPaths.IsSdkDirectory(path))return false;
            string? shijiZhi = ReadInstalledVersion(path);
            if(!IdfVersionSupport.TryParse(shijiZhi,out var jianceZhi))return false;
            if(!shuziXingshi)return expectedDestination&&(!faxingFenzhi||
                (jianceZhi.Major==fenzhiXilie.Major&&jianceZhi.Minor==fenzhiXilie.Minor));
            if(jianceZhi!=qingqiuZhi)return false;
            // When the SDK reports a suffix, do not treat a prerelease as a stable tag
            // or a different prerelease. CMake's numeric-only marker cannot disambiguate
            // a suffixed tag, so accept that case only at its configured destination.
            if(shijiZhi!.Contains('-')||shijiZhi.Contains('+'))
                return string.Equals(version,shijiZhi,StringComparison.OrdinalIgnoreCase);
            return !version.Contains('-')||expectedDestination;
        }
        if(Matches(yuqiZhi,true))return yuqiZhi;
        if(!shuziXingshi)return null;
        return EspIdfPaths.Candidates(basePath)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .FirstOrDefault(path=>Matches(path,false));
    }

    private static string? ReadInstalledVersion(string path)
    {
        // Regular discovery keeps its historical CMake-first behavior. The post-install
        // check must also notice a more specific release tag from version.txt.
        string? primary = SdkRunner.ReadVersion(path);
        if(!IdfVersionSupport.TryParse(primary,out var shuziXingshi))return null;
        try
        {
            string wenjian=Path.Combine(path,"version.txt");
            if(File.Exists(wenjian))
            {
                string wenben=File.ReadAllText(wenjian).Trim();
                if(IdfVersionSupport.TryParse(wenben,out var secondary))
                {
                    if(secondary!=shuziXingshi)return null;
                    if(wenben.Contains('-')||wenben.Contains('+'))
                        return wenben.StartsWith('v')||wenben.StartsWith('V')?wenben:"v"+wenben;
                }
            }
        }
        catch(IOException){return null;}
        catch(UnauthorizedAccessException){return null;}
        return primary;
    }

    private static string Slash(string value) => value.Replace('\\', '/').Replace("\"", "\\\"");

}
