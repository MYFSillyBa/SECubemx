using System.Globalization;
using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Linq;
using K=ESP32CubeMX.Core.Stm32OfficialActionKind;

namespace ESP32CubeMX.Core;

/// <summary>Native, transactional edits of STM32 IP, NVIC and classic DMA IOC records.
/// Only explicit device XML rules and independently checked IOC representations are accepted.</summary>
public static class Stm32NativeAuxiliary
{
    public sealed record DmaField(string Name,string Label,string Value,IReadOnlyList<Stm32OfficialChoice> Choices,string DisplayValue="");
    public sealed record NvicRow(string Id,string Label,bool Recorded,bool Enabled,bool CanToggle,bool CanEditPriority,string Pre,string Sub,string Reason);
    public sealed record NvicView(string Group,IReadOnlyList<Stm32OfficialChoice> Groups,int? PreMaximum,int? SubMaximum,IReadOnlyList<NvicRow> Items,string Note);
    public sealed record DmaView(bool Allocated,string Lane,bool CanAdd,bool CanDelete,IReadOnlyList<string> Lanes,IReadOnlyList<DmaField> Fields,string Note);
    private static readonly ConditionalWeakTable<Stm32OfficialIpProfile,XElement> Xml = new();
    internal static XElement Schema(Stm32OfficialIpProfile p)=>Xml.GetValue(p,profile=>{
        if(string.IsNullOrEmpty(profile.SourceFile))throw Fail("找不到器件 XML。");
        using var r=XmlReader.Create(profile.SourceFile,new XmlReaderSettings{DtdProcessing=DtdProcessing.Prohibit,XmlResolver=null});
        return XElement.Load(r);
    });
    private static IEnumerable<XElement> Children(XElement e,string tag)=>e.Elements().Where(x=>x.Name.LocalName==tag);
    private static string A(XElement e,string attr)=>(string?)e.Attribute(attr)??"";
    private static InvalidDataException Fail(string s)=>new(s);
    private static Stm32OfficialIpProfile Profile(Stm32OfficialDatabase db,Stm32OfficialDevice dev,string name)
    {
        var ip=dev.Peripherals.FirstOrDefault(x=>x.Instance==name)??throw Fail("当前器件不含 "+name+"。");
        var p=db.LoadProfile(ip);
        if(p.MissingReason is not null)throw Fail(p.MissingReason);return p;
    }
    public static void SeedNvicDefaults(Stm32OfficialDatabase db,Stm32OfficialDevice dev,IDictionary<string,string> v)
    {
        // New-only caller. Use known single-core, classic IOC representations verified
        // on F103, F407, G474 and H72/743. Other generations keep their metadata untouched.
        if(dev.Entry.Family is not("STM32F1" or "STM32F4" or "STM32G4" or "STM32H7")||
           Stm32OfficialTrustZone.AvailableContexts(dev).Count!=0||dev.Properties.ContainsKey("Core[1]")||
           v.Keys.Any(k=>k.StartsWith("NVIC.",StringComparison.Ordinal)))return;
        var ip=dev.Peripherals.FirstOrDefault(x=>x.Instance=="NVIC");if(ip==null)return;
        var p=db.LoadProfile(ip);
        if(!(ip.Version.StartsWith("STM32F103")||ip.Version.StartsWith("STM32F417")||ip.Version.StartsWith("STM32G484")||ip.Version.StartsWith("STM32H72")||ip.Version.StartsWith("STM32H74")))return;
        var fenzuJi=p.Parameters.Where(x=>x.Name=="PriorityGroup"&&x.Conditions.All(c=>c=="!S_FREERTOS")).ToArray();
        if(fenzuJi.Length!=1||fenzuJi[0].DefaultValue!="NVIC_PRIORITYGROUP_4"||!InRange(p,"PreemptionPriority",fenzuJi[0].DefaultValue,"15"))return;
        var vectors=p.Parameters.Where(x=>x.Name=="IRQn").SelectMany(x=>x.Choices).Select(c=>c.Value.Split(':')).Where(a=>a.Length>=4&&a[2].Length==0).Select(a=>a[0]).ToHashSet();
        if(!vectors.Contains("HardFault_IRQn")||!vectors.Contains("SysTick_IRQn"))return;
        v["NVIC.ForceEnableDMAVector"]="true";v["NVIC.PriorityGroup"]=fenzuJi[0].DefaultValue;
        foreach(var zhongduanQingqiu in new[]{"NonMaskableInt","HardFault","MemoryManagement","BusFault","UsageFault","SVCall","DebugMonitor","PendSV","SysTick"})
            if(vectors.Contains(zhongduanQingqiu+"_IRQn"))v["NVIC."+zhongduanQingqiu+"_IRQn"]=zhongduanQingqiu=="SysTick"?"true:15:0:false:false:true:false:true:false":"true:0:0:false:false:true:false:false:false";
    }

