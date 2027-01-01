using System.Globalization;
using System.Text.RegularExpressions;

namespace ESP32CubeMX.Core;

// Display projection only. The project actions keep real CubeMX identifiers, never the translated labels.
public sealed record Stm32PeripheralField(Stm32OfficialParameter Parameter, string Value, bool Editable,
    bool Recorded, string Reason, IReadOnlyList<Stm32OfficialChoice> Choices);

public static class Stm32PeripheralParameters
{
    private static readonly StringComparer CI = StringComparer.OrdinalIgnoreCase;
    public static IReadOnlyList<Stm32PeripheralField> Project(Stm32OfficialDevice device, Stm32OfficialIpProfile profile,
            IReadOnlyList<string> modes, IReadOnlyDictionary<string,string> ioc, IEnumerable<Stm32OfficialAction> actions)
    {
        if(Stm32NativeAdc.Project(device,profile,modes,ioc) is {} moshuZhuanhuan)return moshuZhuanhuan;
        var fixedValues=new Dictionary<string,string>(CI);
        bool fixedKnown=true;
        try{
            foreach(var m in modes)foreach(var (mingcheng,zhi) in Stm32NativeModeRules.FixedSettings(profile,m))
            {
                if(fixedValues.TryGetValue(mingcheng,out var jiuXiang)&&jiuXiang!=zhi)fixedKnown=false;
                fixedValues[mingcheng]=zhi;
            }
        }catch(InvalidDataException){fixedKnown=false;}
        var qianzhui=profile.Ip.Instance+".";
        var recorded=new Dictionary<string,string>(CI);
        foreach(var item in ioc.Where(x=>x.Key.StartsWith(qianzhui,StringComparison.OrdinalIgnoreCase)&&!x.Key.EndsWith(".Ext",StringComparison.OrdinalIgnoreCase)))
            recorded[item.Key[qianzhui.Length..]]=item.Value;
        foreach(var item in ioc.Where(x=>x.Key.StartsWith(qianzhui,StringComparison.OrdinalIgnoreCase)&&x.Key.EndsWith(".Ext",StringComparison.OrdinalIgnoreCase)))
            recorded.TryAdd(item.Key[qianzhui.Length..^4],item.Value);
        foreach(var a in actions.Where(a=>a.Kind==Stm32OfficialActionKind.IpParameter&&CI.Equals(a.Target,profile.Ip.Instance)))
            recorded[a.Name]=a.Value;
        var mingchengJi=new HashSet<string>(CI); var yijianXiang=new HashSet<string>(CI);
        var definitions=profile.Modes.GroupBy(x=>x.Name,CI).ToDictionary(g=>g.Key,g=>g.ToList(),CI);
        void Inherit(string? mode)
        {
            if(string.IsNullOrEmpty(mode)||!yijianXiang.Add(mode)||!definitions.TryGetValue(mode,out var defs))return;
            foreach(var m in defs){mingchengJi.UnionWith(m.Parameters);Inherit(m.BaseMode);}
        }
        foreach(var moshi in modes)Inherit(moshi);
        var morenZhijihe=profile.Parameters.Where(p=>p.Conditions.Count==0&&!string.IsNullOrWhiteSpace(p.DefaultValue))
            .GroupBy(p=>p.Name,CI).Where(g=>g.Select(x=>x.DefaultValue).Distinct().Count()==1)
            .ToDictionary(g=>g.Key,g=>g.First().DefaultValue,CI);
        var suoyin=Regex.Match(profile.Ip.Instance,@"\d+$").Value;
        string? Value(string key)=>key=="$Index" ? suoyin.Length==0?null:suoyin :
            recorded.GetValueOrDefault(key)??morenZhijihe.GetValueOrDefault(key)??device.Properties.GetValueOrDefault(key);
        // Confirm the single selected SPI mode contributes the master semaphore in every
        // corresponding XML leaf. Missing/mixed evidence does not prove a role false.
        bool? provedSpiMaster=null;
        bool IsSpiMaster()
        {
            if(provedSpiMaster.HasValue)return provedSpiMaster.Value;
            if(profile.Ip.Name!="SPI" || profile.Ip.Instance!="SPI1" || modes.Count!=1 || modes[0]!="Full_Duplex_Master" ||
                device.Entry.ReferenceName is not ("STM32G474RETx" or "STM32G071RBTx" or "STM32L476RGTx") ||
                recorded.GetValueOrDefault("Mode") is not (null or "SPI_MODE_MASTER") ||
                recorded.GetValueOrDefault("Direction") is not (null or "SPI_DIRECTION_2LINES"))
                return (provedSpiMaster=false).Value;
            var leaves=Stm32NativeAuxiliary.Schema(profile).Descendants()
                .Where(e=>e.Name.LocalName=="Mode"&&(string?)e.Attribute("Name")==modes[0]&&!e.Descendants().Any(c=>c.Name.LocalName=="Mode")).ToArray();
            return (provedSpiMaster=leaves.Length!=0&&leaves.All(e=>e.Elements().Any(c=>c.Name.LocalName=="Semaphore"&&
                !c.HasAttributes&&!c.HasElements&&c.Value.Trim()=="$IpInstance_Master"))).Value;
        }
        bool? Atom(string key)
        {
            if(CI.Equals(key,"true"))return true;if(CI.Equals(key,"false"))return false;
            if(key=="$IpInstance_Master"&&IsSpiMaster())return true;
            if(Value(key) is string s) { if(bool.TryParse(s,out var b))return b;if(s=="1")return true;if(s=="0")return false; }
            if(Regex.IsMatch(key,@"^STM32[A-Z][0-9]$",RegexOptions.IgnoreCase))
                return CI.Equals(device.Entry.Family,key);
            return null;
        }
        bool? Condition(string s)=>Evaluate(s,Value,Atom);
        bool? Allowed(Stm32OfficialParameter p)
        {
            bool? jieguo=true;foreach(var c in p.Conditions){var r=Condition(c);if(r==false)return false;if(r is null)jieguo=null;}return jieguo;
        }
        var hangJi=new List<Stm32PeripheralField>();
        foreach(var fenzu in profile.Parameters.Where(p=>p.Visible&&!string.IsNullOrWhiteSpace(p.Name)&&(mingchengJi.Count==0||mingchengJi.Contains(p.Name))).GroupBy(p=>p.Name,CI))
        {
            var houxuanJi=fenzu.Select(p=>(P:p,Applicable:Allowed(p))).Where(x=>x.Applicable!=false).ToList();
            if(houxuanJi.Count==0)continue;
            var p=houxuanJi[0].P;
            bool unambiguous=houxuanJi.Count==1&&houxuanJi[0].Applicable==true;
            var yuanshiZhi=recorded.GetValueOrDefault(p.Name); var dangqianZhi=yuanshiZhi??p.DefaultValue;
            var xuanzeXiangJi=p.Choices.Where(c=>!string.IsNullOrWhiteSpace(c.Value)&&Condition(c.Condition)==true).DistinctBy(c=>c.Value).ToArray();
            bool plain=p.Display.Length==0||CI.Equals(p.Display,"value");
            bool leixing=xuanzeXiangJi.Length>0||Numeric(p.Type);
            bool yishengmingXiang=mingchengJi.Contains(p.Name);
            bool edit=yishengmingXiang&&unambiguous&&plain&&leixing;
            string yuanyin=modes.Count==0?"请先启用工作模式":!yishengmingXiang?"此模式未声明可编辑字段":!unambiguous?"当前条件或参数版本不明确，仅显示":!plain||!leixing?"由原厂计算或当前不支持直接修改":"";
            if(!edit&&yuanshiZhi==null)dangqianZhi="";
            if(xuanzeXiangJi.Length!=0&&yuanshiZhi==null&&xuanzeXiangJi.All(x=>x.Value!=dangqianZhi))dangqianZhi=""; // e.g. unresolved XML sentinel, never present it as an actual option.
            if(fixedValues.TryGetValue(p.Name,out var moshiZhi))
            {
                edit=false;dangqianZhi=yuanshiZhi??moshiZhi;
                yuanyin=yuanshiZhi is not null&&yuanshiZhi!=moshiZhi?"导入的值与模式固定参数不一致，保留原值，不自动更改。":"由已选原生模式固定，切换模式时更新。";
                xuanzeXiangJi=xuanzeXiangJi.Where(c=>c.Value==moshiZhi).ToArray();
            }
            if(!fixedKnown){edit=false;yuanyin="固定模式参数无法独立确认。";}
            hangJi.Add(new(p,dangqianZhi,edit,yuanshiZhi is not null,yuanyin,xuanzeXiangJi));
        }
        return Stm32NativeAdc.Supports(device,profile.Ip)?hangJi.Select(x=>x with{Editable=false,Reason="当前 ADC 通道/采样序列不是已核验的单通道模式，保留原配置。"}).ToArray():hangJi;
    }

