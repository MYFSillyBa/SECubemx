using System.Diagnostics;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace ESP32CubeMX.Core;

public sealed record SdkInstallation(string Path, string Version, string? ToolsPath, string? PythonPath, string? ActivationScript);

public static class SdkRunner
{
    private sealed record Registration(string? Path, string? ToolsPath, string? PythonPath, string? ActivationScript);

    public static string? Discover() => DiscoverAll().FirstOrDefault()?.Path;

    public static IReadOnlyList<SdkInstallation> DiscoverAll()
    {
        var zhaodaoXiang = new Dictionary<string, SdkInstallation>(StringComparer.OrdinalIgnoreCase);
        var huanjingLujing = EspIdfPaths.Normalize(Environment.GetEnvironmentVariable("IDF_PATH"));
        void Add(string? path, string? tools = null, string? python = null, string? activation = null)
        {
            path = EspIdfPaths.Normalize(path);
            if (path is null || !EspIdfPaths.IsSdkDirectory(path)) return;
            if (zhaodaoXiang.TryGetValue(path, out var yiyouXiang))
            {
                zhaodaoXiang[path] = yiyouXiang with
                {
                    ToolsPath = yiyouXiang.ToolsPath ?? tools,
                    PythonPath = yiyouXiang.PythonPath ?? python,
                    ActivationScript = yiyouXiang.ActivationScript ?? activation
                };
                return;
            }
            string banben = ReadVersion(path) ?? "未知";
            string? resolvedTools = tools ?? tdgjml(path);
            string? resolvedPython = python ?? tdpyhj(resolvedTools, banben);
            zhaodaoXiang[path] = new(path, banben, resolvedTools, resolvedPython, activation ?? tdjhjb(resolvedTools, banben));
        }

        Add(huanjingLujing);
        foreach (string remembered in AppSettings.InstalledIdfPaths) Add(remembered);
        foreach (var registration in dqdjjl())
            Add(registration.Path, registration.ToolsPath, registration.PythonPath, registration.ActivationScript);
        foreach (string gen in ssgml())
        foreach (string houxuanXiang in EspIdfPaths.Candidates(gen))
            Add(houxuanXiang);

        return zhaodaoXiang.Values
            .OrderBy(item => huanjingLujing is not null && string.Equals(item.Path, huanjingLujing, StringComparison.OrdinalIgnoreCase) ? 0 : 1)
            .ThenBy(item => item.Version.StartsWith("5.5", StringComparison.Ordinal) ? 0 : 1)
            .ThenByDescending(item => jxbb(item.Version))
            .ThenBy(item => item.Path, StringComparer.OrdinalIgnoreCase)
            .ToArray();
    }

