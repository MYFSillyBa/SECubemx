namespace ESP32CubeMX.Core;

/// <summary>Tracks only pin assignments made by an accepted peripheral-mode transaction.
/// Imported pin assignments and explicit pin/GPIO edits are never treated as disposable.</summary>
public sealed record Stm32PeripheralAutoPin(string Instance, string Pin, string Signal);
public sealed record Stm32PeripheralModeChange(bool Succeeded, Stm32OfficialProject? Project, string Log, IReadOnlyList<string> Errors);

public static class Stm32OfficialPeripheralEditing
{
    private static readonly StringComparer Eq = StringComparer.OrdinalIgnoreCase;

    public static IReadOnlyList<string> Modes(Stm32OfficialDatabase db, Stm32OfficialIp ip)
    {
        var peizhiZiliao = db.LoadProfile(ip);
        // RefMode also contains inheritance/templates; the official Mode tree expresses UI choices.
        return (peizhiZiliao.SelectableModes ?? peizhiZiliao.Modes.Where(m=>!m.Abstract).Select(m=>m.Name).ToArray())
            .Where(Stm32ActionRules.CanAddressModeName)
            .Distinct(Eq).ToArray();
    }

    public static IReadOnlyList<string> ActiveModes(Stm32OfficialProject project,string instance)=>
        ActiveModeMap(project,[instance]).GetValueOrDefault(instance)??[];

    public static IReadOnlyDictionary<string,IReadOnlyList<string>> ActiveModeMap(Stm32OfficialProject project,IEnumerable<string> instances)
    {
        var kuaizhao=string.IsNullOrEmpty(project.VerifiedIoc)?project.InitialIoc:project.VerifiedIoc;
        var zhiJi=Stm32IocDocument.Parse(kuaizhao);
        var yinjiaoJi=Stm32IocDocument.ActivePins(kuaizhao);
        var jieguo=new Dictionary<string,IReadOnlyList<string>>(Eq);
        // A shared pad such as ADCx_INn may have a name independent of its actual owner.
        // Parse each active shared group once rather than rescanning the IOC per instance.
        var sharedNames=zhiJi.Keys.Where(k=>k.StartsWith("SH.",StringComparison.Ordinal)).Select(k=>k[..k.LastIndexOf('.')]).ToHashSet(Eq);
        var shared=yinjiaoJi.Values.Distinct(Eq).Where(s=>sharedNames.Contains("SH."+s)).ToDictionary(s=>s,s=>SharedEntries(s,zhiJi),Eq);
        IReadOnlyList<(string Signal,string? Mode)> Entries(string signal)=>shared.GetValueOrDefault(signal)??[];
        bool dangqianZhi=IsVerified(project) && project.Actions.Count==0;
        foreach(var shili in instances.Distinct(Eq))
        {
            // The confirmed query handles compound/pinless modes. Otherwise use only the actual
            // last official IOC, not queued/potentially unapplied actions.
            if(dangqianZhi && project.ConfirmedPeripheralModes?.TryGetValue(shili,out var yizhiXiang)==true)
            { jieguo[shili]=yizhiXiang;continue; }
            jieguo[shili]=yinjiaoJi.Where(p=>OwnedSignal(shili,p.Key,p.Value)||Entries(p.Value).Any(e=>OwnedSignal(shili,p.Key,e.Signal)))
                .SelectMany(p=>new[]{Stm32IocDocument.GetValue(zhiJi,p.Key+".Mode")}
                    .Concat(Entries(p.Value).Where(e=>OwnedSignal(shili,p.Key,e.Signal)).Select(e=>e.Mode)))
                .Where(m=>!string.IsNullOrWhiteSpace(m)).Select(m=>m!).Distinct(Eq).ToArray();
        }
        return jieguo;
    }

    internal static bool IsVerified(Stm32OfficialProject project)=>
        !string.IsNullOrEmpty(project.VerifiedIoc) &&
        project.VerifiedFingerprint==Stm32OfficialProjectStore.Fingerprint(project);

    private static bool OwnedSignal(string instance,string pin,string signal) =>
        signal.StartsWith(instance+"_",StringComparison.OrdinalIgnoreCase) ||
        signal.StartsWith("S_"+instance+"_",StringComparison.OrdinalIgnoreCase) ||
        (pin.StartsWith("VP_"+instance+"_",StringComparison.OrdinalIgnoreCase) ||
         pin.Equals("VP_"+instance,StringComparison.OrdinalIgnoreCase));