    public static bool Numeric(string t)=>t.Contains("int",StringComparison.OrdinalIgnoreCase)
        || CI.Equals(t,"float")||CI.Equals(t,"double")||CI.Equals(t,"decimal");
    public static bool Valid(Stm32PeripheralField field,string value,out string error)
    {
        error="";var p=field.Parameter;
        if(!field.Editable){error=field.Reason;return false;}
        if(string.IsNullOrWhiteSpace(value)){error="值不能为空。";return false;}
        if(p.Choices.Count>0&&field.Choices.All(c=>c.Value!=value)){error="不在此模式的可选值内。";return false;}
        if(Numeric(p.Type))
        {
            if(!decimal.TryParse(value,NumberStyles.Float,CultureInfo.InvariantCulture,out var n)||
                (p.Type.Contains("int",StringComparison.OrdinalIgnoreCase)&&n!=decimal.Truncate(n)))
            {error="请输入有效的"+(p.Type.Contains("int",StringComparison.OrdinalIgnoreCase)?"整数":"数值")+"。";return false;}
            if((decimal.TryParse(p.Minimum,NumberStyles.Float,CultureInfo.InvariantCulture,out var zuixiaoZhi)&&n<zuixiaoZhi)
                ||(decimal.TryParse(p.Maximum,NumberStyles.Float,CultureInfo.InvariantCulture,out var zuidaZhi)&&n>zuidaZhi))
            {error=$"超出允许范围 {p.Minimum} ～ {p.Maximum} {p.Unit}。";return false;}
        }
        return true;
    }

