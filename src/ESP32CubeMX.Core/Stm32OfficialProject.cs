using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

namespace ESP32CubeMX.Core;

public enum Stm32OfficialActionKind
{
    Mode,
    Pin,
    GpioParameter,
    IpParameter,
    Clock,
    ClockResolve,
    DmaAdd,
    DmaDelete,
    DmaFlow,
    DmaParameter,
    NvicEnable,
    NvicDisable,
    NvicPriorityGroup,
    NvicPriority,
    NvicSubpriority,
    NvicHandler,
    NvicFreeRtos,
    Driver,
    Context,
    ContextProject,
    PackEnable,
    PackValidate,
    UserConstant,
    ClearPinout,
    ModeReset
}

/// <summary>
/// One native project edit, preserving historical IOC identifiers. Field usage per kind:
/// Mode/ModeReset: Target=peripheral, Name=mode name.
/// Pin: Target=pin, Name=signal (empty clears the pin).
/// GpioParameter: Target=pin, Name=parameter, Value=value.
/// IpParameter: Target=peripheral, Name=parameter, Value=value.
/// Clock: Target=clock node id, Value=value.
/// ClockResolve: no fields.
/// DmaAdd/DmaDelete: Target=request.
/// DmaFlow: Target=request, Name=flow.
/// DmaParameter: Target=request, Name=parameter, Value=value, Extra=optional flow.
/// NvicEnable/NvicDisable/NvicPriority/NvicSubpriority/NvicHandler/NvicFreeRtos: Target=IRQ number, Value=priority/bool.
/// NvicPriorityGroup: Target=group.
/// Driver: Target=peripheral, Name=HAL|LL.
/// Context: Target=context name, Name=IP.
/// ContextProject: Target=mcu reference name, Name=context.
/// PackEnable: Target=vendor, Name=pack, Value=version, Extra=class|group|variant (pipe delimited, strict).
/// PackValidate: no fields.
/// UserConstant: Target=name, Value=value.
/// ClearPinout: no fields.
/// </summary>
public sealed record Stm32OfficialAction(Stm32OfficialActionKind Kind, string Target = "", string Name = "", string Value = "", string Extra = "");

public sealed class Stm32OfficialProject
{
    public int FormatVersion { get; set; } = 2;
    public string Name { get; set; } = "STM32Project";
    public string DeviceId { get; set; } = "";
    public string ReferenceName { get; set; } = "";
    public string Toolchain { get; set; } = "CMake";
    public string FirmwarePath { get; set; } = "";
    public bool SplitPeripheralFiles { get; set; } = true;
    public string LibraryCopyMode { get; set; } = "copy only";
    public string Compiler { get; set; } = "GCC";
    // No implicit selection. This choice only shapes a new offline project; never programs an MCU.
    public Stm32TrustZoneProjectMode? TrustZoneMode { get; set; }
    // Other official choices (e.g. an N6 secure-only layout) are not an on/off switch.
    public string? ContextProjectName { get; set; }
    public string InitialIoc { get; set; } = "";
    public string VerifiedIoc { get; set; } = "";
    public List<Stm32OfficialAction> Actions { get; set; } = [];
    // Editor-only: prevent accidental reassignment, independently of CubeMX auto-routing locks.
    public List<string> PinEditLocks { get; set; } = [];
    // Provenance for transactional mode changes; never grants authority over a manually edited/locked pad.
    public List<Stm32PeripheralAutoPin> AutomaticPeripheralPins { get; set; } = [];
    public Dictionary<string,string[]> ConfirmedPeripheralModes { get; set; } = new(StringComparer.OrdinalIgnoreCase);
    public string VerifiedFingerprint { get; set; } = "";
    // Native denotes explicitly supported local structural/rule validation, not CubeMX certification.
    public string ValidationSource { get; set; } = "";