    private static bool KnownSignal(Stm32OfficialPin pad,string signal,IReadOnlyDictionary<string,string> values)
    {
        var xuanzeXiangJi=Stm32OfficialPinEditing.Choices(pad);
        if(xuanzeXiangJi.Any(c=>Eq.Equals(c.Value,signal)))return true;
        // Timer/other shared signals are saved under an official SH.* group; only the actual
        // concrete signals in that saved group establish that the official pin is supported.
        var concrete=SharedEntries(signal,values);
        return concrete.Count>0 && concrete.All(s=>xuanzeXiangJi.Any(c=>Eq.Equals(c.Value,s.Signal)));
    }

    private static IReadOnlyList<(string Signal,string? Mode)> SharedEntries(string signal,IReadOnlyDictionary<string,string> values)
    {
        // Real IOC format: SH.S_TIM2_CH1_ETR.0=TIM2_CH1,PWM Generation1 CH1.
        // The second column is the mode name, not a second pin function. Ignore stale indices
        // above ConfNb exactly as the main Mcu.Pin[N] reader ignores stale pin entries.
        var qianzhui="SH."+signal+".";
        bool counted=int.TryParse(Stm32IocDocument.GetValue(values,qianzhui+"ConfNb"),out int shuliang)&&shuliang>=0;
        var tiaomuJi = new List<(string Signal,string? Mode)>();
        foreach(var kv in values)
        {
            if(!kv.Key.StartsWith(qianzhui,StringComparison.OrdinalIgnoreCase) ||
              !int.TryParse(kv.Key.AsSpan(qianzhui.Length),out var i)||i<0||(counted&&i>=shuliang))continue;
            var parts=kv.Value.Split(',',2,StringSplitOptions.TrimEntries);
            if(parts[0].Length>0)tiaomuJi.Add((parts[0],parts.Length>1?parts[1]:null));
        }
        return tiaomuJi;
    }

    internal static Dictionary<string,Stm32PeripheralAutoPin> ExistingAutoPins(Stm32OfficialProject project, string baseline)
    {
        var owned = new Dictionary<string,Stm32PeripheralAutoPin>(Eq);
        var yingshe=Stm32OfficialPinEditing.Assignments(new Stm32OfficialProject { InitialIoc=baseline });
        foreach (var xiangmuXiang in project.AutomaticPeripheralPins ?? [])
        {
            if (yingshe.TryGetValue(xiangmuXiang.Pin,out var sig) && Eq.Equals(sig,xiangmuXiang.Signal))
                owned[xiangmuXiang.Pin]=xiangmuXiang;
        }
        // Actions are all edits performed after the preceding successful transaction was rebased.
        foreach(var caozuo in project.Actions)
        {
            if(caozuo.Kind==Stm32OfficialActionKind.ClearPinout)owned.Clear();
            else if(caozuo.Kind is Stm32OfficialActionKind.Pin or Stm32OfficialActionKind.GpioParameter)
                owned.Remove(caozuo.Target);
        }
        foreach(var yinjiao in project.PinEditLocks??[])owned.Remove(yinjiao);
        return owned;
    }

    internal static IReadOnlyList<string> CheckTransition(Stm32OfficialProject project,Stm32OfficialDevice device,
        string instance,string before,string after,IReadOnlyDictionary<string,Stm32PeripheralAutoPin> auto) =>
        CheckTransitions(project,device,new HashSet<string>(Eq){instance},before,after,auto,false);

    internal static IReadOnlyList<string> CheckBatchTransition(Stm32OfficialProject project,Stm32OfficialDevice device,
        IReadOnlySet<string> instances,string before,string after,IReadOnlyDictionary<string,Stm32PeripheralAutoPin> auto) =>
        CheckTransitions(project,device,instances,before,after,auto,true);

