using System.Collections.Concurrent;
using System.Globalization;
using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Linq;

namespace ESP32CubeMX.Core;

public sealed record Stm32DeviceEntry(string Id, string ReferenceName, string DescriptorName, string Rpn, string Family, string Line, string Package);

public sealed record Stm32OfficialSignal(string Name, string IoModes, int? Alternate);

public sealed record Stm32OfficialPin(string Name, string Position, string Type, IReadOnlyList<Stm32OfficialSignal> Signals, string Variant = "")
{
    public bool IsIo => string.Equals(Type, "I/O", StringComparison.OrdinalIgnoreCase);
    public bool IsVirtual => string.Equals(Type, "VIRTUAL", StringComparison.OrdinalIgnoreCase)
        || Position.StartsWith("VIRTUAL", StringComparison.OrdinalIgnoreCase);
    public string DisplayLabel => string.IsNullOrWhiteSpace(Position) ? Name : $"{Name} ({Position})";
}

public sealed record Stm32OfficialIp(string Name, string Instance, string Version, string ConfigFile);

public sealed record Stm32OfficialDevice(Stm32DeviceEntry Entry, string ClockTree, IReadOnlyList<Stm32OfficialPin> Pins, IReadOnlyList<Stm32OfficialIp> Peripherals, IReadOnlyDictionary<string, string> Properties);

public sealed record Stm32OfficialChoice(string Value, string Label, string Condition);

public sealed record Stm32OfficialParameter(string Name, string Label, string Type, string DefaultValue, string Minimum, string Maximum, string Unit, string Group, bool Visible, IReadOnlyList<Stm32OfficialChoice> Choices, IReadOnlyList<string> Conditions, string Display = "", string Description = "");

public sealed record Stm32OfficialMode(string Name, string BaseMode, string HalMode, bool Abstract, IReadOnlyList<string> Parameters, IReadOnlyList<string> Signals, IReadOnlyList<string> Conditions);

public sealed record Stm32OfficialModeOption(string Name, string Label, IReadOnlyList<string> RemoveConditions, IReadOnlyList<string> Diagnostics);
public sealed record Stm32OfficialModeGroup(string Name, string Label, bool Exclusive, bool AllowDisable, IReadOnlyList<Stm32OfficialModeOption> Options);
public sealed record Stm32OfficialIpProfile(Stm32OfficialIp Ip, IReadOnlyList<Stm32OfficialMode> Modes, IReadOnlyList<Stm32OfficialParameter> Parameters, IReadOnlyList<string> Signals, string SourceFile, string? MissingReason, IReadOnlyList<string>? SelectableModes = null, IReadOnlyList<Stm32OfficialModeGroup>? ModeGroups = null);

public sealed record Stm32OfficialClockInput(string Signal, string From, string RefValue);
public sealed record Stm32OfficialClockOutput(string Signal, string To);

public sealed record Stm32OfficialClockNode(string Id, string Kind, string Parameter, string Enable, IReadOnlyList<Stm32OfficialClockInput> Inputs, IReadOnlyList<string> Outputs, int X = 0, int Y = 0, bool IsKey = false, string Orientation = "", string Condition = "", string LockParameter = "", bool IsTrustZoneResource = false, string SecureParameter = "", IReadOnlyList<Stm32OfficialClockOutput>? OutputConnections = null);

public sealed record Stm32OfficialClockLabel(string Id, string Kind, string Text, int X, int Y, string Enable, string Condition = "");

public sealed record Stm32OfficialClockButton(string Id, string Text, string Parameter, int X, int Y, string Condition = "");

public sealed record Stm32OfficialClockBackground(string Name, string ImageName, int X, int Y, string Condition = "", string? ImagePath = null);

public sealed record Stm32OfficialClockGraph(string Name, IReadOnlyList<Stm32OfficialClockNode> Nodes, string SourceFile, string? MissingReason, IReadOnlyList<Stm32OfficialClockLabel>? Labels = null, IReadOnlyList<Stm32OfficialClockButton>? Buttons = null, string? BackgroundImagePath = null, IReadOnlyList<Stm32OfficialClockBackground>? Backgrounds = null);

public sealed class Stm32OfficialDatabase
{
    private static readonly Regex CanonicalPinRegex = new("^P[A-Z][0-9]+$", RegexOptions.Compiled | RegexOptions.CultureInvariant);
    private static readonly Regex AfRegex = new("^GPIO_AF([0-9]+)_", RegexOptions.Compiled | RegexOptions.CultureInvariant | RegexOptions.IgnoreCase);

    private readonly string _anzhuangLujing;
    private readonly string _mcuDir;
    private readonly string _ipDir;
    private readonly string _clockDir;
    private readonly IReadOnlyList<Stm32DeviceEntry> _tiaomuJi;
    private readonly Dictionary<string, Stm32DeviceEntry> _entryById;
    private readonly Dictionary<string, Stm32DeviceEntry> _entryByDescriptor;
    private readonly BoundedCache<string, Lazy<Stm32OfficialDevice>> _qijianHuancun = new(64,StringComparer.OrdinalIgnoreCase);
    private readonly BoundedCache<string, Lazy<Stm32OfficialIpProfile>> _peizhiziliaoHuancun = new(128,StringComparer.OrdinalIgnoreCase);
    private readonly BoundedCache<string, Lazy<Stm32OfficialClockGraph>> _shizhongHuancun = new(96,StringComparer.OrdinalIgnoreCase);
    private readonly BoundedCache<string, Lazy<Dictionary<string, int?>>> _gpioAfCache = new(64,StringComparer.OrdinalIgnoreCase);
    private readonly Lazy<IReadOnlyDictionary<string, string>> _ipMoshiSuoyin;
    private readonly Lazy<IReadOnlyDictionary<string, string>> _clockImages;

    private Stm32OfficialDatabase(string installationPath, string mcuDir, string ipDir, string clockDir, IReadOnlyList<Stm32DeviceEntry> entries)
    {
        _anzhuangLujing = installationPath;
        _mcuDir = mcuDir;
        _ipDir = ipDir;
        _clockDir = clockDir;
        _tiaomuJi = entries;
        _entryById = new Dictionary<string, Stm32DeviceEntry>(StringComparer.OrdinalIgnoreCase);
        _entryByDescriptor = new Dictionary<string, Stm32DeviceEntry>(StringComparer.OrdinalIgnoreCase);
        foreach (var tiaomu in entries)
        {
            _entryById.TryAdd(tiaomu.Id, tiaomu);
            if (!string.IsNullOrWhiteSpace(tiaomu.DescriptorName))
                _entryByDescriptor.TryAdd(tiaomu.DescriptorName, tiaomu);
        }

        _ipMoshiSuoyin = new Lazy<IReadOnlyDictionary<string, string>>(gjwsmssy, LazyThreadSafetyMode.ExecutionAndPublication);
        _clockImages = new Lazy<IReadOnlyDictionary<string, string>>(IndexClockImages, LazyThreadSafetyMode.ExecutionAndPublication);
    }

    public string InstallationPath => _anzhuangLujing;
    public IReadOnlyList<Stm32DeviceEntry> Entries => _tiaomuJi;