    public static string? ReadVersion(string sdk)
    {
        try
        {
            string banbenWenjian = Path.Combine(sdk, "tools", "cmake", "version.cmake");
            if (File.Exists(banbenWenjian))
            {
                string wenben = File.ReadAllText(banbenWenjian);
                string major = Regex.Match(wenben, @"IDF_VERSION_MAJOR\s+(\d+)").Groups[1].Value;
                string minor = Regex.Match(wenben, @"IDF_VERSION_MINOR\s+(\d+)").Groups[1].Value;
                string patch = Regex.Match(wenben, @"IDF_VERSION_PATCH\s+(\d+)").Groups[1].Value;
                if (major.Length > 0 && minor.Length > 0 && patch.Length > 0) return $"v{major}.{minor}.{patch}";
            }
            string jiandanWenjian = Path.Combine(sdk, "version.txt");
            if (File.Exists(jiandanWenjian))
            {
                string zhi = File.ReadAllText(jiandanWenjian).Trim();
                if (zhi.Length > 0) return zhi.StartsWith('v') ? zhi : "v" + zhi;
            }
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
        return null;
    }

    public static async Task<int> RunAsync(string sdk, string projectDirectory, IEnumerable<string> arguments,
        Action<string> log, CancellationToken token = default)
    {
        sdk = Path.TrimEndingDirectorySeparator(Path.GetFullPath(sdk));
        string export = Path.Combine(sdk, OperatingSystem.IsWindows() ? "export.ps1" : "export.sh");
        if (!File.Exists(export)) throw new FileNotFoundException("找不到 ESP-IDF 环境脚本。", export);
        if (!Directory.Exists(projectDirectory)) throw new DirectoryNotFoundException(projectDirectory);
        // Arguments are shell-quoted individually. Only the SDK's own activation and idf.py are invoked.
        string[] canshuJi = arguments.ToArray();
        var psi = new ProcessStartInfo
        {
            WorkingDirectory = Path.GetFullPath(projectDirectory),
            UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true,
            StandardOutputEncoding = Encoding.UTF8, StandardErrorEncoding = Encoding.UTF8
        };
        var installation = DiscoverAll().FirstOrDefault(item => string.Equals(item.Path, sdk, StringComparison.OrdinalIgnoreCase));
        string? gongjuJi = installation?.ToolsPath ?? czgj(sdk);
        if (gongjuJi is not null) psi.Environment["IDF_TOOLS_PATH"] = gongjuJi;
        if (OperatingSystem.IsWindows())
        {
            string? python = installation?.PythonPath ?? czpython(gongjuJi, sdk);
            if (python is not null)
            {
                psi.Environment.TryGetValue("PATH", out var yicunzaiLujing);
                psi.Environment["PATH"] = Path.GetDirectoryName(python) + Path.PathSeparator + yicunzaiLujing;
                psi.Environment["IDF_PYTHON_ENV_PATH"] = Directory.GetParent(Path.GetDirectoryName(python)!)!.FullName;
            }
            // Paths and arguments are data, not PowerShell source. This preserves Unicode,
            // quotes and spaces while keeping warning/progress records out of CLIXML.
            psi.Environment["SECUBEMX_IDF_INVOCATION"]=System.Text.Json.JsonSerializer.Serialize(new {
                activation=export, interpreter=python??"python", tool=Path.Combine(sdk,"tools","idf.py"), arguments=canshuJi
            });
            const string command = "$ErrorActionPreference='Stop'; [Console]::OutputEncoding=[Text.UTF8Encoding]::new($false); " +
                "$invocation=ConvertFrom-Json -InputObject $env:SECUBEMX_IDF_INVOCATION; Remove-Item Env:SECUBEMX_IDF_INVOCATION; " +
                ". $invocation.activation; if (!$env:IDF_PATH) { exit 1 }; " +
                "$idfArguments=[string[]]@($invocation.arguments); & $invocation.interpreter $invocation.tool @idfArguments; exit $LASTEXITCODE";
            psi.FileName = "powershell.exe";
            foreach (var arg in new[] { "-NoProfile", "-NonInteractive", "-ExecutionPolicy", "Bypass", "-OutputFormat", "Text", "-Command", command })
                psi.ArgumentList.Add(arg);
        }
        else
        {
            static string Q(string s) => "'" + s.Replace("'", "'\"'\"'") + "'";
            psi.FileName = "/bin/bash";
            psi.ArgumentList.Add("-c");
            psi.ArgumentList.Add("set -e; source " + Q(export) + "; idf.py " + string.Join(" ", canshuJi.Select(Q)));
        }
        psi.Environment["PYTHONUTF8"] = "1";
        psi.Environment["PYTHONUNBUFFERED"] = "1";
        using var process = new Process { StartInfo = psi };
        if (!process.Start()) throw new InvalidOperationException("ESP-IDF 启动失败。");
        using var quxiaoCaozuo = token.Register(() => { try { if (!process.HasExited) process.Kill(true); } catch (InvalidOperationException) { } });
        var shuchu = Pump(process.StandardOutput, log);
        var cuowuJi = Pump(process.StandardError, log);
        await process.WaitForExitAsync(CancellationToken.None);
        await Task.WhenAll(shuchu, cuowuJi);
        token.ThrowIfCancellationRequested();
        return process.ExitCode;
    }

    private static async Task Pump(StreamReader reader, Action<string> log)
    {
        while (await reader.ReadLineAsync() is string hangWenben) log(hangWenben);
    }

    private static string? czgj(string sdk)
    {
        string? inferred = tdgjml(sdk);
        if (inferred is not null) return inferred;
        var roots = new[] { Environment.GetEnvironmentVariable("IDF_TOOLS_PATH"),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".espressif"),
            @"C:\Espressif\tools", @"D:\Espressif\tools" };
        return roots.FirstOrDefault(path => !string.IsNullOrWhiteSpace(path) && Directory.Exists(path));
    }