    // Only parse the documented subset we know; unknown symbols or formulas cannot enable editors.
    internal static bool? Evaluate(string expr,Func<string,string?> read,Func<string,bool?> atom)
    {
        if(string.IsNullOrWhiteSpace(expr))return true;
        if(expr.Length>1024)return null;
        var tokens=Regex.Matches(expr,@"[\w$.-]+|!=|==|&&|\|\||[=()!&|]").Select(m=>m.Value).ToArray();
        if(tokens.Length>160||string.Concat(tokens)!=Regex.Replace(expr,@"\s+",""))return null;
        int at=0;
        bool Take(string token){if(at>=tokens.Length||tokens[at]!=token)return false;at++;return true;}
        bool? Basic()
        {
            if(Take("!")){var x=Basic();return x.HasValue?!x.Value:null;}
            if(Take("(")){var x=Or();if(!Take(")"))throw new FormatException();return x;}
            if(at>=tokens.Length||!Regex.IsMatch(tokens[at],@"^[\w$.-]+$"))throw new FormatException();
            string jian=tokens[at++];
            if(at<tokens.Length&&tokens[at] is "=" or "==" or "!=")
            {
                bool inverse=tokens[at++]=="!=";if(at>=tokens.Length)throw new FormatException();
                var zhi=tokens[at++];var shijiZhi=read(jian);
                return shijiZhi==null?null:inverse?!CI.Equals(shijiZhi,zhi):CI.Equals(shijiZhi,zhi);
            }
            return atom(jian);
        }
        bool? And(){var x=Basic();while(Take("&")||Take("&&")){var y=Basic();x=x==false||y==false?false:x==true&&y==true?true:null;}return x;}
        bool? Or(){var x=And();while(Take("|")||Take("||")){var y=And();x=x==true||y==true?true:x==false&&y==false?false:null;}return x;}
        try{var jieguo=Or();return at==tokens.Length?jieguo:null;}catch(FormatException){return null;}
    }
}