    // Strings and action/auto-pin records are immutable. Clone only the mutable collection
    // containers and mode arrays; avoid the JSON encode/decode performed for every editor edit.
    // Retain nulls from legacy/deserialized projects so callers see the same input semantics.
    internal Stm32OfficialProject DeepCopy()
    {
        var fuben=(Stm32OfficialProject)MemberwiseClone();
        fuben.Actions=Actions is null?null!:new(Actions);
        fuben.PinEditLocks=PinEditLocks is null?null!:new(PinEditLocks);
        fuben.AutomaticPeripheralPins=AutomaticPeripheralPins is null?null!:new(AutomaticPeripheralPins);
        fuben.ConfirmedPeripheralModes=ConfirmedPeripheralModes is null?null!:
            ConfirmedPeripheralModes.ToDictionary(p=>p.Key,p=>p.Value is null?null!:(string[])p.Value.Clone(),ConfirmedPeripheralModes.Comparer);
        return fuben;
    }
}

public static class Stm32OfficialProjectStore
{
    public const int CurrentFormatVersion = 2;
    public const string Extension = ".stmx";

    private static readonly JsonSerializerOptions Json = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.Never,
        Converters = { new JsonStringEnumConverter() }
    };

    public static Stm32OfficialProject Load(string file)
    {
        if (string.IsNullOrWhiteSpace(file)) throw new ArgumentException("Project file is required.", nameof(file));
        Stm32ProjectFileFormat.Require(file,Stm32ProjectFormat.Official);
        var gongcheng = JsonSerializer.Deserialize<Stm32OfficialProject>(File.ReadAllText(file), Json)
            ?? throw new InvalidDataException("STM32 project file is empty.");
        if (gongcheng.FormatVersion != CurrentFormatVersion)
            throw new InvalidDataException($"Unsupported STM32 project format version {gongcheng.FormatVersion}.");
        gongcheng.Actions ??= [];
        return gongcheng;
    }

    public static void Save(Stm32OfficialProject project, string file)
    {
        ArgumentNullException.ThrowIfNull(project);
        if (string.IsNullOrWhiteSpace(file)) throw new ArgumentException("Project file is required.", nameof(file));
        if(string.IsNullOrWhiteSpace(project.DeviceId)||string.IsNullOrWhiteSpace(project.ReferenceName))
            throw new InvalidDataException("工程缺少精确的 STM32 器件身份，未写入文件。");
        if(File.Exists(file)) _=Load(file);
        project.FormatVersion = CurrentFormatVersion;
        project.Actions ??= [];
        ProjectStore.WriteAtomically(file, JsonSerializer.Serialize(project, Json));
    }

    public static Stm32OfficialProject Clone(Stm32OfficialProject project)
    {
        ArgumentNullException.ThrowIfNull(project);
        return project.DeepCopy();
    }

    public static Stm32OfficialProject Create(Stm32DeviceEntry entry)
    {
        ArgumentNullException.ThrowIfNull(entry);
        return new Stm32OfficialProject
        {
            Name = SanitizeName(entry.ReferenceName),
            DeviceId = entry.Id,
            ReferenceName = entry.ReferenceName
        };
    }

    public static Stm32OfficialProject ImportIoc(string filename, Stm32OfficialDatabase db)
    {
        ArgumentNullException.ThrowIfNull(db);
        if (string.IsNullOrWhiteSpace(filename) || !File.Exists(filename))
            throw new FileNotFoundException("IOC file was not found.", filename);

        var wenben = File.ReadAllText(filename);
        var zhiJi = Stm32IocDocument.Parse(wenben);
        var yinyong = Stm32IocDocument.IdentifyReference(zhiJi)
            ?? throw new InvalidDataException("IOC file does not identify an STM32 device (Mcu.UserName/Mcu.Name).");

        var tiaomu = db.Entries.FirstOrDefault(e =>
                string.Equals(e.ReferenceName, yinyong, StringComparison.OrdinalIgnoreCase)
                || string.Equals(e.DescriptorName, yinyong, StringComparison.OrdinalIgnoreCase))
            ?? throw new InvalidDataException($"Device '{yinyong}' is not present in the official STM32 database.");

        var gongcheng = Create(tiaomu);
        gongcheng.InitialIoc = wenben;
        // IOC project-management options carry workflow intent as well as device/pin
        // settings. Do not reset the imported name, layout or toolchain to defaults.
        if(zhiJi.TryGetValue("ProjectManager.ProjectName",out var mingcheng)&&!string.IsNullOrWhiteSpace(mingcheng))
            gongcheng.Name=SanitizeName(mingcheng);
        if(zhiJi.TryGetValue("ProjectManager.TargetToolchain",out var toolchain)&&!string.IsNullOrWhiteSpace(toolchain))
            gongcheng.Toolchain=toolchain;
        if(zhiJi.TryGetValue("ProjectManager.CompilerLinker",out var compiler)&&!string.IsNullOrWhiteSpace(compiler))
            gongcheng.Compiler=compiler;
        if(zhiJi.TryGetValue("ProjectManager.CoupleFile",out var split)&&bool.TryParse(split,out bool parsedSplit))
            gongcheng.SplitPeripheralFiles=parsedSplit;
        if(zhiJi.TryGetValue("ProjectManager.LibraryCopy",out var fuben)&&!string.IsNullOrWhiteSpace(fuben))
            gongcheng.LibraryCopyMode=fuben switch { "0"=>"copy all", "1"=>"copy only", "2"=>"copy as reference", _=>"IOC("+fuben+")" };
        gongcheng.TrustZoneMode = Stm32OfficialTrustZone.ReadChoice(wenben);
        if (gongcheng.TrustZoneMode is null) gongcheng.ContextProjectName = Stm32OfficialTrustZone.ReadContext(wenben);
        // Imported IOC is only a starting point; it must be validated by STM32CubeMX before it is trusted.
        gongcheng.VerifiedIoc = "";
        gongcheng.VerifiedFingerprint = "";
        return gongcheng;
    }

    /// <summary>Applies editor project-management changes to the confirmed classic IOC
    /// without changing imported raw security contexts or unrelated project-manager keys.
    /// FirmwarePath is machine-local, not an instruction from an imported IOC.
    /// </summary>
    public static void ApplyProjectManagement(Stm32OfficialProject p,string name,string toolchain,string compiler,string firmwarePath,bool split,string copyMode)
    {
        if(p.ValidationSource!="Native"||string.IsNullOrWhiteSpace(p.VerifiedIoc)||p.VerifiedFingerprint!=Fingerprint(p))
            throw new InvalidDataException("请在普通已校验工程中修改工程管理参数；只读配置不能改写。");
        var zhiJi=new Dictionary<string,string>(Stm32IocDocument.Parse(p.VerifiedIoc),StringComparer.Ordinal);
        void set(string key,string old,string value)
        {
            // Preserve unrecognized original keys and untouched imported values.
            if(!zhiJi.ContainsKey(key)||old!=value)zhiJi[key]=value;
        }
        string cleanName=SanitizeName(name);
        set("ProjectManager.ProjectName",p.Name,cleanName);
        set("ProjectManager.ProjectFileName",p.Name+".ioc",cleanName+".ioc");
        set("ProjectManager.TargetToolchain",p.Toolchain,toolchain);
        set("ProjectManager.CompilerLinker",p.Compiler,compiler);
        set("ProjectManager.CoupleFile",p.SplitPeripheralFiles?"true":"false",split?"true":"false");
        string? fuben=copyMode switch { "copy all"=>"0", "copy only"=>"1", "copy as reference"=>"2", _=>null };
        if(fuben is not null&&(!zhiJi.ContainsKey("ProjectManager.LibraryCopy")||p.LibraryCopyMode!=copyMode))
            zhiJi["ProjectManager.LibraryCopy"]=fuben;
        p.Name=cleanName;p.Toolchain=toolchain;p.Compiler=compiler;p.FirmwarePath=firmwarePath;
        p.SplitPeripheralFiles=split;p.LibraryCopyMode=copyMode;
        p.InitialIoc=Stm32NativeEngine.Serialize(zhiJi);
        // Fingerprint changes after this edit; the native engine must confirm it.
    }
    public static bool IsOfficialProject(string filename)
    {
        if (string.IsNullOrWhiteSpace(filename) || !File.Exists(filename)) return false;
        try
        {
            using var shujuliu = File.OpenRead(filename);
            using var wendang = JsonDocument.Parse(shujuliu);
            if (wendang.RootElement.ValueKind != JsonValueKind.Object) return false;
            foreach (var shuxing in wendang.RootElement.EnumerateObject())
            {
                if (!string.Equals(shuxing.Name, "FormatVersion", StringComparison.OrdinalIgnoreCase)) continue;
                return shuxing.Value.ValueKind == JsonValueKind.Number
                    && shuxing.Value.TryGetInt32(out var banben)
                    && banben == CurrentFormatVersion;
            }
            return false;
        }
        catch (Exception yichang) when (yichang is IOException or UnauthorizedAccessException or JsonException or NotSupportedException)
        {
            return false;
        }
    }

    public static string Fingerprint(Stm32OfficialProject project)
    {
        ArgumentNullException.ThrowIfNull(project);
        var builder = new StringBuilder();
        builder.Append("v").Append(CurrentFormatVersion).Append('\n');
        builder.Append("name=").Append(project.Name).Append('\n');
        builder.Append("device=").Append(project.DeviceId).Append('\n');
        builder.Append("ref=").Append(project.ReferenceName).Append('\n');
        builder.Append("toolchain=").Append(project.Toolchain).Append('\n');
        builder.Append("firmware=").Append(project.FirmwarePath).Append('\n');
        builder.Append("split=").Append(project.SplitPeripheralFiles ? '1' : '0').Append('\n');
        builder.Append("copy=").Append(project.LibraryCopyMode).Append('\n');
        builder.Append("compiler=").Append(project.Compiler).Append('\n');
        // Keep the previous fingerprint for ordinary projects without an explicit context.
        if (project.TrustZoneMode.HasValue) builder.Append("trustzone=").Append(Stm32OfficialTrustZone.ContextFor(project.TrustZoneMode.Value)).Append('\n');
        if (!string.IsNullOrEmpty(project.ContextProjectName)) builder.Append("context=").Append(project.ContextProjectName).Append('\n');
        builder.Append("initial=").Append(Sha256(project.InitialIoc ?? "")).Append('\n');
        foreach (var caozuo in project.Actions ?? [])
        {
            builder.Append("action=").Append(caozuo.Kind).Append('|')
                .Append(caozuo.Target).Append('|').Append(caozuo.Name).Append('|')
                .Append(caozuo.Value).Append('|').Append(caozuo.Extra).Append('\n');
        }
        return Sha256(builder.ToString());
    }

    // Ordinary validate/generate results do not include the active-mode query cache.
    // Reuse prior confirmed queries only for the exact same snapshot and revision.
    public static bool AdoptUnqueriedSnapshot(Stm32OfficialProject project, string ioc, string fingerprint)
    {
        ArgumentNullException.ThrowIfNull(project);
        bool changed = !string.Equals(project.VerifiedIoc, ioc, StringComparison.Ordinal)
            || !string.Equals(project.VerifiedFingerprint, fingerprint, StringComparison.Ordinal);
        if (changed) project.ConfirmedPeripheralModes = new(StringComparer.OrdinalIgnoreCase);
        project.VerifiedIoc = ioc;
        project.VerifiedFingerprint = fingerprint;
        return changed;
    }

    internal static string Sha256(string text) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text ?? "")));

    internal static string SanitizeName(string? value)
    {
        var yuanshiZhi = string.IsNullOrWhiteSpace(value) ? "STM32Project" : value.Trim();
        var builder = new StringBuilder(yuanshiZhi.Length);
        foreach (var ch in yuanshiZhi)
        {
            if (char.IsLetterOrDigit(ch) || ch is '_' or '-' or '.') builder.Append(ch);
            else if (char.IsWhiteSpace(ch)) builder.Append('_');
        }
        var jieguo = builder.ToString().Trim('_', '.');
        return string.IsNullOrWhiteSpace(jieguo) ? "STM32Project" : jieguo;
    }
}

