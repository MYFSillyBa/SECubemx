using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace ESP32CubeMX.Core;

/// <summary>Three-valued interpretation of the installed IP mode tree. Unknown grammar, resources,
/// or conditional signal sets are not silently accepted. Clock-only existence semantics are never
/// used for a bare peripheral activity flag.</summary>
public static class Stm32NativeModeRules
{
    private static readonly StringComparer Eq=StringComparer.OrdinalIgnoreCase;
    private static string A(XElement e,string name)=>(string?)e.Attribute(name)??"";
    private static bool K(XElement e,string name)=>e.Name.LocalName==name;
    private static IEnumerable<XElement> LeafModes(XContainer x,string mode)=>x.Descendants()
        .Where(e=>K(e,"Mode")&&Eq.Equals(A(e,"Name"),mode)&&!e.Descendants().Any(d=>K(d,"Mode")));
    private static readonly HashSet<string> SpiProfiles=new(StringComparer.Ordinal)
        {"spi2_v1_4_Cube","spi2s1_v2_2_Cube","spi2s2_v1_1_Cube","spi2s1_v3_5_Cube","spi2s1_v3_1_Cube","spi2s1_v3_3_Cube"};
    private static readonly HashSet<string> UsartProfiles=new(StringComparer.Ordinal)
        {"sci2_v1_1_Cube","sci2_v1_2_Cube","sci3_v2_0_Cube","sci3_v2_1_Cube","sci3_v1_1_Cube"};
    private static readonly string[] SpiModes=["Full_Duplex_Master","Full_Duplex_Slave",
        "Simplex_Bidirectional_Master","Simplex_Bidirectional_Slave","RX_Only_Simplex_Unidirect_Master",
        "RX_Only_Simplex_Unidirect_Slave","TX_Only_Simplex_Unidirect_Master","TX_Only_Simplex_Unidirect_Slave"];
    internal static IReadOnlyList<string> ExpandedModes(Stm32OfficialIp ip)=>ip.Name switch{
        "SPI" when SpiProfiles.Contains(ip.Version)=>SpiModes,
        "USART" when UsartProfiles.Contains(ip.Version)=>["Asynchronous","Synchronous","Half_duplex(single_wire_mode)"],
        "CAN" when ip.Version is "bxcan1_v1_1_Cube" or "bxcan1_v1_1_F1_Cube" or "bxcan1_v1_1_F7_Cube"=>["CAN_Activate"],
        _=>[]
    };

    internal static bool? Evaluate(Stm32OfficialDevice device,Stm32OfficialIp ip,IReadOnlySet<string> active,
        IReadOnlyDictionary<string,string> pins,string expression)
    {
        if(expression.Length>4096)return null;
        string shuzi=Regex.Match(ip.Instance,@"\d+$").Value;
        string? Value(string key)=>key switch{"$IpInstance"=>ip.Instance,"$IpNumber" or "$Index"=>shuzi.Length>0?shuzi:null,_=>null};
        bool Present(string instance)=>active.Contains(instance)||pins.Any(p=>p.Value.StartsWith(instance+"_",StringComparison.OrdinalIgnoreCase)||
            p.Key.StartsWith("VP_"+instance+"_",StringComparison.OrdinalIgnoreCase));
        bool? Flag(string raw)
        {
            if(Eq.Equals(raw,"true"))return true;
            if(Eq.Equals(raw,"false"))return false;
            if(raw.Contains("$IpNumber",StringComparison.Ordinal)&&shuzi.Length==0)return null;
            var lingpai=raw.Replace("$IpNumber",shuzi,StringComparison.Ordinal).Replace("$IpInstance",ip.Instance,StringComparison.Ordinal);
            if(lingpai.Contains('$'))return null;
            // The SPI parent condition is explicitly the competing I2S activation, not hardware existence.
            if(Regex.IsMatch(lingpai,@"^I2S\d+_Used$"))return Present(lingpai[..^5]);
            if(lingpai=="S_LPBAM_CONF")return false; // native editable context rejects LPBAM
            if(lingpai.StartsWith("STM32",StringComparison.OrdinalIgnoreCase)||lingpai.EndsWith("_Exist",StringComparison.OrdinalIgnoreCase)||
                Regex.IsMatch(lingpai,@"^DIE[0-9A-F]+$",RegexOptions.IgnoreCase)||lingpai=="S_SINGLE_CORE")
                return Stm32OfficialDatabase.ResolveClockConditionToken(lingpai,device,null);
            // Other activation semaphores, arbitrary parameter actions and context locks need a complete
            // contribution index; absence from the snapshot alone does not prove false.
            return null;
        }
        return Stm32NativeClock.Expression(expression,Value,Flag);
    }