    private static string? czpython(string? tools, string sdk)
    {
        string? inferred = tdpyhj(tools, ReadVersion(sdk) ?? "");
        if (inferred is not null) return inferred;
        if (tools is null) return null;
        string environments = Path.Combine(tools, "python_env");
        if (!Directory.Exists(environments)) return null;
        return Directory.EnumerateDirectories(environments, "idf*")
            .OrderDescending().Select(path => Path.Combine(path, "Scripts", "python.exe")).FirstOrDefault(File.Exists);
    }

    private static string? tdgjml(string sdk)
    {
        try
        {
            for (DirectoryInfo? mulu = new DirectoryInfo(sdk).Parent; mulu is not null; mulu = mulu.Parent)
            {
                string candidate = Path.Combine(mulu.FullName, "tools");
                if (Directory.Exists(candidate)) return candidate;
            }
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
        string? environment = EspIdfPaths.Normalize(Environment.GetEnvironmentVariable("IDF_TOOLS_PATH"));
        if (environment is not null && Directory.Exists(environment)) return environment;
        foreach (string gen in ssgml())
        {
            string candidate = Path.Combine(gen, "tools");
            if (Directory.Exists(candidate)) return candidate;
        }
        return null;
    }

    private static string? tdpyhj(string? tools, string version)
    {
        if (tools is null || !Directory.Exists(tools)) return null;
        string? guifanhuaJieguo = version.Length > 0 && version != "未知" ? (version.StartsWith('v') ? version : "v" + version) : null;
        foreach (string folderName in new[] { "python", "python_env" })
        {
            string folder = Path.Combine(tools, folderName);
            if (guifanhuaJieguo is null || !Directory.Exists(folder)) continue;
            string zhijieXiang = Path.Combine(folder, guifanhuaJieguo, "venv", "Scripts", "python.exe");
            if (File.Exists(zhijieXiang)) return zhijieXiang;
        }
        string legacy = Path.Combine(tools, "python_env");
        if (guifanhuaJieguo is not null && Directory.Exists(legacy))
        {
            Match pipeiJieguo = Regex.Match(guifanhuaJieguo, @"^v(\d+)\.(\d+)");
            if (pipeiJieguo.Success)
            {
                string qianzhui = $"idf{pipeiJieguo.Groups[1].Value}.{pipeiJieguo.Groups[2].Value}_";
                foreach (string mulu in Directory.EnumerateDirectories(legacy, qianzhui + "*").OrderDescending())
                {
                    string candidate = Path.Combine(mulu, "Scripts", "python.exe");
                    if (File.Exists(candidate)) return candidate;
                }
            }
        }
        if (guifanhuaJieguo is null)
        {
            foreach (string folderName in new[] { "python", "python_env" })
            {
                string folder = Path.Combine(tools, folderName);
                if (!Directory.Exists(folder)) continue;
                foreach (string banbenMulu in EspIdfPaths.SafeDirectories(folder).OrderDescending())
                {
                    string candidate = Path.Combine(banbenMulu, "venv", "Scripts", "python.exe");
                    if (File.Exists(candidate)) return candidate;
                    candidate = Path.Combine(banbenMulu, "Scripts", "python.exe");
                    if (File.Exists(candidate)) return candidate;
                }
            }
        }
        return null;
    }

    private static string? tdjhjb(string? tools, string version)
    {
        if (tools is null || version.Length == 0 || version == "未知") return null;
        string houxuanXiang = Path.Combine(tools, $"Microsoft.{version}.PowerShell_profile.ps1");
        return File.Exists(houxuanXiang) ? houxuanXiang : null;
    }

    private static IEnumerable<Registration> dqdjjl()
    {
        var wenjianJi = new List<string>
        {
            Path.Combine(EspIdfPaths.ToolsDirectory(EspIdfPaths.DefaultBasePath), "eim_idf.json"),
            Path.Combine(EspIdfPaths.ToolsDirectory(EspIdfPaths.DefaultBasePath), "esp_idf.json"),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".espressif", "tools", "eim_idf.json"),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".espressif", "esp_idf.json"),
            @"C:\Espressif\tools\eim_idf.json",
            @"C:\Espressif\tools\esp_idf.json"
        };
        string? toolsVariable = EspIdfPaths.Normalize(Environment.GetEnvironmentVariable("IDF_TOOLS_PATH"));
        if (toolsVariable is not null)
        {
            wenjianJi.Add(Path.Combine(toolsVariable, "eim_idf.json"));
            wenjianJi.Add(Path.Combine(toolsVariable, "esp_idf.json"));
        }
        var jieguoJi = new List<Registration>();
        foreach (string wenjian in wenjianJi.Distinct(StringComparer.OrdinalIgnoreCase))
        {
            if (!File.Exists(wenjian)) continue;
            try
            {
                using var wendang = JsonDocument.Parse(File.ReadAllText(wenjian));
                if (!wendang.RootElement.TryGetProperty("idfInstalled", out JsonElement yianzhuangXiang)) continue;
                IEnumerable<JsonElement> tiaomuJi = yianzhuangXiang.ValueKind switch
                {
                    JsonValueKind.Array => yianzhuangXiang.EnumerateArray(),
                    JsonValueKind.Object => yianzhuangXiang.EnumerateObject().Select(property => property.Value),
                    _ => []
                };
                foreach (JsonElement tiaomu in tiaomuJi)
                {
                    if (tiaomu.ValueKind != JsonValueKind.Object) continue;
                    string? Text(params string[] names)
                    {
                        foreach (string mingcheng in names)
                            if (tiaomu.TryGetProperty(mingcheng, out JsonElement zhi) && zhi.ValueKind == JsonValueKind.String)
                                return zhi.GetString();
                        return null;
                    }
                    jieguoJi.Add(new Registration(Text("path"), Text("idfToolsPath", "idf_tools_path"),
                        Text("python"), Text("activationScript", "activation_script")));
                }
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
            catch (JsonException) { }
        }
        return jieguoJi;
    }

    private static IEnumerable<string> ssgml()
    {
        var roots = new List<string?>
        {
            Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".espressif"),
            @"D:\Espressif", @"C:\Espressif", @"C:\esp",
            EspIdfPaths.DefaultBasePath,
            Path.Combine(AppContext.BaseDirectory, "sdks")
        };
        var jieguo = new List<string>();
        foreach (string? gen in roots)
        {
            string? guifanhuaJieguo = EspIdfPaths.Normalize(gen);
            if (guifanhuaJieguo is null || !Directory.Exists(guifanhuaJieguo)) continue;
            if (!jieguo.Contains(guifanhuaJieguo, StringComparer.OrdinalIgnoreCase)) jieguo.Add(guifanhuaJieguo);
        }
        return jieguo;
    }

    private static Version jxbb(string version)
    {
        string clean = version.TrimStart('v', 'V').Split('-')[0];
        return Version.TryParse(clean, out Version? jiexiJieguo) ? jiexiJieguo : new Version(0, 0);
    }
}