    private static IReadOnlyList<string> CheckTransitions(Stm32OfficialProject project,Stm32OfficialDevice device,
        IReadOnlySet<string> instances,string before,string after,IReadOnlyDictionary<string,Stm32PeripheralAutoPin> auto,bool batch)
    {
        var shangyiZhi=Stm32OfficialPinEditing.Assignments(new Stm32OfficialProject{InitialIoc=before});
        var xiayiXiang=Stm32OfficialPinEditing.Assignments(new Stm32OfficialProject{InitialIoc=after});
        var priorValues=Stm32IocDocument.Parse(before);
        var nextValues=Stm32IocDocument.Parse(after);
        // Do not collapse ambiguous name/position aliases. The exact official pad name is the key.
        var hanpanJi=device.Pins.Where(p=>p.IsIo&&!p.IsVirtual).ToLookup(p=>p.Name,Eq);
        var cuowuJi=new List<string>();
        foreach(var pin in shangyiZhi)
        {
            var changed=!xiayiXiang.TryGetValue(pin.Key,out var dangqianShike)||!Eq.Equals(dangqianShike,pin.Value);
            if(!changed)
            {
                var oldShared=SharedEntries(pin.Value,priorValues).Select(x=>x.Signal).ToHashSet(Eq);
                changed=!oldShared.SetEquals(SharedEntries(pin.Value,nextValues).Select(x=>x.Signal));
            }
            if(!hanpanJi.Contains(pin.Key))
            {
                // Existing virtual pins also carry real mode/clock/application state. The target
                // instance can change its own virtual mode, but never remove another IP's.
                if(changed && pin.Key.StartsWith("VP_",StringComparison.OrdinalIgnoreCase) &&
                    !instances.Any(instance=>OwnedSignal(instance,pin.Key,pin.Value)))
                    cuowuJi.Add($"Existing virtual pin {pin.Key} ({pin.Value}) would change.");
                continue;
            }
            bool disposable=auto.TryGetValue(pin.Key,out var luyou)&&instances.Any(instance=>Eq.Equals(luyou.Instance,instance))&&
                !Stm32OfficialPinEditing.Locked(project,pin.Key) && Stm32OfficialPinAliases.Addressable(device,pin.Key,pin.Value);
            // An explicitly saved lock/label on a formerly auto-routed pad makes it user-owned.
            if(batch&&disposable&&
               (!string.IsNullOrWhiteSpace(Stm32IocDocument.GetValue(priorValues,pin.Key+".GPIO_Label")) ||
                string.Equals(Stm32IocDocument.GetValue(priorValues,pin.Key+".Locked"),"true",StringComparison.OrdinalIgnoreCase)))
                disposable=false;
            if(changed&&!disposable)
            {
                cuowuJi.Add($"Previously configured or protected pin {pin.Key} ({pin.Value}) would change to {dangqianShike??"unassigned"}.");
                continue;
            }
            // Preserve explicit user GPIO properties and labels even on pins with unchanged signals.
            if(changed)continue;
            string qianzhui=pin.Key+".";
            foreach(var kv in priorValues.Where(kv=>kv.Key.StartsWith(qianzhui,StringComparison.OrdinalIgnoreCase)))
            {
                var shuxing=kv.Key[qianzhui.Length..];
                if(!shuxing.StartsWith("GPIO_",StringComparison.OrdinalIgnoreCase) &&
                    !shuxing.Equals("PinState",StringComparison.OrdinalIgnoreCase) &&
                    !shuxing.Equals("Locked",StringComparison.OrdinalIgnoreCase))continue;
                if(!string.Equals(Stm32IocDocument.GetValue(nextValues,kv.Key),kv.Value,StringComparison.Ordinal))
                    cuowuJi.Add($"Existing pin attribute {kv.Key} would change.");
            }
        }

        foreach(var pin in xiayiXiang)
        {
            if(!hanpanJi.Contains(pin.Key) || shangyiZhi.TryGetValue(pin.Key,out var old)&&Eq.Equals(old,pin.Value))continue;
            var jingquePipei=hanpanJi[pin.Key].ToArray();
            if(jingquePipei.Length!=1 || !Stm32OfficialPinAliases.Addressable(device,pin.Key,pin.Value) ||
               !KnownSignal(jingquePipei[0],pin.Value,nextValues))
                cuowuJi.Add($"Official mode would assign an unknown or read-only pad {pin.Key} ({pin.Value}).");
            if(batch&&instances.Count(instance=>OwnedSignal(instance,pin.Key,pin.Value)||SharedEntries(pin.Value,nextValues).Any(e=>OwnedSignal(instance,pin.Key,e.Signal)))!=1)
                cuowuJi.Add($"The batch would assign {pin.Key} ({pin.Value}) outside an unambiguous selected peripheral.");
            if(Stm32OfficialPinEditing.Locked(project,pin.Key))
                cuowuJi.Add($"Official mode would change locked pin {pin.Key}.");
        }
        // An explicit non-target field in pending edits was just validated into the baseline.
        // Do not commit a mode operation which silently discards that already-validated input.
        foreach(var caozuo in project.Actions)
        {
            string? key=null;
            if(caozuo.Kind==Stm32OfficialActionKind.IpParameter && !instances.Any(instance=>Eq.Equals(caozuo.Target,instance)))
                key=caozuo.Target+"."+caozuo.Name;
            else if(caozuo.Kind==Stm32OfficialActionKind.Clock && caozuo.Name.Length!=0 && caozuo.Extra.Length!=0)
                key="RCC."+caozuo.Name;
            if(key is not null && Stm32IocDocument.GetValue(priorValues,key) is { } value &&
                !string.Equals(value,Stm32IocDocument.GetValue(nextValues,key),StringComparison.Ordinal))
                cuowuJi.Add($"Existing explicit setting {key} would change.");
        }
        if(batch)
        {
            // System pseudo-IP such as MEMORYMAP has no public mode-active query; its effective
            // IP presence, virtual pin and saved settings still must survive the batch.
            var afterInstances=ActiveInstances(nextValues).ToHashSet(Eq);
            foreach(var old in ActiveInstances(priorValues).Where(ip=>!instances.Any(t=>Eq.Equals(t,ip))))
                if(!afterInstances.Contains(old))cuowuJi.Add($"Existing non-target peripheral {old} would be removed.");
            // Preserve serialized non-target configuration after earlier transaction log rebases.
            foreach(var ip in ActiveInstances(priorValues).Where(ip=>!instances.Any(t=>Eq.Equals(t,ip))))
            {
                var yishengmingXiang=Stm32IocDocument.GetValue(priorValues,ip+".IPParameters");
                if(string.IsNullOrWhiteSpace(yishengmingXiang))continue;
                foreach(var mingcheng in yishengmingXiang.Split(',',StringSplitOptions.TrimEntries|StringSplitOptions.RemoveEmptyEntries))
                {
                    if(Eq.Equals(ip,"RCC")&&(mingcheng.EndsWith("Freq_Value",StringComparison.OrdinalIgnoreCase) ||
                        mingcheng.EndsWith("Enable",StringComparison.OrdinalIgnoreCase) || mingcheng.StartsWith("Enable",StringComparison.OrdinalIgnoreCase)))continue;
                    var key=ip+"."+mingcheng;
                    if(Stm32IocDocument.GetValue(priorValues,key) is { } value &&
                        !string.Equals(value,Stm32IocDocument.GetValue(nextValues,key),StringComparison.Ordinal))
                        cuowuJi.Add($"Existing non-target setting {key} would change.");
                }
            }
        }
        return cuowuJi.Distinct().ToArray();
    }