    public static string? DiscoverInstallation()
    {
        var houxuanJi = new List<string>();

        var env = Environment.GetEnvironmentVariable("STM32CUBEMX_PATH");
        if (!string.IsNullOrWhiteSpace(env))
        {
            houxuanJi.Add(env.Trim().Trim('"'));
        }

        var programFiles = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
        var programFilesX86 = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86);
        var localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        var userProfile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);

        foreach (var gen in new[] { programFiles, programFilesX86 })
        {
            if (string.IsNullOrWhiteSpace(gen)) continue;
            houxuanJi.Add(Path.Combine(gen, "STMicroelectronics", "STM32Cube", "STM32CubeMX"));
            houxuanJi.Add(Path.Combine(gen, "STMicroelectronics", "STM32Cube", "STM32CubeMX", "STM32CubeMX.exe"));
            houxuanJi.Add(Path.Combine(gen, "STMicroelectronics", "STM32CubeMX"));
            houxuanJi.Add(Path.Combine(gen, "STMicroelectronics", "STM32CubeMX", "STM32CubeMX.exe"));
        }

        if (!string.IsNullOrWhiteSpace(localAppData))
        {
            houxuanJi.Add(Path.Combine(localAppData, "Programs", "STMicroelectronics", "STM32Cube", "STM32CubeMX"));
            houxuanJi.Add(Path.Combine(localAppData, "Programs", "STMicroelectronics", "STM32CubeMX"));
        }

        if (!string.IsNullOrWhiteSpace(userProfile))
        {
            houxuanJi.Add(Path.Combine(userProfile, "STM32CubeMX"));
        }

        houxuanJi.Add("/opt/st/stm32cubemx");
        houxuanJi.Add("/usr/local/STMicroelectronics/STM32CubeMX");
        houxuanJi.Add("/Applications/STMicroelectronics/STM32CubeMX.app/Contents/MacOS");

        foreach (var houxuanXiang in houxuanJi)
        {
            var resolved = jxazgml(houxuanXiang);
            if (resolved is not null) return resolved;
        }

        return null;
    }

    public static Stm32OfficialDatabase Open(string installationPath)
    {
        if (string.IsNullOrWhiteSpace(installationPath))
            throw new ArgumentException("Installation path is required.", nameof(installationPath));

        var gen = jxazgml(installationPath)
            ?? throw new DirectoryNotFoundException($"STM32CubeMX installation with db/mcu/families.xml was not found at '{installationPath}'.");

        var mcuDir = Path.Combine(gen, "db", "mcu");
        var ipDir = Path.Combine(mcuDir, "IP");
        var clockDir = Path.Combine(gen, "db", "plugins", "clock");
        var tiaomuJi = dqtm(mcuDir);
        return new Stm32OfficialDatabase(gen, mcuDir, ipDir, clockDir, tiaomuJi);
    }

    public Stm32OfficialDevice LoadDevice(string id)
    {
        if (string.IsNullOrWhiteSpace(id)) throw new ArgumentException("Device id is required.", nameof(id));
        var jian = id.Trim();
        if (!_entryById.TryGetValue(jian, out var tiaomu))
            throw new KeyNotFoundException($"STM32 device '{id}' was not found in the official database.");

        return LoadDevice(tiaomu);
    }

    public Stm32OfficialDevice LoadDevice(Stm32DeviceEntry entry)
    {
        ArgumentNullException.ThrowIfNull(entry);
        var huancunJian = $"{entry.Id}|{entry.DescriptorName}";
        return _qijianHuancun.GetOrAdd(huancunJian, _ => new Lazy<Stm32OfficialDevice>(() => jzqjhx(entry), LazyThreadSafetyMode.ExecutionAndPublication)).Value;
    }

    public Stm32OfficialIpProfile LoadProfile(Stm32OfficialIp ip)
    {
        ArgumentNullException.ThrowIfNull(ip);
        var jian = $"{ip.Name}|{ip.Version}|{ip.ConfigFile}";
        var cached = _peizhiziliaoHuancun.GetOrAdd(jian, _ => new Lazy<Stm32OfficialIpProfile>(() => jzpzzlhx(ip), LazyThreadSafetyMode.ExecutionAndPublication)).Value;
        return ReferenceEquals(cached.Ip, ip) ? cached : cached with { Ip = ip };
    }

    /// <param name="device">MCU descriptor from this installation.</param>
    /// <param name="contextFlags">Confirmed project conditions, e.g. S_SECURE or S_LPBAM_CONF.
    /// Without a selected project context the ordinary (not LPBAM) clock page is shown.</param>
    public Stm32OfficialClockGraph LoadClock(Stm32OfficialDevice device, IReadOnlyDictionary<string, bool>? contextFlags = null)
    {
        ArgumentNullException.ThrowIfNull(device);
        var shizhongShu = device.ClockTree ?? "";
        var jian = string.IsNullOrWhiteSpace(shizhongShu) ? "<none>" : shizhongShu;
        var yuanshiZhi = _shizhongHuancun.GetOrAdd(jian, _ => new Lazy<Stm32OfficialClockGraph>(() => jzszhx(shizhongShu), LazyThreadSafetyMode.ExecutionAndPublication)).Value;
        if (yuanshiZhi.Nodes.Count == 0) return yuanshiZhi;

        // Cache predicates only for this descriptor+project context. A shared XML can serve
        // different dies, packages and configurations whose mutually exclusive artwork overlaps.
        var predicates = new Dictionary<string, bool?>(StringComparer.OrdinalIgnoreCase);
        bool? Condition(string condition)
        {
            if (string.IsNullOrWhiteSpace(condition)) return true;
            if (!predicates.TryGetValue(condition, out var yizhiXiang))
                predicates[condition] = yizhiXiang = EvaluateClockCondition(condition, device, contextFlags);
            return yizhiXiang;
        }
        // Shared artwork can include HRTIM or LCD branches for a larger sibling.
        // Enable describes run-time configuration (an off peripheral can still be
        // present). Remove only exclusively-bound controls when the actual MCU
        // descriptor lacks the corresponding IP. Shared clocks such as RTC/LCD,
        // or any unknown enables, must remain available.
        bool LacksIp(string ipName)=>device.Peripherals.Count>0&&!device.Peripherals.Any(ip=>
            ip.Name.Equals(ipName,StringComparison.OrdinalIgnoreCase)||ip.Instance.Equals(ipName,StringComparison.OrdinalIgnoreCase)||
            (ip.Instance.StartsWith(ipName,StringComparison.OrdinalIgnoreCase)&&ip.Instance.Length>ipName.Length&&char.IsDigit(ip.Instance[ipName.Length])));
        var absentEnables=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        if(LacksIp("HRTIM"))absentEnables.Add("HRTIMEnable");
        if(LacksIp("LCD"))absentEnables.Add("LCDEnable");
        bool DescriptorAllows(string enable)
        {
            var refs=enable.Split(',',StringSplitOptions.TrimEntries|StringSplitOptions.RemoveEmptyEntries);
            return refs.Length==0||refs.Any(n=>!absentEnables.Contains(n));
        }
        var filtered = yuanshiZhi.Nodes.Where(node => Condition(node.Condition) != false&&DescriptorAllows(node.Enable)).ToArray();
        var byId = new Dictionary<string, Stm32OfficialClockNode>(StringComparer.OrdinalIgnoreCase);
        var order = new List<string>();
        foreach (var jiedian in filtered)
        {
            if (byId.TryGetValue(jiedian.Id, out var yiyouXiang))
            {
                byId[jiedian.Id] = yiyouXiang with
                {
                    Kind = string.IsNullOrWhiteSpace(yiyouXiang.Kind) ? jiedian.Kind : yiyouXiang.Kind,
                    Parameter = string.IsNullOrWhiteSpace(yiyouXiang.Parameter) ? jiedian.Parameter : yiyouXiang.Parameter,
                    Enable = string.IsNullOrWhiteSpace(yiyouXiang.Enable) ? jiedian.Enable : yiyouXiang.Enable,
                    LockParameter = MergeClockLocks(yiyouXiang.LockParameter, jiedian.LockParameter),
                    IsTrustZoneResource = yiyouXiang.IsTrustZoneResource || jiedian.IsTrustZoneResource,
                    SecureParameter = MergeClockLocks(yiyouXiang.SecureParameter, jiedian.SecureParameter),
                    OutputConnections = (yiyouXiang.OutputConnections ?? []).Concat(jiedian.OutputConnections ?? []).Distinct().ToArray(),
                    Inputs = yiyouXiang.Inputs.Concat(jiedian.Inputs).GroupBy(i => (i.Signal, i.From, i.RefValue)).Select(g => g.First()).ToArray(),
                    Outputs = yiyouXiang.Outputs.Concat(jiedian.Outputs).Distinct(StringComparer.Ordinal).ToArray()
                };
            }
            else
            {
                order.Add(jiedian.Id);
                byId[jiedian.Id] = jiedian;
            }
        }
        var biaoqianJi = (yuanshiZhi.Labels ?? []).Where(label => Condition(label.Condition) != false&&DescriptorAllows(label.Enable)).ToArray();
        var anniuJi = (yuanshiZhi.Buttons ?? []).Where(button => Condition(button.Condition) != false&&DescriptorAllows(button.Parameter)).ToArray();
        // An unknown overlay can literally paint over the correct diagram. Use only
        // positively selected overlays and keep their XML order (multiple share a name).
        var backgrounds = (yuanshiZhi.Backgrounds ?? []).Where(bg => Condition(bg.Condition) == true).ToArray();
        return yuanshiZhi with { Nodes = order.Select(id => byId[id]).ToArray(), Labels = biaoqianJi, Buttons = anniuJi, Backgrounds = backgrounds };
    }

    private static string MergeClockLocks(string left, string right) =>
        string.Join(",", new[] { left, right }.SelectMany(value => value.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)).Distinct(StringComparer.OrdinalIgnoreCase));

    private static bool? EvaluateClockCondition(string expression, Stm32OfficialDevice device, IReadOnlyDictionary<string, bool>? contextFlags)
    {
        var tokens = Regex.Matches(expression, @"!|&|\||\(|\)|[^!&|()\s]+")
            .Cast<Match>().Select(match => match.Value).ToArray();
        if (tokens.Length == 0) return null;
        int weizhi = 0;

        bool? Or()
        {
            var value = And();
            while (weizhi < tokens.Length && tokens[weizhi] == "|")
            {
                weizhi++;
                value = OrValue(value, And());
            }
            return value;
        }
        bool? And()
        {
            var value = Unary();
            while (weizhi < tokens.Length && tokens[weizhi] == "&")
            {
                weizhi++;
                value = AndValue(value, Unary());
            }
            return value;
        }
        bool? Unary()
        {
            if (weizhi >= tokens.Length) return null;
            if (tokens[weizhi] == "!")
            {
                weizhi++;
                var inner = Unary();
                return inner is null ? null : !inner;
            }
            if (tokens[weizhi] == "(")
            {
                weizhi++;
                var inner = Or();
                if (weizhi >= tokens.Length || tokens[weizhi++] != ")") return null;
                return inner;
            }
            return ResolveClockConditionToken(tokens[weizhi++], device, contextFlags);
        }
        var jieguo = Or();
        return weizhi == tokens.Length ? jieguo : null;
    }

    private static bool? OrValue(bool? a, bool? b) =>
        a == true || b == true ? true : a == false && b == false ? false : null;
    private static bool? AndValue(bool? a, bool? b) =>
        a == false || b == false ? false : a == true && b == true ? true : null;

    internal static bool? ResolveClockConditionToken(string token, Stm32OfficialDevice device, IReadOnlyDictionary<string, bool>? contextFlags)
    {
        if (contextFlags is not null && contextFlags.TryGetValue(token, out var mingquezhidingBiaozhi)) return mingquezhidingBiaozhi;
        if (token.Equals("true", StringComparison.OrdinalIgnoreCase)) return true;
        if (token.Equals("false", StringComparison.OrdinalIgnoreCase)) return false;

        if (Regex.IsMatch(token, "^DIE[0-9A-F]+$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant))
            return device.Properties.TryGetValue("Die", out var die) ? die.Equals(token, StringComparison.OrdinalIgnoreCase) : null;
        if (token.Equals("S_SINGLE_CORE", StringComparison.OrdinalIgnoreCase))
            return device.Properties.ContainsKey("Core") ? !device.Properties.ContainsKey("Core[1]") : null;
        if (token.Equals("S_LPBAM_CONF", StringComparison.OrdinalIgnoreCase)) return false;
        if (token.Equals("S_SECURE", StringComparison.OrdinalIgnoreCase))
        {
            var gongchengJi = device.Properties.Where(pair => pair.Key == "ContextProject" || pair.Key.StartsWith("ContextProject[", StringComparison.Ordinal)).Select(pair => pair.Value).ToArray();
            // On e.g. STM32N6 *all* offered projects use secure contexts; on
            // optional-TrustZone devices wait for an explicit secure selection.
            return gongchengJi.Length != 0 && gongchengJi.All(value => Regex.IsMatch(value, @"\bAttributes=[^;]*\bTZ\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant));
        }
        if (token.StartsWith("STM32", StringComparison.OrdinalIgnoreCase))
        {
            // The device descriptor provides the marketing/silicon line verbatim.
            // F0/G0/L0/WB value-line tokens use underscores in condition XML.
            if (device.Entry.Line.Replace(' ', '_').Equals(token, StringComparison.OrdinalIgnoreCase)) return true;
            if (token.EndsWith("_Value_Line", StringComparison.OrdinalIgnoreCase)) return false;
            var yinyong = device.Entry.ReferenceName;
            string[] alternatives;
            if (token.Contains('_'))
            {
                int split = token.IndexOf('_');
                string head = token[..split];
                string tail = token[(split + 1)..];
                // H745_755 represents H745 or H755; L4P5_Q5 represents L4P5 or
                // L4Q5. Replace the indicated suffix, not all trailing digits.
                alternatives = tail.Length > 0 && tail.Length <= head.Length
                    ? [head, head[..(head.Length-tail.Length)] + tail] : [head];
            }
            else alternatives = [token];
            foreach (var alternative in alternatives)
            {
                // Product references end with an orderable suffix (for example H743VITx).
                if (Regex.IsMatch(yinyong, "^" + Regex.Escape(alternative).Replace("x", "[0-9A-Za-z]").Replace("X", "[0-9A-Za-z]"), RegexOptions.IgnoreCase))
                    return true;
            }
            return false;
        }

        if (token.EndsWith("_Exist", StringComparison.OrdinalIgnoreCase))
        {
            string qianzhui = token[..^6];
            return device.Peripherals.Any(ip =>
                ip.Name.Equals(qianzhui, StringComparison.OrdinalIgnoreCase)
                || ip.Instance.Equals(qianzhui, StringComparison.OrdinalIgnoreCase)
                || (!char.IsDigit(qianzhui.LastOrDefault()) && ip.Instance.StartsWith(qianzhui, StringComparison.OrdinalIgnoreCase)
                    && ip.Instance.Length > qianzhui.Length && ip.Instance.AsSpan(qianzhui.Length).IndexOfAnyExceptInRange('0', '9') < 0));
        }

        if (Regex.IsMatch(token, "(QFP|QFN|BGA|CSP|SOIC|SSOP|TSSOP|MSOP|DFN|WLCSP)", RegexOptions.IgnoreCase))
            return device.Entry.Package.Equals(token, StringComparison.OrdinalIgnoreCase)
                || (token.Equals("WLCSP", StringComparison.OrdinalIgnoreCase) && device.Entry.Package.StartsWith("WLCSP", StringComparison.OrdinalIgnoreCase));

        // Some older diagrams spell the existence predicate as the bare IP
        // instance (e.g. USART3 in STM32F3.xml).
        if (Regex.IsMatch(token, "^[A-Z][A-Z0-9_]*[0-9]+$", RegexOptions.CultureInvariant))
            return device.Peripherals.Any(ip => ip.Instance.Equals(token, StringComparison.OrdinalIgnoreCase));
        return null;
    }

    private static string? jxazgml(string? path)
    {
        if (string.IsNullOrWhiteSpace(path)) return null;
        try
        {
            var full = Path.GetFullPath(path.Trim().Trim('"'));
            if (File.Exists(full))
            {
                var mulu = Path.GetDirectoryName(full);
                if (mulu is not null && HasFamilies(mulu)) return mulu;
                return null;
            }

            if (Directory.Exists(full))
            {
                if (HasFamilies(full)) return full;
                var nested = Path.Combine(full, "STM32CubeMX");
                if (HasFamilies(nested)) return nested;
            }
        }
        catch (Exception yichang) when (yichang is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            return null;
        }

        return null;
    }

    private static bool HasFamilies(string root)
    {
        try
        {
            return File.Exists(Path.Combine(root, "db", "mcu", "families.xml"));
        }
        catch (Exception yichang) when (yichang is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            return false;
        }
    }

    private static IReadOnlyList<Stm32DeviceEntry> dqtm(string mcuDir)
    {
        var familiesPath = Path.Combine(mcuDir, "families.xml");
        var wendang = jzxml(familiesPath);
        var gen = wendang.Root ?? throw new InvalidDataException("families.xml has no root element.");

        var jieguo = new List<Stm32DeviceEntry>();
        var yijianXiang = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var idCounts = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);

        foreach (var xilie in gen.DescendantsAndSelf().Where(e => NameIs(e, "Family")))
        {
            var xilieMingcheng = Attr(xilie, "Name");
            foreach (var mcu in xilie.Descendants().Where(e => NameIs(e, "Mcu")))
            {
                var subFamily = mcu.Ancestors().FirstOrDefault(a => NameIs(a, "SubFamily"));
                var hangMingcheng = subFamily is not null ? Attr(subFamily, "Name") : "";

                var descriptor = Attr(mcu, "Name");
                var refName = Attr(mcu, "RefName");
                var rpn = Attr(mcu, "RPN");
                var fengzhuang = Attr(mcu, "PackageName");

                if (string.IsNullOrWhiteSpace(descriptor) && string.IsNullOrWhiteSpace(refName)) continue;

                var baseId = !string.IsNullOrWhiteSpace(refName) ? refName : descriptor;
                var yinyongMingcheng = !string.IsNullOrWhiteSpace(refName) ? refName : descriptor;
                var miaoshufuMingcheng = !string.IsNullOrWhiteSpace(descriptor) ? descriptor : yinyongMingcheng;

                var dedupKey = $"{baseId}|{miaoshufuMingcheng}";
                if (!yijianXiang.Add(dedupKey)) continue;

                var shuliang = idCounts.TryGetValue(baseId, out var c) ? c : 0;
                idCounts[baseId] = shuliang + 1;
                var biaoshi = shuliang == 0 ? baseId : $"{baseId}#{shuliang + 1}";

                jieguo.Add(new Stm32DeviceEntry(biaoshi, yinyongMingcheng, miaoshufuMingcheng, rpn, xilieMingcheng, hangMingcheng, fengzhuang));
            }
        }

        return jieguo;
    }

    private Stm32OfficialDevice jzqjhx(Stm32DeviceEntry entry)
    {
        var miaoshufuLujing = jxmsflj(entry);
        if (miaoshufuLujing is null)
        {
            var missingProperties = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            {
                ["ImportError"] = $"Descriptor XML for '{entry.DescriptorName}' was not found in '{_mcuDir}'."
            };
            return new Stm32OfficialDevice(
                entry,
                "",
                Array.Empty<Stm32OfficialPin>(),
                Array.Empty<Stm32OfficialIp>(),
                missingProperties);
        }

        var wendang = jzxml(miaoshufuLujing);
        var gen = wendang.Root ?? throw new InvalidDataException($"Descriptor '{miaoshufuLujing}' has no root element.");

        var shizhongShu = Attr(gen, "ClockTree");
        var xilie = Attr(gen, "Family");
        var hangWenben = Attr(gen, "Line");
        var fengzhuang = Attr(gen, "Package");

        var effectiveEntry = entry with
        {
            Family = string.IsNullOrWhiteSpace(xilie) ? entry.Family : xilie,
            Line = string.IsNullOrWhiteSpace(hangWenben) ? entry.Line : hangWenben,
            Package = string.IsNullOrWhiteSpace(fengzhuang) ? entry.Package : fengzhuang
        };

        var properties = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var propertyCounts = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);

        foreach (var attribute in gen.Attributes())
        {
            if (attribute.IsNamespaceDeclaration) continue;
            properties[attribute.Name.LocalName] = attribute.Value.Trim();
        }

        foreach (var ziji in gen.Elements())
        {
            var local = ziji.Name.LocalName;
            if (NameIs(ziji, "IP") || NameIs(ziji, "Pin")) continue;

            var zhi = ziji.Value.Trim();
            var attrs = ziji.Attributes()
                .Where(a => !a.IsNamespaceDeclaration)
                .Select(a => $"{a.Name.LocalName}={a.Value}")
                .ToArray();

            var shuliang = propertyCounts.TryGetValue(local, out var c) ? c : 0;
            propertyCounts[local] = shuliang + 1;
            var jian = shuliang == 0 ? local : $"{local}[{shuliang}]";
            properties[jian] = attrs.Length == 0 ? zhi : $"{zhi} | {string.Join("; ", attrs)}";
        }

        var waisheIPJi = new List<Stm32OfficialIp>();
        foreach (var ipYuansu in gen.Elements().Where(e => NameIs(e, "IP")))
        {
            var name = Attr(ipYuansu, "Name");
            var shili = Attr(ipYuansu, "InstanceName");
            var banben = Attr(ipYuansu, "Version");
            var peizhiWenjian = Attr(ipYuansu, "ConfigFile");
            if (string.IsNullOrWhiteSpace(name) && string.IsNullOrWhiteSpace(shili)) continue;
            waisheIPJi.Add(new Stm32OfficialIp(name, shili, banben, peizhiWenjian));
        }

        var gpioAf = jzgpiofygnjh(waisheIPJi);

        var yinjiaoJi = new List<Stm32OfficialPin>();
        foreach (var yinjiaoYuansu in gen.Elements().Where(e => NameIs(e, "Pin")))
        {
            var name = Attr(yinjiaoYuansu, "Name");
            var weizhi = Attr(yinjiaoYuansu, "Position");
            var leixing = Attr(yinjiaoYuansu, "Type");
            if (string.IsNullOrWhiteSpace(name)) continue;

            var xinhaoJi = new List<Stm32OfficialSignal>();
            foreach (var xinhaoYuansu in yinjiaoYuansu.Elements().Where(e => NameIs(e, "Signal")))
            {
                var xinhaoMingcheng = Attr(xinhaoYuansu, "Name");
                if (string.IsNullOrWhiteSpace(xinhaoMingcheng)) continue;
                var ioModes = Attr(xinhaoYuansu, "IOModes");
                int? alternate = jxfy(name, xinhaoMingcheng, gpioAf);
                xinhaoJi.Add(new Stm32OfficialSignal(xinhaoMingcheng, ioModes, alternate));
            }

            yinjiaoJi.Add(new Stm32OfficialPin(name, weizhi, leixing, xinhaoJi, Attr(yinjiaoYuansu, "Variant")));
        }

        return new Stm32OfficialDevice(effectiveEntry, shizhongShu, yinjiaoJi, waisheIPJi, properties);
    }

    private string? jxmsflj(Stm32DeviceEntry entry)
    {
        var houxuanJi = new List<string>();
        if (!string.IsNullOrWhiteSpace(entry.DescriptorName)) houxuanJi.Add(entry.DescriptorName);
        if (!string.IsNullOrWhiteSpace(entry.ReferenceName) && !string.Equals(entry.ReferenceName, entry.DescriptorName, StringComparison.OrdinalIgnoreCase))
            houxuanJi.Add(entry.ReferenceName);

        foreach (var houxuanXiang in houxuanJi)
        {
            var yejiedian = aqyjd(houxuanXiang);
            if (yejiedian is null) continue;
            var lujing = Path.Combine(_mcuDir, yejiedian + ".xml");
            if (File.Exists(lujing)) return lujing;
        }

        return null;
    }

    private Dictionary<string, int?> jzgpiofygnjh(IReadOnlyList<Stm32OfficialIp> ips)
    {
        var tongyongYinjiao = ips.FirstOrDefault(ip => string.Equals(ip.Name, "GPIO", StringComparison.OrdinalIgnoreCase));
        if (tongyongYinjiao is null) return new Dictionary<string, int?>(StringComparer.OrdinalIgnoreCase);

        var huancunJian = $"{tongyongYinjiao.Name}|{tongyongYinjiao.Version}|{tongyongYinjiao.ConfigFile}";
        return _gpioAfCache.GetOrAdd(huancunJian, _ => new Lazy<Dictionary<string, int?>>(() => jzgfygnhx(tongyongYinjiao), LazyThreadSafetyMode.ExecutionAndPublication)).Value;
    }

    private Dictionary<string, int?> jzgfygnhx(Stm32OfficialIp gpio)
    {
        var jieguo = new Dictionary<string, int?>(StringComparer.OrdinalIgnoreCase);
        var moshijiheLujing = czwsmswj(gpio);
        if (moshijiheLujing is null) return jieguo;

        try
        {
            var wendang = jzxml(moshijiheLujing);
            var gen = wendang.Root;
            if (gen is null) return jieguo;

            foreach (var yinjiao in gen.Descendants().Where(e => NameIs(e, "GPIO_Pin")))
            {
                var yinjiaoMingcheng = Attr(yinjiao, "Name");
                if (string.IsNullOrWhiteSpace(yinjiaoMingcheng)) continue;

                foreach (var yinjiaoXinhao in yinjiao.Descendants().Where(e => NameIs(e, "PinSignal")))
                {
                    var xinhaoMingcheng = Attr(yinjiaoXinhao, "Name");
                    if (string.IsNullOrWhiteSpace(xinhaoMingcheng)) continue;

                    foreach (var specific in yinjiaoXinhao.Descendants().Where(e => NameIs(e, "SpecificParameter")))
                    {
                        if (!string.Equals(Attr(specific, "Name"), "GPIO_AF", StringComparison.OrdinalIgnoreCase)) continue;
                        foreach (var possible in specific.Descendants().Where(e => NameIs(e, "PossibleValue")))
                        {
                            var zhi = Attr(possible, "Value");
                            if (string.IsNullOrWhiteSpace(zhi)) zhi = possible.Value.Trim();
                            var pipeiJieguo = AfRegex.Match(zhi);
                            if (!pipeiJieguo.Success || !int.TryParse(pipeiJieguo.Groups[1].Value, out var fuyongGongneng)) continue;

                            var jian = $"{yinjiaoMingcheng}|{xinhaoMingcheng}";
                            jieguo.TryAdd(jian, fuyongGongneng);
                        }
                    }
                }
            }
        }
        catch (Exception yichang) when (yichang is IOException or UnauthorizedAccessException or XmlException or InvalidDataException)
        {
            return jieguo;
        }

        return jieguo;
    }

    private static int? jxfy(string pinName, string signalName, Dictionary<string, int?> gpioAf)
    {
        if (gpioAf.Count == 0) return null;

        var guifanhuaYinjiao = gfhyj(pinName);
        if (guifanhuaYinjiao is not null && gpioAf.TryGetValue($"{guifanhuaYinjiao}|{signalName}", out var fuyongGongneng))
            return fuyongGongneng;

        if (gpioAf.TryGetValue($"{pinName}|{signalName}", out fuyongGongneng))
            return fuyongGongneng;

        return null;
    }

    private static string? gfhyj(string pinName)
    {
        if (string.IsNullOrWhiteSpace(pinName)) return null;
        var yicaijianWenben = pinName.Trim();
        if (CanonicalPinRegex.IsMatch(yicaijianWenben)) return yicaijianWenben;

        var dash = yicaijianWenben.IndexOf('-');
        if (dash > 0)
        {
            var qianzhui = yicaijianWenben[..dash];
            if (CanonicalPinRegex.IsMatch(qianzhui)) return qianzhui;
        }

        return null;
    }

    private Stm32OfficialIpProfile jzpzzlhx(Stm32OfficialIp ip)
    {
        var moshijiheLujing = czwsmswj(ip);
        if (moshijiheLujing is null)
        {
            return new Stm32OfficialIpProfile(
                ip,
                Array.Empty<Stm32OfficialMode>(),
                Array.Empty<Stm32OfficialParameter>(),
                Array.Empty<string>(),
                "",
                $"No mode file found for IP '{ip.Name}' version '{ip.Version}'.");
        }

        try
        {
            var wendang = jzxml(moshijiheLujing);
            var gen = wendang.Root ?? throw new InvalidDataException("Mode file has no root element.");

            var moshiJi = new List<Stm32OfficialMode>();
            foreach (var moshiYuansu in gen.Descendants().Where(e => NameIs(e, "RefMode")))
            {
                var name = Attr(moshiYuansu, "Name");
                var baseMode = Attr(moshiYuansu, "BaseMode");
                var halMoshi = Attr(moshiYuansu, "HalMode");
                var isAbstract = jxbe(Attr(moshiYuansu, "Abstract"));

                var canshuJi = new List<string>();
                var xinhaoJi = new List<string>();
                var conditions = new List<string>();

                foreach (var child in moshiYuansu.Elements())
                {
                    if (NameIs(child, "Parameter"))
                    {
                        var p = Attr(child, "Name");
                        if (!string.IsNullOrWhiteSpace(p)) canshuJi.Add(p);
                    }
                    else if (NameIs(child, "Signal"))
                    {
                        var s = Attr(child, "Name");
                        if (!string.IsNullOrWhiteSpace(s)) xinhaoJi.Add(s);
                    }
                    else if (NameIs(child, "Condition"))
                    {
                        var c = dqtj(child);
                        if (!string.IsNullOrWhiteSpace(c)) conditions.Add(c);
                    }
                }

                moshiJi.Add(new Stm32OfficialMode(name, baseMode, halMoshi, isAbstract, canshuJi, xinhaoJi, conditions));
            }

            var canshujiheLiebiao = new List<Stm32OfficialParameter>();
            foreach (var paramElement in gen.Descendants().Where(e => NameIs(e, "RefParameter")))
            {
                var name = Attr(paramElement, "Name");
                var biaoqian = Attr(paramElement, "Comment");
                var leixing = Attr(paramElement, "Type");
                var morenZhi = Attr(paramElement, "DefaultValue");
                var zuixiaoZhi = Attr(paramElement, "Min");
                var zuidaZhi = Attr(paramElement, "Max");
                var danwei = Attr(paramElement, "Unit");
                var group = Attr(paramElement, "Group");
                var visibleAttr = Attr(paramElement, "Visible");
                var visible = string.IsNullOrWhiteSpace(visibleAttr) || jxbe(visibleAttr);

                var xuanzeXiangJi = new List<Stm32OfficialChoice>();
                var conditions = new List<string>();

                foreach (var child in paramElement.Elements())
                {
                    if (NameIs(child, "PossibleValue"))
                    {
                        var zhi = Attr(child, "Value");
                        if (string.IsNullOrWhiteSpace(zhi)) zhi = child.Value.Trim();
                        var xuanzexiangBiaoqian = Attr(child, "Comment");
                        var condition = ReadPossibleValueCondition(child);
                        xuanzeXiangJi.Add(new Stm32OfficialChoice(zhi, xuanzexiangBiaoqian, condition));
                    }
                    else if (NameIs(child, "Condition"))
                    {
                        var c = dqtj(child);
                        if (!string.IsNullOrWhiteSpace(c)) conditions.Add(c);
                    }
                }

                canshujiheLiebiao.Add(new Stm32OfficialParameter(
                    name, biaoqian, leixing, morenZhi, zuixiaoZhi, zuidaZhi, danwei, group, visible, xuanzeXiangJi, conditions, Attr(paramElement, "Display"), paramElement.Elements().FirstOrDefault(e => NameIs(e, "Description"))?.Value.Trim() ?? ""));
            }

            var xinhaoMingchengjihe = new List<string>();
            foreach (var xinhaoYuansu in gen.Descendants().Where(e => NameIs(e, "RefSignal")))
            {
                var s = Attr(xinhaoYuansu, "Name");
                if (!string.IsNullOrWhiteSpace(s)) xinhaoMingchengjihe.Add(s);
            }

            // The selectable RCC oscillator modes are leaves of the official ModeLogicOperator tree.
            // They are not necessarily represented by a RefMode (e.g. F103 HSE crystal).
            var selectableModes = gen.Descendants().Where(e => NameIs(e, "Mode") && !e.Descendants().Any(c => NameIs(c, "Mode")))
                .Select(e => Attr(e, "Name")).Where(n => !string.IsNullOrWhiteSpace(n))
                .Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
            // Retain the official hierarchy and user-facing names. Independent OR groups
            // must not be flattened into one mutually-exclusive editor (RCC HSE/LSE/MCO,
            // SYS Debug/Timebase, DEBUG and other system peripherals).
            var moshiFenzujihe=new List<Stm32OfficialModeGroup>();
            foreach(var shu in gen.Descendants().Where(e=>NameIs(e,"ModeLogicOperator")&&!e.Ancestors().Any(a=>NameIs(a,"ModeLogicOperator"))))
            foreach(var group in shu.Elements().Where(e=>NameIs(e,"Mode")))
            {
                var fenzuMingcheng=Attr(group,"Name");
                if(string.IsNullOrWhiteSpace(fenzuMingcheng))continue;
                var fenzuBiaoqian=Attr(group,"UserName");
                var op=group.Elements().FirstOrDefault(e=>NameIs(e,"ModeLogicOperator"));
                var leaves=group.Descendants().Where(e=>NameIs(e,"Mode")&&!e.Descendants().Any(c=>NameIs(c,"Mode"))).ToArray();
                if(leaves.Length==0)leaves=[group];
                var xuanxiang=leaves.Where(e=>!string.IsNullOrWhiteSpace(Attr(e,"Name")))
                    .GroupBy(e=>Attr(e,"Name"),StringComparer.OrdinalIgnoreCase).Select(g=>
                    {
                        var shuomingWenzi=g.Select(e=>Attr(e,"UserName")).FirstOrDefault(v=>!string.IsNullOrWhiteSpace(v))??g.Key;
                        // Duplicate official choices may be die/context-specific alternatives;
                        // keep all remove conditions, and only later hide a choice if all are known removed.
                        var removes=g.Select(e=>string.Join("|",e.AncestorsAndSelf().TakeWhile(a=>!ReferenceEquals(a,shu)).Select(a=>Attr(a,"RemoveCondition")).Where(c=>!string.IsNullOrWhiteSpace(c)).Select(c=>"("+c+")"))).Distinct(StringComparer.Ordinal).ToArray();
                        var zhenduanXinxi=g.SelectMany(e=>e.Elements().Where(c=>NameIs(c,"Condition")).Select(c=>Attr(c,"Diagnostic")))
                            .Where(x=>!string.IsNullOrWhiteSpace(x)).Distinct(StringComparer.Ordinal).ToArray();
                        return new Stm32OfficialModeOption(g.Key,shuomingWenzi.Trim(),removes,zhenduanXinxi);
                    }).ToArray();
                if(xuanxiang.Length>0)
                    moshiFenzujihe.Add(new(fenzuMingcheng,(string.IsNullOrWhiteSpace(fenzuBiaoqian)?fenzuMingcheng:fenzuBiaoqian).Trim(),
                        op is null||Attr(op,"Name").Equals("XOR",StringComparison.OrdinalIgnoreCase),
                        !jxbe(Attr(group,"RemoveDisable")),xuanxiang));
            }
            return new Stm32OfficialIpProfile(ip, moshiJi, canshujiheLiebiao, xinhaoMingchengjihe, moshijiheLujing, null, selectableModes, moshiFenzujihe);
        }
        catch (Exception yichang) when (yichang is IOException or UnauthorizedAccessException or XmlException or InvalidDataException)
        {
            return new Stm32OfficialIpProfile(
                ip,
                Array.Empty<Stm32OfficialMode>(),
                Array.Empty<Stm32OfficialParameter>(),
                Array.Empty<string>(),
                moshijiheLujing,
                $"Failed to read mode file: {yichang.Message}");
        }
    }

    private IReadOnlyDictionary<string, string> gjwsmssy()
    {
        var suoyin = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        try
        {
            if (!Directory.Exists(_ipDir)) return suoyin;
            foreach (var wenjian in Directory.EnumerateFiles(_ipDir, "*_Modes.xml"))
            {
                var wenjianMing = Path.GetFileName(wenjian);
                if (!wenjianMing.EndsWith("_Modes.xml", StringComparison.OrdinalIgnoreCase)) continue;
                var stem = wenjianMing[..^"_Modes.xml".Length];
                var dash = stem.LastIndexOf('-');
                if (dash <= 0) continue;
                var ipMingcheng = stem[..dash];
                var banben = stem[(dash + 1)..];
                var jian = $"{ipMingcheng}|{banben}";
                suoyin.TryAdd(jian, wenjian);
            }
        }
        catch (Exception yichang) when (yichang is IOException or UnauthorizedAccessException)
        {
            return suoyin;
        }

        return suoyin;
    }

    private string? czwsmswj(Stm32OfficialIp ip)
    {
        if (string.IsNullOrWhiteSpace(ip.Name)) return null;

        var mingchengYejiedian = aqyjd(ip.Name);
        var banbenYejiedian = aqyjd(ip.Version);
        if (mingchengYejiedian is null) return null;

        if (banbenYejiedian is not null)
        {
            var jingquePipei = Path.Combine(_ipDir, $"{mingchengYejiedian}-{banbenYejiedian}_Modes.xml");
            if (File.Exists(jingquePipei)) return jingquePipei;
        }

        var suoyin = _ipMoshiSuoyin.Value;
        if (banbenYejiedian is not null && suoyin.TryGetValue($"{ip.Name}|{ip.Version}", out var indexed))
            return indexed;

        foreach (var kv in suoyin)
        {
            var sep = kv.Key.IndexOf('|');
            if (sep <= 0) continue;
            var wenjianIpMingcheng = kv.Key[..sep];
            if (!string.Equals(wenjianIpMingcheng, ip.Name, StringComparison.OrdinalIgnoreCase)) continue;
            if (!string.IsNullOrWhiteSpace(ip.Version) && !string.Equals(kv.Key[(sep + 1)..], ip.Version, StringComparison.OrdinalIgnoreCase)) continue;
            return kv.Value;
        }

        return null;
    }

    private IReadOnlyDictionary<string, string> IndexClockImages()
    {
        var jieguo = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var mulu = Path.Combine(_clockDir, "images");
        if (!Directory.Exists(mulu)) return jieguo;
        foreach (var wenjian in Directory.EnumerateFiles(mulu).OrderBy(p => p, StringComparer.Ordinal))
        {
            var ext = Path.GetExtension(wenjian).ToLowerInvariant();
            if (ext is not (".png" or ".jpg" or ".jpeg")) continue;
            jieguo.TryAdd(Path.GetFileName(wenjian), wenjian);
            var stem = Path.GetFileNameWithoutExtension(wenjian);
            if (ext == ".png") jieguo[stem] = wenjian; else jieguo.TryAdd(stem, wenjian);
        }
        return jieguo;
    }

    private string? ClockImage(string name)
    {
        var yejiedian = aqyjd(name);
        return yejiedian is not null && _clockImages.Value.TryGetValue(yejiedian, out var image) ? image : null;
    }

    private Stm32OfficialClockGraph jzszhx(string clockTree)
    {
        if (string.IsNullOrWhiteSpace(clockTree))
        {
            return new Stm32OfficialClockGraph("", Array.Empty<Stm32OfficialClockNode>(), "", "Device has no ClockTree attribute.");
        }

        var yejiedian = aqyjd(clockTree);
        if (yejiedian is null)
        {
            return new Stm32OfficialClockGraph(clockTree, Array.Empty<Stm32OfficialClockNode>(), "", "Invalid clock tree name.");
        }

        var lujing = Path.Combine(_clockDir, yejiedian + ".xml");
        if (!File.Exists(lujing))
        {
            return new Stm32OfficialClockGraph(clockTree, Array.Empty<Stm32OfficialClockNode>(), lujing, $"Clock tree file '{yejiedian}.xml' was not found.");
        }

        try
        {
            var wendang = jzxml(lujing);
            var gen = wendang.Root ?? throw new InvalidDataException("Clock tree file has no root element.");
            var trees = gen.DescendantsAndSelf().Where(e => NameIs(e, "Tree")).ToList();
            if (trees.Count == 0) trees.Add(gen);

            var mingcheng = Attr(trees[0], "Id");
            if (string.IsNullOrWhiteSpace(mingcheng)) mingcheng = clockTree;

            // Keep every conditional variant here. The same file is shared by
            // several device variants (for example single- and dual-core H7 or
            // package-specific F1 parts), so the per-device filter happens in
            // LoadClock(device).
            var yuanshiJiedianjihe = new List<Stm32OfficialClockNode>();
            var yuanshiSuoyin = new Dictionary<string,int>(StringComparer.OrdinalIgnoreCase);
            foreach (var shu in trees)
            {
                foreach (var yuansu in shu.Descendants().Where(e => NameIs(e, "Element")))
                {
                    var biaoshi = Attr(yuansu, "id");
                    if (string.IsNullOrWhiteSpace(biaoshi)) continue;
                    var leibie = Attr(yuansu, "type");
                    var canshu = Attr(yuansu, "refParameter");
                    var enable = Attr(yuansu, "refEnable");
                    var condition = ConditionText(yuansu);
                    int.TryParse(Attr(yuansu, "x"), NumberStyles.Integer, CultureInfo.InvariantCulture, out var x);
                    int.TryParse(Attr(yuansu, "y"), NumberStyles.Integer, CultureInfo.InvariantCulture, out var y);
                    var houxuanXiang = new Stm32OfficialClockNode(biaoshi, leibie, canshu, enable, [], [], x, y, jxbe(Attr(yuansu, "isKey")), Attr(yuansu, "orientation"), condition, Attr(yuansu, "refLock"), jxbe(Attr(yuansu, "isTZRes")), Attr(yuansu, "refSecure"));

                    var shuruJi = new List<Stm32OfficialClockInput>();
                    var outputs = new List<string>();
                    var connections = new List<Stm32OfficialClockOutput>();
                    foreach (var ziji in yuansu.Elements())
                    {
                        if (NameIs(ziji, "Input"))
                            shuruJi.Add(new Stm32OfficialClockInput(Attr(ziji, "signalId"), Attr(ziji, "from"), Attr(ziji, "refValue")));
                        else if (NameIs(ziji, "Output"))
                        {
                            var to = Attr(ziji, "to");
                            if (!string.IsNullOrWhiteSpace(to))
                            {
                                outputs.Add(to);
                                connections.Add(new Stm32OfficialClockOutput(Attr(ziji, "signalId"), to));
                            }
                        }
                    }
                    houxuanXiang = houxuanXiang with { Inputs = shuruJi, Outputs = outputs, OutputConnections = connections };

                    // Nested <Tree> blocks repeat the same element at the same
                    // position; merge only exact duplicates, never conditional variants.
                    var jian = $"{biaoshi}|{x}|{y}|{condition}";
                    if (yuanshiSuoyin.TryGetValue(jian, out var suoyin))
                    {
                        var yiyouXiang = yuanshiJiedianjihe[suoyin];
                        yuanshiJiedianjihe[suoyin] = yiyouXiang with
                        {
                            Kind = string.IsNullOrWhiteSpace(yiyouXiang.Kind) ? leibie : yiyouXiang.Kind,
                            Parameter = string.IsNullOrWhiteSpace(yiyouXiang.Parameter) ? canshu : yiyouXiang.Parameter,
                            Enable = string.IsNullOrWhiteSpace(yiyouXiang.Enable) ? enable : yiyouXiang.Enable,
                            LockParameter = MergeClockLocks(yiyouXiang.LockParameter, houxuanXiang.LockParameter),
                            IsTrustZoneResource = yiyouXiang.IsTrustZoneResource || houxuanXiang.IsTrustZoneResource,
                            SecureParameter = MergeClockLocks(yiyouXiang.SecureParameter, houxuanXiang.SecureParameter),
                            OutputConnections = (yiyouXiang.OutputConnections ?? []).Concat(connections).Distinct().ToArray(),
                            Inputs = yiyouXiang.Inputs.Concat(shuruJi).GroupBy(i => (i.Signal, i.From, i.RefValue)).Select(g => g.First()).ToArray(),
                            Outputs = yiyouXiang.Outputs.Concat(outputs).Distinct(StringComparer.Ordinal).ToArray()
                        };
                    }
                    else
                    {
                        yuanshiSuoyin[jian] = yuanshiJiedianjihe.Count;
                        yuanshiJiedianjihe.Add(houxuanXiang);
                    }
                }
            }

            var biaoqianJi = new List<Stm32OfficialClockLabel>();
            foreach (var biaoqian in gen.Descendants().Where(e => NameIs(e, "Label")))
            {
                int.TryParse(Attr(biaoqian, "posX"), NumberStyles.Integer, CultureInfo.InvariantCulture, out var lx);
                int.TryParse(Attr(biaoqian, "posY"), NumberStyles.Integer, CultureInfo.InvariantCulture, out var ly);
                biaoqianJi.Add(new Stm32OfficialClockLabel(Attr(biaoqian, "id"), Attr(biaoqian, "type"), Attr(biaoqian, "text"), lx, ly, Attr(biaoqian, "refEnable"), ConditionText(biaoqian)));
            }
            var anniuJi = gen.Descendants().Where(e => NameIs(e, "BButton"))
                .Select(button => new Stm32OfficialClockButton(
                    Attr(button, "id"), Attr(button, "text"), Attr(button, "refParameter"),
                    int.TryParse(Attr(button, "x"), NumberStyles.Integer, CultureInfo.InvariantCulture, out var bx) ? bx : 0,
                    int.TryParse(Attr(button, "y"), NumberStyles.Integer, CultureInfo.InvariantCulture, out var by) ? by : 0,
                    ConditionText(button)))
                .ToArray();
            var imageStem = Path.GetFileNameWithoutExtension(lujing);
            var backgroundPath = ClockImage(imageStem);
            var backgrounds = gen.Descendants().Where(e => NameIs(e, "Background"))
                .Select(bg => new Stm32OfficialClockBackground(
                    Attr(bg, "name"), Attr(bg, "imageName"),
                    int.TryParse(Attr(bg, "x"), NumberStyles.Integer, CultureInfo.InvariantCulture, out var bgx) ? bgx : 0,
                    int.TryParse(Attr(bg, "y"), NumberStyles.Integer, CultureInfo.InvariantCulture, out var bgy) ? bgy : 0,
                    ConditionText(bg), ClockImage(Attr(bg, "imageName"))))
                .ToArray();
            return new Stm32OfficialClockGraph(mingcheng, yuanshiJiedianjihe.ToArray(), lujing, null, biaoqianJi, anniuJi, backgroundPath, backgrounds);
        }
        catch (Exception yichang) when (yichang is IOException or UnauthorizedAccessException or XmlException or InvalidDataException)
        {
            return new Stm32OfficialClockGraph(clockTree, Array.Empty<Stm32OfficialClockNode>(), lujing, $"Failed to read clock tree: {yichang.Message}");
        }
    }

    private static XDocument jzxml(string path)
    {
        var shezhi = new XmlReaderSettings
        {
            DtdProcessing = DtdProcessing.Prohibit,
            XmlResolver = null,
            IgnoreComments = true,
            IgnoreProcessingInstructions = true
        };

        using var shujuliu = File.OpenRead(path);
        using var duquqi = XmlReader.Create(shujuliu, shezhi);
        return XDocument.Load(duquqi, LoadOptions.None);
    }

    private static string? aqyjd(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return null;
        var yicaijianWenben = value.Trim();
        if (yicaijianWenben.Contains('/') || yicaijianWenben.Contains('\\') || yicaijianWenben.Contains(':')) return null;
        if (yicaijianWenben is "." or "..") return null;
        if (yicaijianWenben.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0) return null;
        if (yicaijianWenben.Contains("..", StringComparison.Ordinal)) return null;
        return yicaijianWenben;
    }

    private static bool NameIs(XElement element, string localName) =>
        string.Equals(element.Name.LocalName, localName, StringComparison.OrdinalIgnoreCase);

    private static string Attr(XElement element, string name)
    {
        foreach (var attribute in element.Attributes())
        {
            if (attribute.IsNamespaceDeclaration) continue;
            if (string.Equals(attribute.Name.LocalName, name, StringComparison.OrdinalIgnoreCase))
                return attribute.Value.Trim();
        }
        return "";
    }

    private static bool jxbe(string value) =>
        string.Equals(value, "true", StringComparison.OrdinalIgnoreCase) || value == "1";

    private static string ConditionText(XElement element)
    {
        var condition = element.Elements().FirstOrDefault(e => NameIs(e, "Condition"));
        return condition is null ? "" : dqtj(condition);
    }

    private static string dqtj(XElement element)
    {
        var expression = Attr(element, "Expression");
        if (!string.IsNullOrWhiteSpace(expression)) return expression;
        return element.Value.Trim();
    }

    private static string ReadPossibleValueCondition(XElement possibleValue)
    {
        foreach (var ziji in possibleValue.Elements())
        {
            if (NameIs(ziji, "Condition"))
            {
                var c = dqtj(ziji);
                if (!string.IsNullOrWhiteSpace(c)) return c;
            }
        }

        var expression = Attr(possibleValue, "Condition");
        if (!string.IsNullOrWhiteSpace(expression)) return expression;

        return "";
    }
}
