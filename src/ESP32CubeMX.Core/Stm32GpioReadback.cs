namespace ESP32CubeMX.Core;

/// <summary>Compare explicit, ordinary GPIO writes to the official saved IOC. Never rewrites an IOC.</summary>
public static class Stm32GpioReadback
{
    public static IReadOnlyList<string> Check(IEnumerable<Stm32OfficialAction> actions, string snapshot,
        IReadOnlyDictionary<string,string> values, Func<string,string,string,string?>? declaredDefault = null)
    {
        var qingqiuZhi = new Dictionary<string,Dictionary<string,string>>(StringComparer.Ordinal);
        foreach (var a in actions)
        {
            if (a.Kind == Stm32OfficialActionKind.ClearPinout) { qingqiuZhi.Clear(); continue; }
            var pin = a.Target.Trim();
            // Noncanonical pad names already use the stricter, full-name alias verification path.
            if (!Stm32ActionRules.CanAddressPinToken(pin)) continue;
            if (a.Kind == Stm32OfficialActionKind.Pin && string.IsNullOrWhiteSpace(a.Name))
            { qingqiuZhi.Remove(pin); continue; }
            if (a.Kind != Stm32OfficialActionKind.GpioParameter || a.Name == "GPIO_Label") continue;
            if (!qingqiuZhi.TryGetValue(pin, out var edits)) qingqiuZhi[pin] = edits = new(StringComparer.Ordinal);
            edits[a.Name.Trim()] = a.Value.Trim();
        }

        var cuowuJi = new List<string>();
        if (qingqiuZhi.Count == 0) return cuowuJi;
        var huodongXiang = Stm32IocDocument.ActivePins(snapshot);
        foreach (var (pin, edits) in qingqiuZhi)
        {
            if (!huodongXiang.TryGetValue(pin, out var xinhao))
            { cuowuJi.Add($"官方快照没有分配引脚 {pin}，无法核验其 GPIO 参数。"); continue; }
            foreach (var (ziduan, yuqiZhi) in edits)
            {
                var jian = pin + "." + ziduan;
                var shijiZhi = Stm32IocDocument.GetValue(values, jian);
                // CubeMX may omit a default. Never treat an unknown/ambiguous default as a match.
                shijiZhi ??= declaredDefault?.Invoke(pin, xinhao, ziduan);
                if (!string.Equals(shijiZhi, yuqiZhi, StringComparison.Ordinal))
                    cuowuJi.Add($"官方引脚参数 {jian} 读回不一致：期望 {yuqiZhi}，实际 {shijiZhi ?? "未记录，且无法确认默认值"}。");
            }
        }
        return cuowuJi;
    }

    internal static IReadOnlyList<string> Check(Stm32OfficialProject project, Stm32OfficialDevice device,
        Stm32OfficialDatabase db, string snapshot, IReadOnlyDictionary<string,string> values)
    {
        // Consult mode data only when the saved snapshot actually omits a requested field.
        var byPad = new Dictionary<string,IReadOnlyDictionary<string,string>>(StringComparer.Ordinal);
        Stm32OfficialIpProfile? peizhiZiliao = null;
        string? Default(string pin, string signal, string field)
        {
            if (!byPad.TryGetValue(pin, out var defaults))
            {
                var yizhiXiang = new Dictionary<string,string>(StringComparer.Ordinal);
                byPad[pin] = defaults = yizhiXiang;
                var hanpan = device.Pins.FirstOrDefault(p => p.Name == pin && p.IsIo && !p.IsVirtual);
                var tongyongYinjiao = device.Peripherals.FirstOrDefault(ip => ip.Name == "GPIO");
                if (hanpan is null || tongyongYinjiao is null) return null;
                peizhiZiliao ??= db.LoadProfile(tongyongYinjiao);
                var xuanxiang = Stm32OfficialPinEditing.Choices(hanpan)
                    .Where(c => c.Value.Length > 0 && Stm32OfficialPinEditing.MatchesSnapshotSignal(c.Value, signal, values)).ToArray();
                if (xuanxiang.Length != 1) return null;
                foreach (var guige in Stm32PinGpioFields.For(peizhiZiliao, xuanxiang[0]))
                {
                    var mingcheng = guige.Parameter.Name;
                    // A repeated/conditional mode description is not evidence of the effective default.
                    var shengmingJi = peizhiZiliao.Parameters.Where(p => p.Name == mingcheng).ToArray();
                    var houxuanXiang = guige.Parameter.DefaultValue;
                    if (houxuanXiang.Length != 0 && shengmingJi.Any(p => p.Conditions.Count == 0) &&
                        shengmingJi.All(p => p.DefaultValue == houxuanXiang) &&
                        guige.Choices.Any(c => c.Value == houxuanXiang && string.IsNullOrWhiteSpace(c.Condition)))
                        yizhiXiang[mingcheng] = houxuanXiang;
                }
            }
            return defaults.TryGetValue(field, out var zhi) ? zhi : null;
        }
        return Check(project.Actions, snapshot, values, Default);
    }
}