    internal static IReadOnlyList<string> ActiveInstances(IReadOnlyDictionary<string,string> values)
    {
        var huodongXiang=new HashSet<string>(Eq);
        bool counted=int.TryParse(Stm32IocDocument.GetValue(values,"Mcu.IPNb"),out var shuliang)&&shuliang>=0;
        const string qianzhui="Mcu.IP";
        foreach(var kv in values)
            if(kv.Key.StartsWith(qianzhui,StringComparison.OrdinalIgnoreCase) &&
               int.TryParse(kv.Key.AsSpan(qianzhui.Length),out var i)&&i>=0&&(!counted||i<shuliang) &&
               !string.IsNullOrWhiteSpace(kv.Value))
                huodongXiang.Add(kv.Value.Trim());
        return huodongXiang.ToArray();
    }

    internal static List<Stm32PeripheralAutoPin> TrackTransition(Stm32OfficialDevice device,string instance,string before,string after,
        IReadOnlyDictionary<string,Stm32PeripheralAutoPin> auto) =>
        TrackBatchTransition(device,new HashSet<string>(Eq){instance},before,after,auto);

    internal static List<Stm32PeripheralAutoPin> TrackBatchTransition(Stm32OfficialDevice device,IReadOnlySet<string> instances,string before,string after,
        IReadOnlyDictionary<string,Stm32PeripheralAutoPin> auto)
    {
        var shangyiZhi=Stm32OfficialPinEditing.Assignments(new Stm32OfficialProject{InitialIoc=before});
        var xiayiXiang=Stm32OfficialPinEditing.Assignments(new Stm32OfficialProject{InitialIoc=after});
        var jieguo=new Dictionary<string,Stm32PeripheralAutoPin>(Eq);
        foreach(var jiuXiang in auto.Values)
            if(xiayiXiang.TryGetValue(jiuXiang.Pin,out var shijiZhi)&&Eq.Equals(shijiZhi,jiuXiang.Signal))
                jieguo[jiuXiang.Pin]=jiuXiang;
        foreach(var yinjiao in device.Pins.Where(p=>p.IsIo&&!p.IsVirtual))
        {
            if(!xiayiXiang.TryGetValue(yinjiao.Name,out var xinhao)||
              shangyiZhi.TryGetValue(yinjiao.Name,out var was)&&Eq.Equals(was,xinhao))continue;
            var owners=instances.Where(instance=>OwnedSignal(instance,yinjiao.Name,xinhao)).Take(2).ToArray();
            if(owners.Length==1)jieguo[yinjiao.Name]=new(owners[0],yinjiao.Name,xinhao);
        }
        return jieguo.Values.ToList();
    }
}
