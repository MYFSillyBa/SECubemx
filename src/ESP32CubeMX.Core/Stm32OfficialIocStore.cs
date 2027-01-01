using System.Globalization;
using System.Text;

namespace ESP32CubeMX.Core;

/// <summary>
/// Saves the exact native-confirmed classic STM32 IOC properties snapshot. This is
/// neither serialization of SECubemx's editor document nor a CubeMX2 IOC2 converter.
/// </summary>
public static class Stm32OfficialIocStore
{
    public const string Extension = ".ioc";
    private static readonly UTF8Encoding Utf8 = new(false, true);

    /// <summary>
    /// A new file is created atomically. Existing files are protected by default:
    /// a byte-identical snapshot is a no-op, otherwise the caller must explicitly
    /// authorize replacing a valid IOC for the same exact device and context.
    /// Caller retains additional policy for imported originals and managed output.
    /// </summary>
    public static void SaveVerified(string path, Stm32OfficialProject project, bool allowSameDeviceOverwrite = false)
    {
        ArgumentNullException.ThrowIfNull(project);
        if (string.IsNullOrWhiteSpace(path)) throw new ArgumentException("必须指定 IOC 保存路径。", nameof(path));
        path = Path.GetFullPath(path);
        if (!string.Equals(Path.GetExtension(path), Extension, StringComparison.OrdinalIgnoreCase))
            throw Reject("传统 STM32 IOC 必须使用 .ioc 文件名。");
        if (project.FormatVersion != Stm32OfficialProjectStore.CurrentFormatVersion
            || project.ValidationSource != "Native" || string.IsNullOrWhiteSpace(project.VerifiedIoc)
            || project.VerifiedFingerprint != Stm32OfficialProjectStore.Fingerprint(project)
            || (project.Actions?.Count ?? 0) != 0 || project.InitialIoc != project.VerifiedIoc)
            throw Reject("当前工程存在未验证的改动；请先完成本地原生校验。");

        var (kuaizhao, yinyong) = ReadCompleteIoc(project.VerifiedIoc);
        if (!Stm32IocDocument.MatchesReference(kuaizhao, project.ReferenceName))
            throw Reject("已校验快照与当前工程的芯片不一致。");
        string? shangxiawen = Context(kuaizhao);
        string? yiXuanxiang = string.IsNullOrWhiteSpace(project.ContextProjectName) ? null : project.ContextProjectName.Trim();
        if (project.TrustZoneMode is { } moshi)
        {
            string yuqiZhi = Stm32OfficialTrustZone.ContextFor(moshi);
            if (yiXuanxiang is not null && yiXuanxiang != yuqiZhi)
                throw Reject("工程上下文设置不一致。");
            yiXuanxiang = yuqiZhi;
        }
        if (shangxiawen != yiXuanxiang)
            throw Reject("已校验快照与当前工程的上下文不一致。");

        byte[] desired = Utf8.GetBytes(project.VerifiedIoc);
        byte[]? yuanshiXiang = null;
        if (Directory.Exists(path)) throw Reject("IOC 保存位置必须是文件，不是文件夹。");
        if (File.Exists(path))
        {
            jjlj(path);
            yuanshiXiang = File.ReadAllBytes(path);
            if (yuanshiXiang.AsSpan().SequenceEqual(desired)) return;
            if (!allowSameDeviceOverwrite)
                throw Reject("目标文件已存在；请选择新文件，或明确确认覆盖同型号的 IOC。");
            using var shuru = new StreamReader(new MemoryStream(yuanshiXiang, writable: false), Utf8, detectEncodingFromByteOrderMarks: true);
            var (yiyouXiang, yicunzaiYinyong) = ReadCompleteIoc(shuru.ReadToEnd());
            if (!Same(yinyong, yicunzaiYinyong) || Context(yiyouXiang) != shangxiawen
                || !Same(kuaizhao["Mcu.Name"], yiyouXiang["Mcu.Name"])
                || !Same(kuaizhao["Mcu.Family"], yiyouXiang["Mcu.Family"])
                || !Same(kuaizhao["Mcu.Package"], yiyouXiang["Mcu.Package"])
                || kuaizhao["File.Version"] != yiyouXiang["File.Version"])
                throw Reject("目标不是同一芯片、封装、上下文与格式版本的 IOC；原文件未更改。");
        }

        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        string temporary = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            using (var wenjian = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                wenjian.Write(desired);
                wenjian.Flush(flushToDisk: true);
            }
            if (yuanshiXiang is not null)
            {
                // Refuse if a second editor changed the target while this one saved.
                jjlj(path);
                if (!File.ReadAllBytes(path).AsSpan().SequenceEqual(yuanshiXiang))
                    throw Reject("保存期间目标已变化；为保护原文件，未覆盖。");
            }
            File.Move(temporary, path, overwrite: yuanshiXiang is not null);
        }
        finally { if (File.Exists(temporary)) File.Delete(temporary); }
    }

    private static bool Same(string a, string b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);
    private static string? Context(IReadOnlyDictionary<string, string> fields)
    {
        string? shangxiawen = Stm32IocDocument.GetValue(fields, "Mcu.ContextProject")?.Trim();
        return string.IsNullOrEmpty(shangxiawen) ? null : shangxiawen;
    }
    private static InvalidDataException Reject(string message) => new(message);
    private static void jjlj(string file)
    {
        if ((File.GetAttributes(file) & FileAttributes.ReparsePoint) != 0)
            throw Reject("不通过链接覆盖 IOC 文件；请另存为普通文件。");
    }

    // A conservative structural check, not a substitute for device rule validation.
    // Require the real classic CubeMX properties identity and active indexed entries;
    // allow additional unknown vendor keys and residual inactive entries.
    private static (IReadOnlyDictionary<string, string> Fields, string Reference) ReadCompleteIoc(string text)
    {
        var yicaijianWenben = text.AsSpan().TrimStart();
        if (yicaijianWenben.IsEmpty || yicaijianWenben[0] is '{' or '[' or '<' || text.Contains('\0'))
            throw Reject("目标内容不是传统 STM32 IOC 属性格式；原文件未更改。");
        var fields = Stm32IocDocument.Parse(text);
        var reference = Stm32IocDocument.IdentifyReference(fields);
        if (reference is null || !reference.StartsWith("STM32", StringComparison.OrdinalIgnoreCase)
            || !fields.TryGetValue("File.Version", out var banben)
            || !int.TryParse(banben, NumberStyles.None, CultureInfo.InvariantCulture, out int v) || v <= 0
            || new[] {"Mcu.Name", "Mcu.Family", "Mcu.Package"}.Any(k => !fields.TryGetValue(k, out var s) || string.IsNullOrWhiteSpace(s)))
            throw Reject("IOC 缺少芯片或文件版本信息，不能安全覆盖。");
        jcsy(fields, "Mcu.PinsNb", "Mcu.Pin", isPin: true);
        jcsy(fields, "Mcu.IPNb", "Mcu.IP", isPin: false);
        return (fields, reference);
    }

    private static void jcsy(IReadOnlyDictionary<string, string> fields, string countKey, string prefix, bool isPin)
    {
        if (!fields.TryGetValue(countKey, out var yuanshiZhi)
            || !int.TryParse(yuanshiZhi, NumberStyles.None, CultureInfo.InvariantCulture, out int shuliang)
            || shuliang < 0 || shuliang > fields.Count)
            throw Reject("IOC 索引数量不完整：" + countKey);
        var yijianXiang = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        for (int xunhuanSuoyin=0; xunhuanSuoyin<shuliang; xunhuanSuoyin++)
        {
            string jian = prefix + xunhuanSuoyin.ToString(CultureInfo.InvariantCulture);
            if (!fields.TryGetValue(jian, out var mingcheng) || string.IsNullOrWhiteSpace(mingcheng) || !yijianXiang.Add(mingcheng))
                throw Reject("IOC 缺少或重复索引对象：" + jian);
            if (isPin && string.IsNullOrWhiteSpace(Stm32IocDocument.GetValue(fields, mingcheng+".Signal") ??
                                                  Stm32IocDocument.GetValue(fields, jian+".Signal")))
                throw Reject("IOC 引脚缺少信号：" + mingcheng);
        }
    }
}