    public static bool TryApply(Stm32OfficialDatabase db,Stm32OfficialDevice device,IDictionary<string,string> values,Stm32OfficialAction action,out string? error)
    {
        if(action.Kind==K.IpParameter)return TryApplyIpParameter(db,device,values,action,out error);
        error=null;
        if(action.Kind is not(K.DmaAdd or K.DmaDelete or K.DmaFlow or K.DmaParameter or K.NvicEnable or K.NvicDisable or K.NvicPriorityGroup or K.NvicPriority or K.NvicSubpriority or K.NvicHandler or K.NvicFreeRtos))return false;
        return Stage(values,v=>{
            if(action.Kind is K.DmaAdd or K.DmaDelete or K.DmaFlow or K.DmaParameter)Dma(db,device,v,action);else Nvic(db,device,v,action);
        },out error);
    }
    public static bool TryApplyIpParameter(Stm32OfficialDatabase db,Stm32OfficialDevice device,IDictionary<string,string> values,Stm32OfficialAction action,out string? error)
    {
        error=null;if(action.Kind!=K.IpParameter)return false;
        return Stage(values,v=>{
            var p=Profile(db,device,action.Target); var moshiJi=PinModes(v,action.Target).ToArray();
            if(!Ips(v).Contains(action.Target)||moshiJi.Length==0)throw Fail("该实例尚未启用可确认的模式。");
            var hang=Stm32PeripheralParameters.Project(device,p,moshiJi,v,[]).FirstOrDefault(x=>x.Parameter.Name==action.Name)??throw Fail("当前模式不含此参数。");
            if(!Stm32PeripheralParameters.Valid(hang,action.Value,out var why))throw Fail(why);
            string savedName=action.Target=="ADC1"&&action.Name=="SamplingTime"&&Stm32NativeAdc.Supports(device,p.Ip)?Stm32NativeAdc.SampleKey:action.Name;
            var jian=action.Target+"."+savedName;
            if(v.ContainsKey(jian+".Ext"))throw Fail("此参数带外部表达式；不能覆盖该约束。");
            var liebiao=action.Target+".IPParameters";
            var ziduanJi=v.GetValueOrDefault(liebiao,"").Split(',',StringSplitOptions.TrimEntries|StringSplitOptions.RemoveEmptyEntries).ToList();
            if(!ziduanJi.Contains(savedName))ziduanJi.Add(savedName);v[liebiao]=string.Join(',',ziduanJi);v[jian]=action.Value;
            if(action.Name is "Mode" or "WordLength" or "DataSize" or "VirtualMode" or "VirtualType" or "Direction"){
                foreach(var qingqiu in Requests(v).Where(r=>r.Name.StartsWith(action.Target+"_",StringComparison.Ordinal))){
                    try{_ = RequestFlags(db,device,v,action.Target,qingqiu.Name);}
                    catch(InvalidDataException yichang){throw Fail("请先移除关联 DMA 请求；此更改无法保证原路由/数据宽度仍有效："+yichang.Message);}
                }
            }
        },out error);
    }
    private static bool Stage(IDictionary<string,string> values,Action<Dictionary<string,string>> edit,out string? error)
    {
        error=null;
        try{
            var xiayiXiang=new Dictionary<string,string>(values,StringComparer.Ordinal);
            edit(xiayiXiang);
            foreach(var k in values.Keys.Except(xiayiXiang.Keys,StringComparer.Ordinal).ToArray())values.Remove(k);
            foreach(var kv in xiayiXiang)if(!values.TryGetValue(kv.Key,out var jiuXiang)||jiuXiang!=kv.Value)values[kv.Key]=kv.Value;
        }catch(Exception yichang) when(yichang is InvalidDataException or IOException or XmlException or UnauthorizedAccessException or FormatException or OverflowException){error=yichang.Message;}
        return true;
    }
    private static int Count(Dictionary<string,string> v,string key,int limit=4096)
    {
        if(!v.TryGetValue(key,out var yuanshiZhi))return 0;
        if(!int.TryParse(yuanshiZhi,NumberStyles.None,CultureInfo.InvariantCulture,out var n)||n>limit)throw Fail("IOC 数量字段无效："+key);return n;
    }
    private static HashSet<string> Ips(Dictionary<string,string> v)=>Enumerable.Range(0,Count(v,"Mcu.IPNb")).Select(i=>v.GetValueOrDefault("Mcu.IP"+i,"")).ToHashSet(StringComparer.Ordinal);
    private static IEnumerable<(string Pin,string Signal,string Mode)> Pins(Dictionary<string,string> v)
    {
        int shuliang=Count(v,"Mcu.PinsNb");for(var xunhuanSuoyin=0;xunhuanSuoyin<shuliang;xunhuanSuoyin++){
            if(!v.TryGetValue("Mcu.Pin"+xunhuanSuoyin,out var pin))continue;
            // IOC pin keys escape labels internally e.g. PH0-OSC_IN (PH0); use database's IOC codec.
            if(!v.TryGetValue(pin+".Signal",out var s))continue;
            yield return(pin,s,v.GetValueOrDefault(pin+".Mode",""));
            if(!s.StartsWith("S_",StringComparison.Ordinal)&&!Regex.IsMatch(s,@"^ADCx_IN(?:[0-9]|1[0-5])$"))continue;var pref="SH."+s+".";
            for(var n=0;n<Count(v,pref+"ConfNb");n++){if(!v.TryGetValue(pref+n,out var sh))continue;var parts=sh.Split(',',2,StringSplitOptions.TrimEntries);yield return(pin,parts[0],parts.Length==2?parts[1]:"");}
        }
    }
    private static IEnumerable<string> PinModes(Dictionary<string,string> v,string ip)=>Pins(v).Where(p=>p.Signal.StartsWith(ip+"_",StringComparison.Ordinal)||p.Pin.StartsWith("VP_"+ip+"_",StringComparison.Ordinal)).Select(p=>p.Mode).Where(m=>m.Length!=0).Distinct();
    private static string[] Tuple(string raw)
    {
        var t=raw.Split(':');if(t.Length is not(8 or 9)||!bool.TryParse(t[0],out _)||!int.TryParse(t[1],out _)||!int.TryParse(t[2],out _)||t.Skip(3).Any(s=>!bool.TryParse(s,out _)))throw Fail("未知的 NVIC 向量格式，保留原值。");return t;
    }
    private static (int Min,int Max)? Range(Stm32OfficialIpProfile p,string name,string group)
    {
        var dingyiJi=p.Parameters.Where(d=>d.Name==name&&(d.Conditions.Count==0||d.Conditions.All(x=>x==group))).ToList();
        return dingyiJi.Count==1&&int.TryParse(dingyiJi[0].Minimum,out var min)&&int.TryParse(dingyiJi[0].Maximum,out var max)?(min,max):null;
    }
    private static bool InRange(Stm32OfficialIpProfile p,string name,string group,string value)=>
        int.TryParse(value,NumberStyles.None,CultureInfo.InvariantCulture,out var n)&&Range(p,name,group) is {} range&&n>=range.Min&&n<=range.Max;
    private sealed record IrqIndex((Stm32OfficialChoice Choice,string[] Parts)[] Rows);
    private static readonly ConditionalWeakTable<Stm32OfficialIpProfile,IrqIndex> IrqCache=new();
    private static IEnumerable<(Stm32OfficialChoice Choice,string[] Parts)> Irqs(Stm32OfficialIpProfile p)=>
        IrqCache.GetValue(p,profile=>new(profile.Parameters.Where(x=>x.Name=="IRQn").SelectMany(x=>x.Choices).Where(c=>string.IsNullOrEmpty(c.Condition))
        .Select(c=>(Choice:c,Parts:c.Value.Split(':'))).Where(a=>a.Parts.Length>=4&&a.Parts[0].EndsWith("_IRQn",StringComparison.Ordinal)).DistinctBy(x=>x.Parts[0]).ToArray())).Rows;
    private static string[] Irq(Stm32OfficialIpProfile p,string irq)=>Irqs(p).FirstOrDefault(a=>a.Parts[0]==irq).Parts??throw Fail("器件未声明可用的中断号："+irq);
    private static bool sfdmairq(string[] irq)=>irq[1].Split(',').Any(x=>x is "DMA" or "DMAL0");
    private static bool Rtos(HashSet<string> ips)=>ips.Any(i=>i.Contains("FREERTOS",StringComparison.OrdinalIgnoreCase));
    private static string[] IrqOwners(string[] irq)=>irq[2].Split(',',StringSplitOptions.RemoveEmptyEntries);
    private static bool sfjysyz(Stm32OfficialDevice dev,HashSet<string> ips,HashSet<string> dmaLanes,string[] irq)=>
        sfdmairq(irq)?dmaLanes.Contains(irq[0]):
        IrqOwners(irq).Any(ip=>ips.Contains(ip)&&ip!="NVIC"&&!ip.StartsWith("CORTEX",StringComparison.Ordinal)&&dev.Peripherals.Any(d=>d.Instance==ip));
    private static HashSet<string> DmaVectors(Dictionary<string,string> v)=>Requests(v).Select(r=>v.GetValueOrDefault(r.Prefix+"Instance","")+"_IRQn").ToHashSet();
    private static IReadOnlyList<Stm32OfficialChoice> GroupChoices(Stm32OfficialIpProfile p,HashSet<string> ips)=>
        p.Parameters.Where(d=>d.Name=="PriorityGroup"&&d.Conditions.All(c=>c==(Rtos(ips)?"S_FREERTOS":"!S_FREERTOS"))).SelectMany(d=>d.Choices).Where(c=>c.Condition.Length==0).ToArray();
    private static bool CanCreateIrq(Stm32OfficialIpProfile p,Stm32OfficialDevice dev,Dictionary<string,string> v,HashSet<string> ips,string group,string[] irq)=>
        InRange(p,"PreemptionPriority",group,"0")&&InRange(p,"SubPriority",group,"0")&&!Rtos(ips)&&
        v.GetValueOrDefault("NVIC.HardFault_IRQn")=="true:0:0:false:false:true:false:false:false"&&irq[1]=="Y"&&
        IrqOwners(irq) is {Length:1} owners&&PinModes(v,owners[0]).Any()&&KnownNewIrq(dev.Entry.Family,irq[0]);
    private static string? GroupProblem(Stm32OfficialIpProfile p,Dictionary<string,string> v,string oldGroup,string target)
    {
        if(Range(p,"PreemptionPriority",target)==null||Range(p,"SubPriority",target)==null)return "优先级分组缺少具体位数定义。";
        // The default SysTick is always lowest urgency. Preserve that encoded priority while
        // keeping every user-set ordinary priority untouched. Never silently clamp user settings.
        foreach(var xiangmuXiang in v.Where(k=>k.Key.StartsWith("NVIC.",StringComparison.Ordinal)&&k.Key.EndsWith("_IRQn",StringComparison.Ordinal))){
            var t=Tuple(xiangmuXiang.Value);
            if(IsDefaultSysTick(p,oldGroup,xiangmuXiang.Key,t))continue;
            if(!InRange(p,"PreemptionPriority",target,t[1])||!InRange(p,"SubPriority",target,t[2]))
                return xiangmuXiang.Key+" 的现有优先级与新分组不兼容。";
        }
        return null;
    }
    private static bool IsDefaultSysTick(Stm32OfficialIpProfile p,string oldGroup,string key,string[] t)=>
        key=="NVIC.SysTick_IRQn"&&t.Length==9&&t[0]=="true"&&string.Join(':',t.Skip(3))=="false:false:true:false:true:false"&&
        Range(p,"PreemptionPriority",oldGroup) is {} oldPre&&Range(p,"SubPriority",oldGroup) is {} oldSub&&
        t[1]==oldPre.Max.ToString(CultureInfo.InvariantCulture)&&t[2]==oldSub.Max.ToString(CultureInfo.InvariantCulture);
    public static NvicView DescribeNvic(Stm32OfficialDatabase db,Stm32OfficialDevice dev,IReadOnlyDictionary<string,string> input,string? instance=null)
    {
        var v=new Dictionary<string,string>(input,StringComparer.Ordinal);var hangJi=new List<NvicRow>();var fenzu=v.GetValueOrDefault("NVIC.PriorityGroup","");int? pre=null,sub=null;var fenzuJi=new List<Stm32OfficialChoice>();
        string shuoming="";
        try{
            var p=Profile(db,dev,"NVIC");var waisheIPJi=Ips(v);
            HashSet<string> tongluJi;
            try{tongluJi=DmaVectors(v);}catch(InvalidDataException ex){tongluJi=[];shuoming=ex.Message;}
            var pr=Range(p,"PreemptionPriority",fenzu);var sr=Range(p,"SubPriority",fenzu);
            if(pr is {Min:0,Max:>=0 and <256})pre=pr.Value.Max;if(sr is {Min:0,Max:>=0 and <256})sub=sr.Value.Max;
            foreach(var c in GroupChoices(p,waisheIPJi)){
                try{if(c.Value==fenzu||GroupProblem(p,v,fenzu,c.Value)==null)fenzuJi.Add(c);}
                catch(InvalidDataException ex){shuoming=ex.Message;}
            }
            foreach(var (xuanzeXiang,zhongduanQingqiu) in Irqs(p)){
                bool recorded=v.TryGetValue("NVIC."+zhongduanQingqiu[0],out var shijiZhi);
                if(instance is not null&&!IrqOwners(zhongduanQingqiu).Contains(instance))continue;
                bool owned=sfjysyz(dev,waisheIPJi,tongluJi,zhongduanQingqiu);bool yiQiyong=false,youxiao=false;
                string pp="",sp="",yuanyin=owned?"":"此中断所属外设尚未启用或不允许改动。";
                if(recorded){
                    try{var t=Tuple(shijiZhi!);yiQiyong=t[0]=="true";pp=t[1];sp=t[2];youxiao=true;}
                    catch(InvalidDataException ex){yuanyin=ex.Message;}
                }else youxiao=owned&&CanCreateIrq(p,dev,v,waisheIPJi,fenzu,zhongduanQingqiu);
                if(!youxiao&&owned&&yuanyin.Length==0)yuanyin="当前版本的中断附加标志尚未核验。";
                bool forced=sfdmairq(zhongduanQingqiu)&&v.GetValueOrDefault("NVIC.ForceEnableDMAVector")=="true"&&yiQiyong;
                if(forced)yuanyin="已分配 DMA 路由强制启用中断。";
                hangJi.Add(new(zhongduanQingqiu[0],xuanzeXiang.Label,recorded,yiQiyong,owned&&youxiao&&!forced,owned&&recorded&&youxiao&&yiQiyong&&pre.HasValue&&sub.HasValue,pp,sp,yuanyin));
            }
        }catch(Exception ex)when(ex is InvalidDataException or IOException or XmlException or UnauthorizedAccessException){shuoming=ex.Message;}
        return new(fenzu,fenzuJi,pre,sub,hangJi,shuoming);
    }
    private static void Nvic(Stm32OfficialDatabase db,Stm32OfficialDevice dev,Dictionary<string,string> v,Stm32OfficialAction a)
    {
        var p=Profile(db,dev,"NVIC");var waisheIPJi=Ips(v);string fenzu=v.GetValueOrDefault("NVIC.PriorityGroup","");
        if(a.Kind==K.NvicPriorityGroup){
            if(!GroupChoices(p,waisheIPJi).Any(c=>c.Value==a.Target))throw Fail("当前芯片或 RTOS 不支持所选优先级分组。");
            if(GroupProblem(p,v,fenzu,a.Target) is {} wenti)throw Fail(wenti);
            const string sys="NVIC.SysTick_IRQn";
            if(v.TryGetValue(sys,out var prev)&&IsDefaultSysTick(p,fenzu,sys,Tuple(prev))){
                var pre=Range(p,"PreemptionPriority",a.Target)??throw Fail("分组缺少抢占位数。");
                var sub=Range(p,"SubPriority",a.Target)??throw Fail("分组缺少子优先级位数。");
                var hang=Tuple(prev);hang[1]=pre.Max.ToString(CultureInfo.InvariantCulture);hang[2]=sub.Max.ToString(CultureInfo.InvariantCulture);v[sys]=string.Join(':',hang);
            }
            v["NVIC.PriorityGroup"]=a.Target;return;
        }
        var zhongduanQingqiu=Irq(p,a.Target);bool zhijieCunchuqiFangwen=sfdmairq(zhongduanQingqiu);
        if(!sfjysyz(dev,waisheIPJi,zhijieCunchuqiFangwen?DmaVectors(v):[],zhongduanQingqiu))throw Fail("该中断不属于当前已启用的外设或 DMA 路由。");
        var jian="NVIC."+a.Target;
        if(a.Kind is K.NvicHandler or K.NvicFreeRtos)throw Fail("此 IOC 版本的附加 IRQ 标志未独立验证，不能覆写。");
        if(a.Kind==K.NvicDisable&&zhijieCunchuqiFangwen&&v.GetValueOrDefault("NVIC.ForceEnableDMAVector")=="true")throw Fail("该 DMA 路由强制启用中断。");
        if(!v.TryGetValue(jian,out var yuanshiZhi)){
            if(a.Kind==K.NvicDisable)return;
            if(a.Kind!=K.NvicEnable||!CanCreateIrq(p,dev,v,waisheIPJi,fenzu,zhongduanQingqiu))
                throw Fail("尚未验证该模式下新建 IRQ 的附加标志，保留现有设置。");
            yuanshiZhi="true:0:0:false:false:true:true:true:true";
        }
        var tuple=Tuple(yuanshiZhi);
        if(a.Kind is K.NvicEnable or K.NvicDisable)tuple[0]=a.Kind==K.NvicEnable?"true":"false";
        else{var pre=a.Kind==K.NvicPriority;if(!InRange(p,pre?"PreemptionPriority":"SubPriority",fenzu,a.Value))throw Fail("优先级超出当前器件/分组允许范围。");tuple[pre?1:2]=a.Value;}
        v[jian]=string.Join(':',tuple);
    }
    private static bool KnownNewIrq(string family,string target)=>
        family is "STM32H7" or "STM32G4" && Regex.IsMatch(target,@"^FDCAN[1-3]_IT[01]_IRQn$")||
        family is "STM32F1" or "STM32F4" or "STM32G4" or "STM32H7" && Regex.IsMatch(target,@"^USART[1-2]_IRQn$");
    private sealed record Req(int Index,string Name){internal string Prefix=>"Dma."+Name+"."+Index+".";}
    private static List<Req> Requests(Dictionary<string,string> v)
    {
        var n=Count(v,"Dma.RequestsNb",512);var liebiao=new List<Req>();var mingchengJi=new HashSet<string>();var tongluJi=new HashSet<string>();
        for(int xunhuanSuoyin=0;xunhuanSuoyin<n;xunhuanSuoyin++){
            var mingcheng=v.GetValueOrDefault("Dma.Request"+xunhuanSuoyin,"");var r=new Req(xunhuanSuoyin,mingcheng);
            if(!Regex.IsMatch(mingcheng,@"^[A-Za-z0-9_]+$")||!mingchengJi.Add(mingcheng)||!v.TryGetValue(r.Prefix+"Instance",out var tonglu)||!tongluJi.Add(tonglu))throw Fail("已有 DMA 索引/通道不完整或重复，未改写。");
            liebiao.Add(r);
        }
        foreach(var k in v.Keys.Where(k=>k.StartsWith("Dma.",StringComparison.Ordinal))){
            var m=Regex.Match(k,@"^Dma\.([^.]+)\.(\d+)\.");if(m.Success&&!liebiao.Any(r=>k.StartsWith(r.Prefix,StringComparison.Ordinal)))throw Fail("存在未登记的 DMA 路由记录。");
            m=Regex.Match(k,@"^Dma\.Request(\d+)$");if(m.Success&&(!int.TryParse(m.Groups[1].Value,out var i)||i<0||i>=n))throw Fail("存在未登记的 DMA 请求索引。");
        }
        return liebiao;
    }