/// <summary>
/// Reader for real STM32CubeMX .ioc files (Java properties format).
/// </summary>
public static class Stm32IocDocument
{
    private static readonly Regex PinKeyRegex = new(@"^Mcu\.Pin(?<n>[0-9]+)$", RegexOptions.Compiled | RegexOptions.CultureInvariant);
    private static readonly Regex PinSignalKeyRegex = new(@"^Mcu\.Pin(?<n>[0-9]+)\.Signal$", RegexOptions.Compiled | RegexOptions.CultureInvariant);
    private static readonly Regex PinGpioKeyRegex = new(@"^Mcu\.Pin(?<n>[0-9]+)\.GPIO(?<rest>\..+)?$", RegexOptions.Compiled | RegexOptions.CultureInvariant);

    public static IReadOnlyDictionary<string, string> Parse(string text)
    {
        var jieguo = new Dictionary<string, string>(StringComparer.Ordinal);
        if (string.IsNullOrEmpty(text)) return jieguo;

        // Most native snapshots have no continuations. Work on their original text
        // directly; do not allocate a temporary string and list entry per line.
        ReadOnlySpan<char> tail = text.AsSpan();
        StringBuilder? continued = null;
        while (!tail.IsEmpty)
        {
            int zhongdian = tail.IndexOfAny('\r', '\n');
            ReadOnlySpan<char> hangWenben = zhongdian < 0 ? tail : tail[..zhongdian];
            if (zhongdian < 0) tail = default;
            else
            {
                int skip = zhongdian + 1;
                if (tail[zhongdian] == '\r' && skip < tail.Length && tail[skip] == '\n') skip++;
                tail = tail[skip..];
            }

            if (EndsWithOddBackslashes(hangWenben))
            {
                (continued ??= new StringBuilder()).Append(hangWenben[..^1]);
                continue;
            }
            if (continued is null) dqtmx(hangWenben, jieguo);
            else
            {
                continued.Append(hangWenben);
                dqtmx(continued.ToString().AsSpan(), jieguo);
                continued = null;
            }
        }
        if (continued is { Length: > 0 }) dqtmx(continued.ToString().AsSpan(), jieguo);
        return jieguo;
    }
    public static IReadOnlyDictionary<string, string> ActivePins(string text)
    {
        var zhiJi = Parse(text);
        var jieguo = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        // Some CubeMX saves leave residual Mcu.PinN and Pin.Signal keys above the declared
        // count. They are not active pads. Older IOC files may omit a usable count.
        var counted = int.TryParse(GetValue(zhiJi, "Mcu.PinsNb")?.Trim(), NumberStyles.None,
            CultureInfo.InvariantCulture, out int yinjiaoShuliang);
        foreach (var peidui in zhiJi)
        {
            var pipeiJieguo = PinKeyRegex.Match(peidui.Key);
            if (!pipeiJieguo.Success) continue;
            if (counted && (!int.TryParse(pipeiJieguo.Groups["n"].Value, NumberStyles.None,
                CultureInfo.InvariantCulture, out int n) || n >= yinjiaoShuliang)) continue;
            var yinjiao = peidui.Value.Trim();
            if (yinjiao.Length == 0) continue;

            // Official CubeMX stores the signal under the referenced pin name (e.g. PA9.Signal=USART1_TX).
            // Older/alternate files may use Mcu.PinN.Signal; fall back to that.
            var xinhao = GetValue(zhiJi, yinjiao + ".Signal")
                ?? GetValue(zhiJi, "Mcu.Pin" + pipeiJieguo.Groups["n"].Value + ".Signal")
                ?? "";
            xinhao = xinhao.Trim();
            if (xinhao.Length == 0) continue;
            jieguo[yinjiao] = xinhao;
        }
        return jieguo;
    }

