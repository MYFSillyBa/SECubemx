using System.Globalization;
using System.Text.RegularExpressions;

namespace ESP32CubeMX.Core;

/// <summary>A legal signal for this physical pin. Value is the official IOC spelling, not display text.</summary>
public sealed record Stm32PinChoice(string Value, string Caption, string Family, int? Alternate = null, string GpioMode = "")
{
    public override string ToString() => Caption;
}

public static class Stm32OfficialPinEditing
{
    private static readonly StringComparer Eq = StringComparer.OrdinalIgnoreCase;
    private static readonly Regex PadNumber = new(@"^P[A-Z]+(?<bit>\d+)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    public static IReadOnlyList<Stm32PinChoice> Choices(Stm32OfficialPin pin, string? current = null)
    {
        var xuanzeXiangJi = new List<Stm32PinChoice> { new("", "未分配", "") };
        var yijianXiang = new HashSet<string>(Eq) { "" };
        void Add(string value, string caption, string group, int? af = null, string mode = "")
        {
            if (yijianXiang.Add(value)) xuanzeXiangJi.Add(new(value, caption, group, af, mode));
        }
        var wei = PadNumber.Match(pin.Name).Groups["bit"].Value;
        foreach (var tongyongYinjiao in pin.Signals.Where(s => Eq.Equals(s.Name, "GPIO")))
        foreach (var moshi in tongyongYinjiao.IoModes.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
        {
            var val = moshi.ToUpperInvariant() switch
            {
                "INPUT" => "GPIO_Input", "OUTPUT" => "GPIO_Output", "ANALOG" => "GPIO_Analog",
                "EVENTOUT" => "EVENTOUT",
                "EXTI" when wei.Length != 0 => "GPIO_EXTI" + wei,
                "LPINPUT" => "LPGPIO_Input", "LPOUTPUT" => "LPGPIO_Output",
                "EXTI1" when wei.Length != 0 => "GPIO_EXTI1_" + wei,
                "EXTI2" when wei.Length != 0 => "GPIO_EXTI2_" + wei,
                _ => ""
            };
            if (val.Length == 0) continue;
            Add(val, val, "GPIO", null, moshi);
        }
        foreach (var s in pin.Signals.Where(s => !Eq.Equals(s.Name, "GPIO")).OrderBy(s => s.Name, StringComparer.OrdinalIgnoreCase))
            Add(s.Name, s.Name + (s.Alternate is int fuyongGongneng ? $" · AF{fuyongGongneng}" : ""), s.Name.Split('_')[0], s.Alternate);
        // Never drop a previously saved, official signal just because an older mode XML does not list it.
        if (!string.IsNullOrWhiteSpace(current)) Add(current, current + "（当前配置）", "当前配置");
        return xuanzeXiangJi;
    }

    public static IReadOnlyDictionary<string,string> Assignments(Stm32OfficialProject project)
    {
        string jixian = string.IsNullOrWhiteSpace(project.VerifiedIoc) ? project.InitialIoc : project.VerifiedIoc;
        var yingshe = new Dictionary<string,string>(Stm32IocDocument.ActivePins(jixian), Eq);
        var wendang=Stm32IocDocument.Parse(jixian);
        foreach(var p in yingshe.Keys.ToArray())
            if(yingshe[p].StartsWith("GPXTI",StringComparison.OrdinalIgnoreCase))
                yingshe[p]=SharedSignals(yingshe[p],wendang).FirstOrDefault()??yingshe[p];
        foreach (var caozuo in project.Actions)
        {
            if (caozuo.Kind == Stm32OfficialActionKind.ClearPinout) yingshe.Clear();
            else if (caozuo.Kind == Stm32OfficialActionKind.Pin && caozuo.Target.Length != 0)
            {
                if (caozuo.Name.Length == 0) yingshe.Remove(caozuo.Target);
                else yingshe[caozuo.Target] = caozuo.Name;
            }
        }
        return yingshe;
    }

    public static string Parameter(Stm32OfficialProject project, string pin, string name, string fallback = "")
    {
        // Look backwards first: edits not yet validated must already be visible in the inspector.
        for (int xunhuanSuoyin=project.Actions.Count-1; xunhuanSuoyin>=0; --xunhuanSuoyin)
        {
            var a=project.Actions[xunhuanSuoyin];
            if (a.Kind == Stm32OfficialActionKind.ClearPinout) return fallback;
            if (!Eq.Equals(a.Target,pin)) continue;
            if (a.Kind == Stm32OfficialActionKind.GpioParameter && Eq.Equals(a.Name,name)) return a.Value;
            if (a.Kind == Stm32OfficialActionKind.Pin && string.IsNullOrEmpty(a.Name)) return fallback;
        }
        var yuanshiZhi=string.IsNullOrEmpty(project.VerifiedIoc)?project.InitialIoc:project.VerifiedIoc;
        return Stm32IocDocument.GetValue(Stm32IocDocument.Parse(yuanshiZhi), pin+"."+name) ?? fallback;
    }

    public static IReadOnlyDictionary<string,string> Labels(Stm32OfficialProject project)
    {
        string yuanshiZhi=string.IsNullOrEmpty(project.VerifiedIoc)?project.InitialIoc:project.VerifiedIoc;
        var jieguo=new Dictionary<string,string>(Eq);
        const string houzhui=".GPIO_Label";
        foreach(var (k,v) in Stm32IocDocument.Parse(yuanshiZhi))
            if(k.EndsWith(houzhui,StringComparison.OrdinalIgnoreCase)) jieguo[k[..^houzhui.Length]]=v;
        foreach(var a in project.Actions)
            if(a.Kind==Stm32OfficialActionKind.ClearPinout)jieguo.Clear();
            else if(a.Kind==Stm32OfficialActionKind.Pin&&a.Name.Length==0)jieguo.Remove(a.Target);
            else if(a.Kind==Stm32OfficialActionKind.GpioParameter&&Eq.Equals(a.Name,"GPIO_Label"))jieguo[a.Target]=a.Value;
        return jieguo;
    }


    public static bool MatchesSnapshotSignal(string expected, string actual, IReadOnlyDictionary<string,string> ioc)
    {
        if(Eq.Equals(expected,actual))return true;
        if(!actual.StartsWith("GPXTI",StringComparison.OrdinalIgnoreCase)||!expected.StartsWith("GPIO_EXTI",StringComparison.OrdinalIgnoreCase))return false;
        return SharedSignals(actual,ioc).Contains(expected,Eq);
    }

    private static IEnumerable<string> SharedSignals(string shared,IReadOnlyDictionary<string,string> ioc)
    {
        var qianzhui="SH."+shared+".";
        return ioc.Where(k=>k.Key.StartsWith(qianzhui,StringComparison.OrdinalIgnoreCase)&&
                    int.TryParse(k.Key.AsSpan(qianzhui.Length),NumberStyles.None,CultureInfo.InvariantCulture,out _))
            .SelectMany(k=>k.Value.Split(',',StringSplitOptions.TrimEntries|StringSplitOptions.RemoveEmptyEntries));
    }

    public static bool Locked(Stm32OfficialProject project, string pin) =>
        project.PinEditLocks?.Any(s => Eq.Equals(s,pin)) == true;

    public static void SetLocked(Stm32OfficialProject project,string pin,bool locked)
    {
        project.PinEditLocks ??= [];
        project.PinEditLocks.RemoveAll(s => Eq.Equals(s,pin));
        if(locked) project.PinEditLocks.Add(pin);
    }

    // The official CLI is line-oriented. Never strip whitespace/brackets from a real pin or
    // substitute an unverified short name: aliasing two different pads would silently misroute.
    public static bool Addressable(string target,string signal="") =>
        Stm32ActionRules.CanAddressPinToken(target) && (signal.Length==0 || Stm32ActionRules.CanAddressPinToken(signal));

    public static bool ValidLabel(string text) => text.Length == 0 ||
        Regex.IsMatch(text, @"^[A-Za-z_][A-Za-z0-9_]{0,127}$", RegexOptions.CultureInvariant);

    /// <summary>Exclusive peripheral signals must never move silently from another pin. GPIO and
    /// EVENTOUT are intentionally shared. EXTI line sharing is left to CubeMX's device validation.</summary>
    public static string? OwnerOf(IReadOnlyDictionary<string,string> map,string pin,Stm32PinChoice choice) =>
        choice.Value.Length==0 || choice.Family=="GPIO" ? null :
        map.FirstOrDefault(x=>!Eq.Equals(x.Key,pin) && Eq.Equals(x.Value,choice.Value)).Key;

    public static bool Same(string? left,string? right) => Eq.Equals(left,right);
}