    private static bool? DeviceFlag(Stm32OfficialDevice dev,string token)
    {
        if(token=="true"||token=="false")return token=="true";
        if(Regex.IsMatch(token,@"^DIE[0-9A-F]+$"))return dev.Properties.TryGetValue("Die",out var d)?d==token:null;
        if(Regex.IsMatch(token,@"^STM32[A-Z]\d$"))return dev.Entry.Family==token;
        return null;
    }
    private static bool? Eval(Stm32OfficialDevice dev,string expr,HashSet<string>? yes=null,Func<string,string?>? read=null)=>
        Stm32PeripheralParameters.Evaluate(expr,read??(_=>null),token=>yes?.Contains(token)==true?true:DeviceFlag(dev,token));
    private static List<Stm32OfficialParameter> Applicable(Stm32OfficialDevice dev,Stm32OfficialIpProfile p,string name,HashSet<string>? flags=null,Func<string,string?>? read=null)
    {
        var dingyiJi=p.Parameters.Where(d=>d.Name==name).Select(d=>(P:d,Match:d.Conditions.Count==0?(bool?)true:Eval(dev,string.Join("&",d.Conditions.Select(c=>"("+c+")")),flags,read))).ToArray();
        var specific=dingyiJi.Where(x=>x.Match==true&&x.P.Conditions.Count>0).Select(x=>x.P).ToList();
        if(specific.Count>0)return specific;
        return dingyiJi.Any(x=>x.Match==null)?[]:dingyiJi.Where(x=>x.Match==true).Select(x=>x.P).ToList();
    }
    private sealed record DeviceSignals(Dictionary<string,HashSet<string>> Pins);
    private static readonly ConditionalWeakTable<Stm32OfficialDevice,DeviceSignals> PhysicalSignalCache=new();
    private static Dictionary<string,HashSet<string>> PhysicalSignals(Stm32OfficialDevice dev)=>PhysicalSignalCache.GetValue(dev,d=>new(d.Pins.GroupBy(p=>p.Name,StringComparer.Ordinal).ToDictionary(g=>g.Key,g=>g.SelectMany(p=>p.Signals).Select(sig=>sig.Name).ToHashSet(StringComparer.Ordinal),StringComparer.Ordinal))).Pins;
    private sealed record ModeIndex(ILookup<string,XElement> Modes);
    private static readonly ConditionalWeakTable<XElement,ModeIndex> ModeCache=new();
    private static IEnumerable<XElement> Modes(XElement root,string name)=>ModeCache.GetValue(root,r=>new(r.Descendants().Where(e=>e.Name.LocalName=="Mode").ToLookup(e=>A(e,"Name"),StringComparer.Ordinal))).Modes[name];