    public static string? GetValue(IReadOnlyDictionary<string, string> values, string key)
    {
        if (values is null || string.IsNullOrEmpty(key)) return null;
        if (values.TryGetValue(key, out var zhijieXiang)) return zhijieXiang;
        if (values.TryGetValue(key + ".Ext", out var extended)) return extended;
        return null;
    }

    public static string? IdentifyReference(IReadOnlyDictionary<string, string> values)
    {
        foreach (var jian in new[] { "Mcu.UserName", "Mcu.Name", "Mcu.CPN" })
        {
            var zhi = GetValue(values, jian);
            if (!string.IsNullOrWhiteSpace(zhi)) return zhi.Trim();
        }
        return null;
    }

    public static bool MatchesReference(IReadOnlyDictionary<string, string> values, string referenceName)
    {
        if (string.IsNullOrWhiteSpace(referenceName)) return false;
        var yinyong = IdentifyReference(values);
        if (string.IsNullOrWhiteSpace(yinyong)) return false;
        return string.Equals(yinyong, referenceName.Trim(), StringComparison.OrdinalIgnoreCase);
    }

    private static bool EndsWithOddBackslashes(ReadOnlySpan<char> segment)
    {
        if (segment.IsEmpty || segment[^1] != '\\') return false;
        int i = segment.Length - 1;
        while (i > 0 && segment[i - 1] == '\\') i--;
        return ((segment.Length - i) & 1) != 0;
    }