    internal static XElement SelectLeaf(XDocument document,string mode,Func<string,bool?> predicate)
    {
        var keyongXiang=new List<XElement>();bool uncertain=false;
        foreach(var yejiedian in LeafModes(document,mode))
        {
            bool? eligible=true;
            void Combine(bool? value){if(value==false)eligible=false;else if(value==null&&eligible!=false)eligible=null;}
            foreach(var suoyouzhe in yejiedian.AncestorsAndSelf().Where(e=>K(e,"Mode")||K(e,"ModeLogicOperator")||K(e,"IP")))
            {
                if(A(suoyouzhe,"RemoveCondition") is {Length:>0} remove)Combine(!predicate(remove));
                if(A(suoyouzhe,"Condition") is {Length:>0} condition)Combine(predicate(condition));
                foreach(var c in suoyouzhe.Elements().Where(e=>K(e,"Condition")||K(e,"RemoveCondition")))
                {
                    string expression=A(c,"Expression");
                    if(expression.Length==0)Combine(null);
                    else Combine(K(c,"RemoveCondition")?!predicate(expression):predicate(expression));
                }
            }
            if(eligible==true)keyongXiang.Add(yejiedian);
            else if(eligible==null)uncertain=true;
        }
        if(keyongXiang.Count!=1||uncertain)throw new InvalidDataException("原生模式条件无法唯一证明（含不支持的约束或不满足条件）："+mode);
        return keyongXiang[0];
    }

    internal static string[] MandatorySignals(XElement leaf)
    {
        var mingchengJi=new List<string>();
        void Walk(XElement node)
        {
            if(A(node,"Condition").Length>0||A(node,"RemoveCondition").Length>0)throw new InvalidDataException("未证明的信号条件。");
            if(K(node,"SignalLogicalOp")&&A(node,"Name")=="AND")
            {foreach(var ziji in node.Elements())Walk(ziji);return;}
            if(K(node,"Signal")&&!node.HasElements&&A(node,"Name").Length>0){mingchengJi.Add(A(node,"Name"));return;}
            throw new InvalidDataException("未证明的信号逻辑树节点："+node.Name.LocalName+"/"+A(node,"Name"));
        }
        var ops=leaf.Elements().Where(e=>K(e,"SignalLogicalOp")).ToArray();
        if(ops.Length!=1)throw new InvalidDataException("模式未定义唯一信号逻辑树。");
        Walk(ops[0]);
        if(mingchengJi.Count==0||mingchengJi.Distinct(Eq).Count()!=mingchengJi.Count)throw new InvalidDataException("模式必需信号缺失或重复。");
        return mingchengJi.ToArray();
    }

    // Only fields witnessed in actual IOC and with explicitly fixed single XML definitions.
    // No inferred preference, enum default, virtual control, or multi-value option is written.
    public static IReadOnlyDictionary<string,string> FixedSettings(Stm32OfficialIpProfile profile,string mode)
    {
        var qingqiuZhi=profile.Ip.Name switch{
            "SPI" when SpiProfiles.Contains(profile.Ip.Version)&&SpiModes.Contains(mode,Eq)=>new[]{"VirtualType","Mode","Direction"},
            "USART" when UsartProfiles.Contains(profile.Ip.Version)&&ExpandedModes(profile.Ip).Contains(mode,Eq)=>new[]{"VirtualMode"},
            _=>Array.Empty<string>()};
        var jieguo=new Dictionary<string,string>(Eq);if(qingqiuZhi.Length==0)return jieguo;
        var dingyiJi=Stm32NativeAuxiliary.Schema(profile).Elements().Where(e=>K(e,"RefMode")&&Eq.Equals(A(e,"Name"),mode)).ToArray();
        if(dingyiJi.Length==0)throw new InvalidDataException("模式固定参数无法证明："+mode);
        foreach(var ziduan in qingqiuZhi)
        {
            var zhiJi=new HashSet<string>(Eq);
            foreach(var dingyi in dingyiJi)
            {
                var hangJi=dingyi.Elements().Where(e=>K(e,"Parameter")&&A(e,"Name")==ziduan).ToArray();
                if(hangJi.Length!=1||hangJi[0].Attributes().Any(a=>a.Name.LocalName!="Name")||
                    hangJi[0].Elements().Count()!=1||!K(hangJi[0].Elements().Single(),"PossibleValue")||
                    hangJi[0].Elements().Single().HasAttributes||hangJi[0].Elements().Single().HasElements)
                    throw new InvalidDataException("模式固定参数不明确："+ziduan);
                string zhi=hangJi[0].Elements().Single().Value.Trim();
                if(zhi.Length==0)throw new InvalidDataException("模式固定参数为空："+ziduan);
                zhiJi.Add(zhi);
            }
            // Conditional duplicate RefModes can be left unresolved only if the fixed field
            // is identical in every variant. A differing variant remains unsupported.
            if(zhiJi.Count!=1)throw new InvalidDataException("模式固定参数在分支之间不一致："+ziduan);
            jieguo[ziduan]=zhiJi.Single();
        }

        return jieguo;
    }

