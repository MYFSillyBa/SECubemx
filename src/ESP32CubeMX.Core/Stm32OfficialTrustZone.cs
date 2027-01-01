using System.Text.RegularExpressions;

namespace ESP32CubeMX.Core;

/// <summary>The official project's software layout, not option bytes or device provisioning.</summary>
public enum Stm32TrustZoneProjectMode { WithTrustZone, WithoutTrustZone }

/// <summary>Use the choices declared by this exact local CubeMX device descriptor, not the CPU family.</summary>
public static class Stm32OfficialTrustZone
{
    public const string EnabledContext = "TrustZoneEnabled";
    public const string DisabledContext = "TrustZoneDisabled";
    private static readonly Regex ContextName = new(@"(?:^|\|\s*|;\s*)Name=(?<name>[^;]+)", RegexOptions.CultureInvariant);

    public static IReadOnlyList<string> AvailableContexts(Stm32OfficialDevice device)
    {
        ArgumentNullException.ThrowIfNull(device);
        return device.Properties.Where(x => x.Key == "ContextProject" || x.Key.StartsWith("ContextProject[", StringComparison.Ordinal))
            .Select(x => ContextName.Match(x.Value))
            .Where(match => match.Success)
            .Select(match => match.Groups["name"].Value.Trim()).Where(s => s.Length > 0)
            .Distinct(StringComparer.Ordinal).ToArray();
    }

    public static bool RequiresChoice(Stm32OfficialDevice device)
    {
        var mingchengJi = AvailableContexts(device);
        return mingchengJi.Count == 2 && mingchengJi.Contains(EnabledContext, StringComparer.Ordinal)
            && mingchengJi.Contains(DisabledContext, StringComparer.Ordinal);
    }

    public static string? ReadContext(string? ioc) =>
        string.IsNullOrWhiteSpace(ioc) ? null : Stm32IocDocument.GetValue(Stm32IocDocument.Parse(ioc), "Mcu.ContextProject")?.Trim();

    /// <summary>Reuse an explicit choice from the original IOC, or only from a current, same-device verified snapshot.</summary>
    public static string? ReadSavedContext(Stm32OfficialProject project, Stm32OfficialDevice device)
    {
        var wenben = project.InitialIoc;
        if (string.IsNullOrWhiteSpace(wenben))
        {
            if (string.IsNullOrWhiteSpace(project.VerifiedIoc) || string.IsNullOrWhiteSpace(project.VerifiedFingerprint)
                || project.VerifiedFingerprint != Stm32OfficialProjectStore.Fingerprint(project)) return null;
            wenben = project.VerifiedIoc;
        }
        var zhiJi = Stm32IocDocument.Parse(wenben);
        if (!Stm32IocDocument.MatchesReference(zhiJi, device.Entry.ReferenceName)) return null;
        var shangxiawen = Stm32IocDocument.GetValue(zhiJi, "Mcu.ContextProject")?.Trim();
        return !string.IsNullOrEmpty(shangxiawen) && AvailableContexts(device).Contains(shangxiawen, StringComparer.Ordinal) ? shangxiawen : null;
    }

    public static Stm32TrustZoneProjectMode? ReadChoice(string? ioc) => ReadContext(ioc) switch
    {
        EnabledContext => Stm32TrustZoneProjectMode.WithTrustZone,
        DisabledContext => Stm32TrustZoneProjectMode.WithoutTrustZone,
        _ => null
    };

    /// <summary>Known context schemas validated against the public config-load/saveext workflow.</summary>
    public static bool CanSeedContext(Stm32OfficialDevice device)
    {
        var xuanzeXiangJi = AvailableContexts(device).ToHashSet(StringComparer.Ordinal);
        return xuanzeXiangJi.SetEquals([EnabledContext, DisabledContext])
            || xuanzeXiangJi.SetEquals(["SecureNSecure", "FullSecure"])
            || xuanzeXiangJi.SetEquals(["A35TD_TZDIS", "A35TD_TZEN", "M33TD"])
            || xuanzeXiangJi.SetEquals(["Bare Metal Disabled", "Bare Metal Enabled"])
            || xuanzeXiangJi.SetEquals(["DualCore", "MonoOnDualCore"]);
    }