    private static void dqtmx(ReadOnlySpan<char> physical, Dictionary<string,string> result)
    {
        var hangWenben = physical.TrimStart();
        if (hangWenben.IsEmpty || hangWenben[0] is '#' or '!') return;
        int suoyin = 0;
        bool escaped = false;
        while (suoyin < hangWenben.Length)
        {
            char ch = hangWenben[suoyin];
            if (escaped) { escaped = false; suoyin++; continue; }
            if (ch == '\\') { escaped = true; suoyin++; continue; }
            if (ch is '=' or ':' || char.IsWhiteSpace(ch)) break;
            suoyin++;
        }
        if (suoyin == 0) return;
        string jian = Unescape(hangWenben[..suoyin].ToString());
        int weizhi = suoyin;
        while (weizhi < hangWenben.Length && char.IsWhiteSpace(hangWenben[weizhi])) weizhi++;
        if (weizhi < hangWenben.Length && hangWenben[weizhi] is '=' or ':')
        {
            weizhi++;
            while (weizhi < hangWenben.Length && char.IsWhiteSpace(hangWenben[weizhi])) weizhi++;
        }
        result[jian] = Unescape(hangWenben[weizhi..].ToString());
    }
    private static string Unescape(string value)
    {
        if (value.IndexOf('\\') < 0) return value;
        var builder = new StringBuilder(value.Length);
        for (var xunhuanSuoyin = 0; xunhuanSuoyin < value.Length; xunhuanSuoyin++)
        {
            var ch = value[xunhuanSuoyin];
            if (ch != '\\' || xunhuanSuoyin + 1 >= value.Length) { builder.Append(ch); continue; }
            var xiayiXiang = value[++xunhuanSuoyin];
            switch (xiayiXiang)
            {
                case 't': builder.Append('\t'); break;
                case 'n': builder.Append('\n'); break;
                case 'r': builder.Append('\r'); break;
                case 'f': builder.Append('\f'); break;
                case 'u':
                    if (xunhuanSuoyin + 4 < value.Length && int.TryParse(value.AsSpan(xunhuanSuoyin + 1, 4), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var daima))
                    {
                        builder.Append((char)daima);
                        xunhuanSuoyin += 4;
                    }
                    else builder.Append('u');
                    break;
                default: builder.Append(xiayiXiang); break;
            }
        }
        return builder.ToString();
    }
}