    // Build positive evidence from active pins/modes and the exact IP's semaphore declarations.
    // Unsupported symbols remain unknown, not false; we never activate a mode from a mere name.
    private static HashSet<string> RequestFlags(Stm32OfficialDatabase db,Stm32OfficialDevice dev,Dictionary<string,string> v,string owner,string req)
    {
        var flags=new HashSet<string>(StringComparer.Ordinal);var p=Profile(db,dev,owner);
        if(owner=="ADC1"&&req=="ADC1"&&Stm32NativeAdc.Supports(dev,p.Ip)){
            var adcYinjiaojihe=PhysicalSignals(dev);
            var huodongXiang=Pins(v).Where(q=>q.Signal.StartsWith("ADC1_",StringComparison.Ordinal)&&adcYinjiaojihe.TryGetValue(q.Pin,out var mingchengJi)&&mingchengJi.Contains(q.Signal)).ToArray();
            if(huodongXiang.Length!=1||huodongXiang[0].Signal!="ADC1_"+huodongXiang[0].Mode||!Stm32NativeAdc.RecordedSingle(p,huodongXiang[0].Mode,v)||Ips(v).Any(i=>Regex.IsMatch(i,@"^ADC[2-9]\d*$")))throw Fail("ADC DMA 需要独立的单端单通道 ADC1 常规转换。");
            flags.Add("TEMP_ADC1_REQUEST_SEM");flags.Add("TEMP_ADC1_IP_SEM");return flags;
        }
        var r=Regex.Match(req,@"^((?:USART|UART|LPUART|I2C|SPI)\d+)_(RX|TX)$");
        if(!r.Success||r.Groups[1].Value!=owner)throw Fail("此 DMA 请求的功能模式规则尚未独立核验。");
        var wuliXiang=PhysicalSignals(dev);var yinjiaoJi=Pins(v).Where(x=>x.Signal.StartsWith(owner+"_",StringComparison.Ordinal)&&wuliXiang.TryGetValue(x.Pin,out var yizhiXiang)&&yizhiXiang.Contains(x.Signal)).ToArray();
        bool serial=owner.StartsWith("USART")||owner.StartsWith("UART")||owner.StartsWith("LPUART");
        var moshiJi=yinjiaoJi.Select(q=>q.Mode).Where(m=>m.Length>0).Distinct().ToArray();
        if(moshiJi.Length!=1)throw Fail("DMA 需要一个明确且完整的外设工作模式。");
        var yixuanzeXiang=moshiJi[0];
        bool? ModeCondition(string expr)
        {
            if(owner.StartsWith("SPI")&&expr=="!I2S$IpNumber_Used"){
                var qitaXiang="I2S"+owner[3..];
                return !Ips(v).Contains(qitaXiang)&&!Pins(v).Any(q=>q.Signal.StartsWith(qitaXiang+"_",StringComparison.Ordinal));
            }
            return Eval(dev,expr);
        }
        var moshi=Modes(Schema(p),yixuanzeXiang).Where(e=>!e.Descendants().Any(q=>q.Name.LocalName=="Mode")).ToList();
        if(moshi.Count!=1||moshi[0].AncestorsAndSelf().Any(e=>A(e,"RemoveCondition").Length>0&&ModeCondition(A(e,"RemoveCondition"))!=false||Children(e,"Condition").Any(c=>ModeCondition(A(c,"Expression"))!=true)))throw Fail("当前模式或其器件条件未确认。");
        var yijianXiang=yinjiaoJi.Select(q=>q.Signal[(owner.Length+1)..]).ToHashSet(StringComparer.Ordinal);
        bool? sfjyxhjh(XElement n)
        {
            if(n.Name.LocalName=="Signal")return yijianXiang.Contains(A(n,"Name"));
            if(n.Name.LocalName!="SignalLogicalOp")return null;
            var tests=n.Elements().Select(sfjyxhjh).ToArray();
            return A(n,"Name") switch{"AND"=>tests.Length>0&&tests.All(x=>x==true),"OR"=>tests.Any(x=>x==true),"XOR"=>tests.All(x=>x.HasValue)?tests.Count(x=>x==true)==1:null,_=>null};
        }
        var ops=Children(moshi[0],"SignalLogicalOp").ToArray();
        if(ops.Length==0||ops.Any(n=>sfjyxhjh(n)!=true))throw Fail("选中模式所需的实际引脚不完整。");
        foreach(var sem in Children(moshi[0],"Semaphore"))flags.Add(sem.Value.Trim().Replace("$IpInstance",owner,StringComparison.Ordinal));
        if(serial){
            if(yixuanzeXiang!="Asynchronous")throw Fail("此串口 DMA 仅支持已确认的异步模式。");
            var mulu=r.Groups[2].Value;
            if(!yijianXiang.Contains(mulu))throw Fail("该串口没有对应收发引脚。");
            if(v.ContainsKey(owner+".Mode.Ext")||v.ContainsKey(owner+".WordLength.Ext"))throw Fail("串口方向/字长受外部表达式约束。");
            string? moshiZhi=v.GetValueOrDefault(owner+".Mode");
            if(moshiZhi is not null&&!Regex.IsMatch(moshiZhi,@"^(?:UART_|USART_)?MODE_(?:TX_RX|"+mulu+")$"))throw Fail("串口数据方向不允许此请求。");
            flags.Add("S_"+owner+"_"+mulu);
            if(yijianXiang.Contains("TX")&&yijianXiang.Contains("RX")&&(moshiZhi is null||moshiZhi.EndsWith("_TX_RX")))flags.Add("S_"+owner+"_TX_RX");
            string? zi=v.GetValueOrDefault(owner+".WordLength");
            if(zi is not null&&zi is not("WORDLENGTH_8B" or "UART_WORDLENGTH_8B" or "USART_WORDLENGTH_8B"))throw Fail("该 UART 字长的数据对齐尚未核验。");
        }else if(owner.StartsWith("SPI")){
            // The actual RefParameter enumerations carry the word-width and semaphore mapping.
            var widths=p.Parameters.Where(x=>x.Name=="DataSize"&&x.Conditions.Count==0).Select(x=>x.DefaultValue).Distinct().ToArray();
            if(v.ContainsKey(owner+".DataSize.Ext"))throw Fail("不能推测外部表达式定义的 SPI 数据宽度。");
            var kuandu=v.GetValueOrDefault(owner+".DataSize")??(widths.Length==1?widths[0]:null);
            var pipeiJieguo=Regex.Match(kuandu??"", @"^SPI_DATASIZE_(\d+)BIT$");
            if(!pipeiJieguo.Success||!int.TryParse(pipeiJieguo.Groups[1].Value,out int weiJi)||weiJi<4||weiJi>8)throw Fail("当前 SPI 数据宽度的 DMA 联动尚未支持；限明确的 4–8 位模式。");
            if(!p.Parameters.Where(x=>x.Name=="DataSize").SelectMany(x=>x.Choices).Any(c=>c.Value==kuandu))throw Fail("SPI 数据宽度不在器件 XML 内。");
        }
        return flags;
    }
    private static IEnumerable<string> Lanes(Stm32OfficialDevice dev,Stm32OfficialIpProfile p,XElement root,string req,HashSet<string> flags)
    {
        var dingyiJi=Applicable(dev,p,"Instance");if(dingyiJi.Count!=1)throw Fail("此 DMA 通道数量与芯片 Die 条件无法匹配。");
        var xuanxiang=dingyiJi[0].Choices.Where(c=>Eval(dev,c.Condition,flags)==true).Select(c=>c.Value).ToArray();
        foreach(var yejiedian in Modes(root,req)){
            var chain=yejiedian.Ancestors().Where(e=>e.Name.LocalName=="Mode").ToArray();
            if(chain.Length==0||yejiedian.AncestorsAndSelf().Any(e=>Children(e,"Condition").Any(c=>Eval(dev,A(c,"Expression"),flags)!=true)||A(e,"RemoveCondition").Length>0&&Eval(dev,A(e,"RemoveCondition"),flags)!=false))continue;
            // An unrestricted ADC/timer leaf alone is not sufficient; request family validated before this routine.
            foreach(var pat in A(chain[0],"Name").Split(':')){
                if(xuanxiang.Contains(pat)){yield return pat;continue;}
                var m=Regex.Match(pat,@"^(DMA\d+_(?:Stream|Channel))\[(\d+)-(\d+)\]$");
                if(!m.Success||!int.TryParse(m.Groups[2].Value,out var a)||!int.TryParse(m.Groups[3].Value,out var b)||b-a>64)continue;
                for(int xunhuanSuoyin=a;xunhuanSuoyin<=b;xunhuanSuoyin++)if(xuanxiang.Contains(m.Groups[1].Value+xunhuanSuoyin))yield return m.Groups[1].Value+xunhuanSuoyin;
            }
        }
    }
    private static string[] Options(XElement definition,string key)=>Children(definition,"Parameter").Where(e=>A(e,"Name")==key).SelectMany(e=>Children(e,"PossibleValue")).Select(e=>e.Value.Trim()).ToArray();
    private static XElement Definition(XElement root,string request)=>Children(root,"RefMode").FirstOrDefault(e=>A(e,"Name")==request&&A(e,"BaseMode")=="DMA_Request")??throw Fail("该芯片的 DMA XML 未声明此请求。");
    private static string Owner(Dictionary<string,string> v,XElement def)
    {
        var huodongXiang=Ips(v);var owners=Options(def,"IpInstance").SelectMany(x=>x.Split(':',StringSplitOptions.RemoveEmptyEntries)).Where(huodongXiang.Contains).ToArray();
        if(owners.Length!=1)throw Fail("请求必须属于一个明确启用的外设实例。");return owners[0];
    }
    private static IReadOnlyList<Stm32OfficialChoice> DmaChoices(Stm32OfficialIpProfile p,XElement def,string name)
    {
        if(name is not("Mode" or "Priority" or "MemInc" or "PeriphInc"))return [];
        var dingyiJi=p.Parameters.Where(d=>d.Name==name&&d.Visible&&d.Conditions.Count==0).ToList();
        if(dingyiJi.Count!=1)return [];
        var yunxuXiang=Options(def,name);
        return dingyiJi[0].Choices.Where(c=>c.Condition.Length==0&&(yunxuXiang.Length==0||yunxuXiang.Contains(c.Value))).ToArray();
    }
    private static void CheckNoDmaDependencies(Dictionary<string,string> v,List<Req> requests)
    {
        // Until DMAMUX graph-level dependency tracking is implemented, preserve imported advanced
        // request-generator/event/sync routes as a unit. Another request may consume a lane event.
        foreach(var req in requests)
            if(v.GetValueOrDefault(req.Prefix+"SyncEnable","DISABLE")!="DISABLE"||v.GetValueOrDefault(req.Prefix+"SignalID","NONE")!="NONE"||
               v.GetValueOrDefault(req.Prefix+"EventEnable","DISABLE")!="DISABLE"||v.GetValueOrDefault(req.Prefix+"RequestGeneratorInstance","None")!="None")
                throw Fail("工程含未支持的 DMAMUX 同步/事件依赖，先保留现有路由。");
    }
    private static List<string> jxdmaly(Stm32OfficialDatabase db,Stm32OfficialDevice dev,Stm32OfficialIpProfile p,Dictionary<string,string> v,string target,string owner)
    {
        if(dev.Entry.Family is not("STM32F1" or "STM32F4" or "STM32G4" or "STM32H7"))throw Fail("此系列的路由持久化格式尚未核验。");
        var routes=Lanes(dev,p,Schema(p),target,RequestFlags(db,dev,v,owner,target)).Distinct().ToList();
        if(routes.Count==0)throw Fail("该器件/工作模式没有可验证的 DMA 通道。");
        return routes;
    }
    // Projection uses the same request, owner and field constraints as TryApply.
    // Only evaluate the selected schema row; no JVM, hardware, IO updates or speculative engine task.
    public static DmaView DescribeDma(Stm32OfficialDatabase db,Stm32OfficialDevice device,IReadOnlyDictionary<string,string> input,string target)
    {
        var v=new Dictionary<string,string>(input,StringComparer.Ordinal);var ziduanJi=new List<DmaField>();string tonglu="";bool allocated=false;
        var shuomingJi=new List<string>();var tongluJi=new List<string>();bool canAdd=false,canDelete=false;
        string? Can(Stm32OfficialAction a){
            try{Dma(db,device,new Dictionary<string,string>(v,StringComparer.Ordinal),a);return null;}
            catch(Exception ex)when(ex is InvalidDataException or IOException or XmlException or UnauthorizedAccessException or FormatException or OverflowException){return ex.Message;}
        }
        try{
            var liebiao=Requests(v);var req=liebiao.Find(r=>r.Name==target);allocated=req!=null;
            if(req!=null){
                tonglu=v.GetValueOrDefault(req.Prefix+"Instance","");var registered=v.GetValueOrDefault(req.Prefix+"RequestParameters","").Split(',',StringSplitOptions.RemoveEmptyEntries);
                // Keep every recorded field visible, even when the route or IP metadata can't be derived.
                foreach(var jian in registered.Where(k=>k!="Instance").Distinct())ziduanJi.Add(new(jian,jian,v.GetValueOrDefault(req.Prefix+jian,""),[],v.GetValueOrDefault(req.Prefix+jian,"")));
            }
            var p=Profile(db,device,"DMA");var def=Definition(Schema(p),target);var suoyouzhe=Owner(v,def);
            if(req is null){var wenti=Can(new(K.DmaAdd,target));canAdd=wenti is null;if(wenti is not null)shuomingJi.Add(wenti);}
            else{
                for(int xunhuanSuoyin=0;xunhuanSuoyin<ziduanJi.Count;xunhuanSuoyin++){
                    var hang=ziduanJi[xunhuanSuoyin];var canshu=p.Parameters.FirstOrDefault(d=>d.Name==hang.Name);
                    var xuanzeXiangJi=DmaChoices(p,def,hang.Name);if(suoyouzhe=="ADC1"&&hang.Name=="Mode")xuanzeXiangJi=[];
                    if(hang.Value.Length==0||!xuanzeXiangJi.Any(c=>c.Value==hang.Value))xuanzeXiangJi=[];
                    var biaoqianJi=p.Parameters.Where(d=>d.Name==hang.Name).SelectMany(d=>d.Choices).Where(c=>c.Value==hang.Value&&c.Label.Length>0).Select(c=>c.Label).Distinct().ToArray();
                    ziduanJi[xunhuanSuoyin]=hang with{Label=string.IsNullOrWhiteSpace(canshu?.Label)?hang.Name:canshu.Label,Choices=xuanzeXiangJi,DisplayValue=biaoqianJi.Length==1?biaoqianJi[0]:hang.Value};
                }
                if(tonglu.Length>0)tongluJi.Add(tonglu);
                try{
                    var resolved=jxdmaly(db,device,p,v,target,suoyouzhe);
                    if(!resolved.Contains(tonglu))throw Fail("已有 DMA 通道不符合当前模式约束。");
                    CheckNoDmaDependencies(v,liebiao);CheckAutoIrqRemoval(db,device,v,tonglu);canDelete=true;
                    var occupied=liebiao.Where(r=>r!=req).Select(r=>v[r.Prefix+"Instance"]).ToHashSet();
                    foreach(var xiayiXiang in resolved.Where(x=>x!=tonglu&&!occupied.Contains(x))){
                        try{_ = jczdirqpzyy(db,device,v,xiayiXiang);tongluJi.Add(xiayiXiang);}catch(InvalidDataException){}
                    }
                }catch(InvalidDataException ex){shuomingJi.Add(ex.Message);}
            }
        }catch(Exception ex)when(ex is InvalidDataException or IOException or XmlException or UnauthorizedAccessException or FormatException or OverflowException){shuomingJi.Add(ex.Message);}
        return new(allocated,tonglu,canAdd,canDelete,tongluJi,ziduanJi,string.Join("；",shuomingJi.Distinct()));
    }
    private static void Dma(Stm32OfficialDatabase db,Stm32OfficialDevice dev,Dictionary<string,string> v,Stm32OfficialAction a)
    {
        var p=Profile(db,dev,"DMA");var gen=Schema(p);var liebiao=Requests(v);var req=liebiao.Find(r=>r.Name==a.Target);
        var dingyi=Definition(gen,a.Target);
        string[] RefOptions(string key)=>Options(dingyi,key);
        var suoyouzhe=Owner(v,dingyi);
        if(a.Kind==K.DmaParameter){
            if(req is null)throw Fail("请先添加此 DMA 请求。");
            if(a.Extra.Length>0&&a.Extra!=v.GetValueOrDefault(req.Prefix+"Instance"))throw Fail("参数指定的通道与实际分配不符。");
            if(a.Name is not("Mode" or "Priority" or "MemInc" or "PeriphInc"))throw Fail("该字段与其他路由/控制位关联，暂不支持独立编辑。");
            var shijiZhi=v.GetValueOrDefault(req.Prefix+"RequestParameters","").Split(',');
            if(!shijiZhi.Contains(a.Name)||!v.ContainsKey(req.Prefix+a.Name))throw Fail("该配置尚未注册此参数。");
            if(suoyouzhe=="ADC1"&&a.Name=="Mode")throw Fail("ADC 连续转换与 DMA 循环的关联约束尚未支持。");
            if(!DmaChoices(p,dingyi,a.Name).Any(c=>c.Value==a.Value))throw Fail("该芯片/请求不允许该 DMA 参数值。");
            v[req.Prefix+a.Name]=a.Value;return;
        }
        var tongluJi=jxdmaly(db,dev,p,v,a.Target,suoyouzhe);
        var jiuXiang=req==null?"":v[req.Prefix+"Instance"];if(jiuXiang.Length!=0&&!tongluJi.Contains(jiuXiang))throw Fail("已有 DMA 通道不符合当前模式约束。");
        var yishiyongXiang=liebiao.Where(r=>r!=req).Select(r=>v[r.Prefix+"Instance"]).ToHashSet();
        var tonglu=a.Kind==K.DmaFlow?a.Name:tongluJi.FirstOrDefault(l=>!yishiyongXiang.Contains(l))??"";
        if(a.Kind==K.DmaDelete){
            if(req is null)throw Fail("DMA 请求不存在。");
            CheckNoDmaDependencies(v,liebiao);yczdirq(db,dev,v,jiuXiang);
            foreach(var q in liebiao.Skip(req.Index)){
                var pairs=v.Where(k=>k.Key.StartsWith(q.Prefix,StringComparison.Ordinal)).ToArray();
                foreach(var kv in pairs)v.Remove(kv.Key);
                v.Remove("Dma.Request"+q.Index);
                if(q==req)continue;
                var dst=new Req(q.Index-1,q.Name);v["Dma.Request"+dst.Index]=dst.Name;foreach(var kv in pairs)v[dst.Prefix+kv.Key[q.Prefix.Length..]]=kv.Value;
            }
            v["Dma.RequestsNb"]=(liebiao.Count-1).ToString();return;
        }
        if(a.Kind==K.DmaAdd&&req is not null)return;
        if(!tongluJi.Contains(tonglu)||yishiyongXiang.Contains(tonglu))throw Fail("DMA 通道无效或已被占用。");
        if(a.Kind==K.DmaFlow){
            if(req is null)throw Fail("请先添加请求。");if(jiuXiang==tonglu)return;
            CheckNoDmaDependencies(v,liebiao);
            yczdirq(db,dev,v,jiuXiang);yyzdirq(db,dev,v,tonglu);v[req.Prefix+"Instance"]=tonglu;return;
        }

        var fuji=Children(gen,"RefMode").FirstOrDefault(e=>A(e,"Name")=="DMA_Request")??throw Fail("缺少 DMA_Request 基模式。");
        var jianJi=Children(fuji,"Parameter").Select(e=>A(e,"Name")).ToList();
        var persisted=new List<string>();var ziduanJi=new Dictionary<string,string>(StringComparer.Ordinal);
        foreach(var jian in jianJi){
            if(jian is "Request" or "DMA_Handle" or "Channel" or "RequestGeneratorInstance")continue; // driver helper / DMAMUX request are derived, not persisted in the reference IOC.
            if(jian is "FIFOThreshold" or "MemBurst" or "PeriphBurst"){
                if(ziduanJi.GetValueOrDefault("FIFOMode")!="DMA_FIFOMODE_DISABLE")throw Fail("未知的 FIFO/Burst 组合。");continue;}
            if(jian is not("Instance" or "Direction" or "PeriphInc" or "MemInc" or "PeriphDataAlignment" or "MemDataAlignment" or "Mode" or "Priority" or "FIFOMode" or "SignalID" or "Polarity" or "RequestNumber" or "SyncSignalID" or "SyncPolarity" or "SyncEnable" or "EventEnable" or "SyncRequestNumber"))throw Fail("该 DMA 代际使用尚未验证的参数："+jian);
            string zhi;
            if(jian=="Instance")zhi=tonglu;
            else{
                var dingyiJi=suoyouzhe=="ADC1"&&jian is ("PeriphDataAlignment" or "MemDataAlignment")
                    ?Applicable(dev,p,jian,RequestFlags(db,dev,v,suoyouzhe,a.Target)).Where(d=>d.Visible).ToList()
                    :p.Parameters.Where(d=>d.Name==jian&&d.Visible&&(jian=="SyncPolarity"?d.Conditions.SequenceEqual(["SyncEnable=DISABLE"]):d.Conditions.Count==0)).ToList();
                if(dingyiJi.Count!=1)throw Fail("无法唯一确定该 UART 的 DMA 默认值："+jian);
                var xuanzeXiangJi=RefOptions(jian);zhi=xuanzeXiangJi.Length==1?xuanzeXiangJi[0]:dingyiJi[0].DefaultValue;
                if(zhi.Length==0||zhi=="null"||(xuanzeXiangJi.Length>0&&!xuanzeXiangJi.Contains(zhi))||(dingyiJi[0].Choices.Count>0&&!dingyiJi[0].Choices.Any(c=>c.Value==zhi&&string.IsNullOrEmpty(c.Condition))))throw Fail("无法安全使用 DMA 默认项："+jian);
            }
            ziduanJi[jian]=zhi;persisted.Add(jian);
        }
        string alignment=suoyouzhe=="ADC1"?"HALFWORD":"BYTE";
        if(ziduanJi.GetValueOrDefault("SyncEnable","DISABLE")!="DISABLE"||ziduanJi.GetValueOrDefault("MemDataAlignment")!="DMA_MDATAALIGN_"+alignment||ziduanJi.GetValueOrDefault("PeriphDataAlignment")!="DMA_PDATAALIGN_"+alignment)throw Fail("该请求的默认对齐或同步规则未验证。");
        var tiaomu=new Req(liebiao.Count,a.Target);ziduanJi["RequestParameters"]=string.Join(',',persisted);
        foreach(var kv in ziduanJi)v[tiaomu.Prefix+kv.Key]=kv.Value;
        v["Dma.Request"+tiaomu.Index]=tiaomu.Name;v["Dma.RequestsNb"]=(liebiao.Count+1).ToString();
        if(!Ips(v).Contains("DMA")){
            int n=Count(v,"Mcu.IPNb");if(v.ContainsKey("Mcu.IP"+n))throw Fail("已有未登记的 MCU 实例，不能覆盖。");
            v["Mcu.IP"+n]="DMA";v["Mcu.IPNb"]=(n+1).ToString();
        }
        yyzdirq(db,dev,v,tonglu);
    }
    // Shapes verified against generated F103 (8 fields) and H743/F1 (9 fields) IOC records.
    // No unknown flags are inferred from core exception rows or overwritten on imported vectors.
    private static string? DefaultDmaIrq(Stm32OfficialDatabase db,Stm32OfficialDevice dev,Dictionary<string,string> v,string lane)
    {
        if(v.GetValueOrDefault("NVIC.ForceEnableDMAVector")=="false")return null;
        var p=Profile(db,dev,"NVIC");var fenzu=v.GetValueOrDefault("NVIC.PriorityGroup","");
        if(v.GetValueOrDefault("NVIC.ForceEnableDMAVector")!="true"||!InRange(p,"PreemptionPriority",fenzu,"0")||!InRange(p,"SubPriority",fenzu,"0")||Rtos(Ips(v)))throw Fail("无法识别当前 DMA 中断策略，未自动写入。");
        var zhongduanQingqiu=Irq(p,lane+"_IRQn");if(!zhongduanQingqiu[1].Split(',').Any(x=>x is "DMA" or "DMAL0")||zhongduanQingqiu[2]!="DMA")throw Fail("缺少当前 DMA 流的独立中断映射。");
        var baseKey=v.GetValueOrDefault("NVIC.HardFault_IRQn");
        var changdu=baseKey is null?0:Tuple(baseKey).Length;
        if(dev.Entry.Family=="STM32F1"&&changdu==8)return "true:0:0:false:false:true:false:true";
        if(dev.Entry.Family is "STM32F1" or "STM32F4" or "STM32G4" or "STM32H7"&&baseKey=="true:0:0:false:false:true:false:false:false")return "true:0:0:false:false:true:false:true:true";
        throw Fail("该芯片的 DMA 中断记录格式尚未核验。");
    }
    private static string? jczdirqpzyy(Stm32OfficialDatabase db,Stm32OfficialDevice dev,Dictionary<string,string> v,string lane)
    {
        var s=DefaultDmaIrq(db,dev,v,lane);if(s is null){
            if(v.ContainsKey("NVIC."+lane+"_IRQn"))throw Fail("所选通道已有独立 IRQ 设置，不能继承。");
            return null;
        }
        if(v.TryGetValue("NVIC."+lane+"_IRQn",out var jiuXiang)&&jiuXiang!=s)throw Fail("所选通道已有自定义中断设置，不能覆盖。");return s;
    }
    private static void yyzdirq(Stm32OfficialDatabase db,Stm32OfficialDevice dev,Dictionary<string,string> v,string lane)
    {
        var s=jczdirqpzyy(db,dev,v,lane);if(s is not null)v["NVIC."+lane+"_IRQn"]=s;
    }
    private static void CheckAutoIrqRemoval(Stm32OfficialDatabase db,Stm32OfficialDevice dev,Dictionary<string,string> v,string lane)
    {
        if(v.TryGetValue("NVIC."+lane+"_IRQn",out var jiuXiang)&&DefaultDmaIrq(db,dev,v,lane)!=jiuXiang)throw Fail("原通道含自定义中断参数，请先处理，不能静默删除。");
    }
    private static void yczdirq(Stm32OfficialDatabase db,Stm32OfficialDevice dev,Dictionary<string,string> v,string lane)
    {
        CheckAutoIrqRemoval(db,dev,v,lane);v.Remove("NVIC."+lane+"_IRQn");
    }
}