    // An explicit IOMode on the selected mode's signal takes precedence over the generic
    // peripheral GPIO projection (notably F1 SPI input pins and G4 slave MISO).
    public static Stm32PinChoice ResolveGpioChoice(Stm32OfficialDatabase db,Stm32OfficialDevice device,
        Stm32PinChoice choice,string? mode)
    {
        if(string.IsNullOrEmpty(mode)||choice.GpioMode.Length>0)return choice;
        var ip=device.Peripherals.Where(i=>choice.Value.StartsWith(i.Instance+"_",StringComparison.OrdinalIgnoreCase))
            .OrderByDescending(i=>i.Instance.Length).FirstOrDefault();
        if(ip is null||!ExpandedModes(ip).Contains(mode,Eq))return choice;
        var peizhiZiliao=db.LoadProfile(ip);
        var gen=Stm32NativeAuxiliary.Schema(peizhiZiliao);
        string local=choice.Value[(ip.Instance.Length+1)..];
        var xuanxiang=LeafModes(gen,mode).SelectMany(l=>l.Descendants().Where(e=>K(e,"Signal")&&Eq.Equals(A(e,"Name"),local)))
            .Select(e=>A(e,"IOMode")).Distinct(Eq).ToArray();
        return xuanxiang.Length==1&&xuanxiang[0].Length>0?choice with{GpioMode=xuanxiang[0]}:choice;
    }
    // F1 multiplexing changes entire peripheral remap groups, not independent AF numbers.
    // Until a non-default remap's complete SYS/serialisation rules are implemented, only the XML
    // default remap is accepted for new assignments. Existing imported projects remain untouched.
    private static readonly BoundedCache<string,Dictionary<string,HashSet<string>>> F1Defaults=new(64,StringComparer.OrdinalIgnoreCase);
    public static bool IsDefaultF1Route(Stm32OfficialDatabase db,Stm32OfficialDevice device,string pad,string signal)
    {
        if(device.Entry.Family!="STM32F1"||signal.StartsWith("GPIO_",StringComparison.Ordinal))return true;
        var ip=device.Peripherals.FirstOrDefault(p=>p.Name=="GPIO");
        if(ip is null)return false;
        var peizhiZiliao=db.LoadProfile(ip);
        var mappings=F1Defaults.GetOrAdd(peizhiZiliao.SourceFile,_=>{
            var yingshe=new Dictionary<string,HashSet<string>>(Eq);
            foreach(var tiaomu in Stm32NativeAuxiliary.Schema(peizhiZiliao).Descendants().Where(e=>K(e,"PinSignal")))
            {
                var blocks=tiaomu.Elements().Where(e=>K(e,"RemapBlock")).ToArray();
                if(blocks.Length==0)continue;
                string mingcheng=A(tiaomu,"Name"),yinjiao=A(tiaomu.Parent!,"Name");
                if(!yingshe.TryGetValue(mingcheng,out var yunxuXiang))yingshe[mingcheng]=yunxuXiang=new(Eq);
                if(blocks.Any(b=>Eq.Equals(A(b,"DefaultRemap"),"true"))){string wuliYinjiao=Regex.Match(yinjiao,@"^P[A-Z]+\d+",RegexOptions.IgnoreCase).Value;if(wuliYinjiao.Length>0)yunxuXiang.Add(wuliYinjiao);}
            }
            return yingshe;
        });
        if(!mappings.TryGetValue(signal,out var permitted))return true;
        string wuliXiang=Regex.Match(pad,@"^P[A-Z]+\d+",RegexOptions.IgnoreCase).Value;
        return wuliXiang.Length>0&&permitted.Contains(wuliXiang);
    }

}