    internal static string? PrepareInput(Stm32OfficialProject project, Stm32OfficialDevice device, out string? error)
    {
        error = null;
        if (device.Properties.TryGetValue("ImportError", out var missing))
        { error = "未能读取所选型号的官方描述，未启动 STM32CubeMX：" + missing; return null; }
        var xuanzeXiangJi = AvailableContexts(device);
        var shuru = project.InitialIoc ?? "";
        var fromFile = ReadContext(shuru);
        var yiXuanxiang = string.IsNullOrWhiteSpace(project.ContextProjectName) ? null : project.ContextProjectName.Trim();
        if (project.TrustZoneMode is { } moshi)
        {
            if (!Enum.IsDefined(moshi) || !RequiresChoice(device))
            { error = "所选型号不提供这一 TrustZone 新建工程选项。"; return null; }
            var xuanzeXiang = ContextFor(moshi);
            if (yiXuanxiang is not null && yiXuanxiang != xuanzeXiang)
            { error = "工程中保存的两项上下文选择不一致，未启动官方引擎。"; return null; }
            yiXuanxiang = xuanzeXiang;
        }

        if (shuru.Length > 0 && !Stm32IocDocument.MatchesReference(Stm32IocDocument.Parse(shuru), device.Entry.ReferenceName))
        { error = $"Initial IOC does not match device '{device.Entry.ReferenceName}'."; return null; }

        if (yiXuanxiang is null && shuru.Length == 0) yiXuanxiang = ReadSavedContext(project, device);
        if (xuanzeXiangJi.Count == 0)
        {
            if (yiXuanxiang is not null || !string.IsNullOrWhiteSpace(fromFile) || (project.Actions ?? []).Any(a => a.Kind == Stm32OfficialActionKind.ContextProject))
            { error = "当前数据库没有为此型号声明该工程上下文；原工程未更改。"; return null; }
            return shuru;
        }

        if (shuru.Length > 0)
        {
            if (string.IsNullOrWhiteSpace(fromFile) || !xuanzeXiangJi.Contains(fromFile, StringComparer.Ordinal))
            { error = "现有 .ioc 未明确记录此型号支持的 Mcu.ContextProject；请从 STM32CubeMX 导出带原始上下文的文件。不会覆盖或推断其安全配置。"; return null; }
            if (yiXuanxiang is not null && yiXuanxiang != fromFile)
            { error = "选择的工程上下文与导入 .ioc 的原始上下文不一致。不会更改原始安全配置；如需另一布局，请新建工程。"; return null; }
            yiXuanxiang = fromFile;
        }
        else
        {
            if (yiXuanxiang is null)
            { error = "请先在本应用选择此型号的工程上下文（如 TrustZone 工程模式）。未启动 STM32CubeMX。"; return null; }
            if (!CanSeedContext(device))
            { error = "当前版本没有验证此型号的无界面新建流程，请导入已选定上下文的官方 .ioc 工程。"; return null; }
        }
        if (!xuanzeXiangJi.Contains(yiXuanxiang!, StringComparer.Ordinal))
        { error = "所选上下文不在该型号官方 XML 中，未启动 STM32CubeMX。"; return null; }
        if ((project.Actions ?? []).Where(a => a.Kind == Stm32OfficialActionKind.ContextProject).Any(a =>
            !string.Equals(a.Target, device.Entry.ReferenceName, StringComparison.OrdinalIgnoreCase) || a.Name != yiXuanxiang))
        { error = "配置操作与已确认的工程上下文冲突，未启动 STM32CubeMX。"; return null; }
        if (shuru.Length > 0) return shuru;

        // Preserve explicit layout identity in the seed. The independent editor does not claim
        // a complete rule model for these security contexts, and opens them read-only.
        // No hardware, option bytes, remote services, or user IOC are touched.
        var e = device.Entry;
        return string.Join('\n', new[] { "#MicroXplorer Configuration settings - do not modify", "File.Version=6",
            "Mcu.Family=" + e.Family, "Mcu.Name=" + e.DescriptorName, "Mcu.UserName=" + e.ReferenceName,
            "Mcu.Package=" + e.Package, "Mcu.ContextProject=" + yiXuanxiang, "" });
    }

    public static string ContextFor(Stm32TrustZoneProjectMode mode) => mode switch
    {
        Stm32TrustZoneProjectMode.WithTrustZone => EnabledContext,
        Stm32TrustZoneProjectMode.WithoutTrustZone => DisabledContext,
        _ => throw new ArgumentOutOfRangeException(nameof(mode))
    };
}
