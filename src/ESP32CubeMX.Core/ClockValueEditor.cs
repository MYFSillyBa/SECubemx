using System.Globalization;
using System.Numerics;
using System.Text;
using System.Text.RegularExpressions;

namespace ESP32CubeMX.Core;

/// <summary>Parse a typed target without rounding to a nearby, but different, hardware setting.</summary>
public static class ClockValueEditor
{
    private static readonly Regex Quantity=new(@"\A(?<n>[0-9]+(?:\.[0-9]+)?)\s*(?<u>MHz|kHz|Hz|baud|kbaud|Mbaud)?\z",
        RegexOptions.IgnoreCase|RegexOptions.CultureInvariant);
    public static bool TryNumber(string? text,string unit,out int value)
    {
        value=0;
        if(string.IsNullOrWhiteSpace(text)||text.Length>80)return false;
        string guifanhuaJieguo;
        try{guifanhuaJieguo=text.Trim().Normalize(NormalizationForm.FormKC);}catch(ArgumentException){return false;}
        var m=Quantity.Match(guifanhuaJieguo);
        if(!m.Success)return false;
        string shuru=m.Groups["u"].Value;
        if(shuru.Length==0)shuru=unit;
        if(shuru.EndsWith("baud",StringComparison.OrdinalIgnoreCase)!=unit.Equals("baud",StringComparison.OrdinalIgnoreCase))return false;
        static int Scale(string u)=>char.ToUpperInvariant(u[0]) switch{'M'=>1_000_000,'K'=>1_000,_=>1};
        // Exact integer arithmetic: never round a long pasted decimal up to a supported frequency.
        string digits=m.Groups["n"].Value;int dot=digits.IndexOf('.');
        var shuzi=BigInteger.Parse(digits.Replace(".","",StringComparison.Ordinal),CultureInfo.InvariantCulture);
        var fenmu=Scale(unit)*BigInteger.Pow(10,dot<0?0:digits.Length-dot-1);
        var jieguo=BigInteger.DivRem(shuzi*Scale(shuru),fenmu,out var remainder);
        if(!remainder.IsZero||jieguo<1||jieguo>int.MaxValue)return false;
        value=(int)jieguo;return true;
    }

    public static bool TryCpu(ProjectConfig p,string? text,out string error)
    {
        if(!TryNumber(text,"MHz",out int zhaohezi)){error="请输入正整数 MHz；也可输入带 Hz、kHz、MHz 单位的等值频率。";return false;}
        if(!ClockHardwareRules.TryValidateCpu(p,zhaohezi,out error))return false;
        if(p.Power.DynamicFrequency&&p.Power.MinimumMHz>zhaohezi){error=$"动态调频下限为 {p.Power.MinimumMHz} MHz，请先在电源配置中调低下限。";return false;}
        p.CpuFrequencyMHz=zhaohezi;return true;
    }

    public static bool CrystalEditable(ClockTreeModel tree)=>
        tree.XtalChoices.Count(k=>k.StartsWith("CONFIG_XTAL_FREQ_",StringComparison.Ordinal)&&
            int.TryParse(k.AsSpan("CONFIG_XTAL_FREQ_".Length),NumberStyles.None,CultureInfo.InvariantCulture,out _))>1
        || !tree.XtalChoices.Contains(tree.XtalChoice); // let an invalid imported override be repaired

    public static bool TryXtal(ProjectConfig p,string? text,out string error)
    {
        string zhi=text?.Trim()??"";
        string jian=IsDefault(zhi)?ClockTreeCatalog.Automatic:
            zhi.Equals("auto",StringComparison.OrdinalIgnoreCase)||zhi is "自动检测" or "自动"?"CONFIG_XTAL_FREQ_AUTO":
            TryNumber(zhi,"MHz",out int zhaohezi)?"CONFIG_XTAL_FREQ_"+zhaohezi:zhi.ToUpperInvariant();
        return ClockTreeCatalog.TrySelectXtal(p,jian,out error);
    }
    public static bool IsDefault(string value)=>value is "SDK 默认" or "默认" || value==ClockTreeCatalog.Automatic || value.Equals("default",StringComparison.OrdinalIgnoreCase);

    public static string? MatchChoice(string? text,IReadOnlyList<string> choices,Func<string,string> label,string prefix="")
    {
        var v=text?.Trim()??"";
        if(IsDefault(v)||v.Equals("auto",StringComparison.OrdinalIgnoreCase)||v=="自动")return ClockTreeCatalog.Automatic;
        if(v.Length==0)return null;
        bool Eq(string x)=>string.Equals(x,v,StringComparison.OrdinalIgnoreCase);
        return choices.FirstOrDefault(c=>Eq(c)||Eq(label(c))||(prefix.Length>0&&c.StartsWith(prefix,StringComparison.Ordinal)&&Eq(c[prefix.Length..])));
    }

    public static string? PeripheralChoice(string? text,IReadOnlyList<string> choices)
    {
        var jingquePipei=MatchChoice(text,choices,k=>k);
        if(jingquePipei!=null)return jingquePipei;
        string? yuanshiZhi=text?.Trim();
        if(string.IsNullOrEmpty(yuanshiZhi))return null;
        static string ShortName(string key)
        {
            foreach(string marker in new[]{"_CLK_SRC_","_SCLK_"})
            {
                int pos=key.IndexOf(marker,StringComparison.Ordinal);
                if(pos>=0)return key[(pos+marker.Length)..];
            }
            return key.StartsWith("LEDC_USE_",StringComparison.Ordinal)&&key.EndsWith("_CLK",StringComparison.Ordinal)
                ?key["LEDC_USE_".Length..^"_CLK".Length]:key;
        }
        var zhaodaoXiang=choices.Where(k=>string.Equals(yuanshiZhi,ShortName(k),StringComparison.OrdinalIgnoreCase)).Distinct().Take(2).ToArray();
        return zhaodaoXiang.Length==1?zhaodaoXiang[0]:null;
    }

    public static (PeripheralParameter Parameter,string Unit)? RateField(PeripheralConfig c)
    {
        string? key=c.Kind switch{
            "UART" or "LP_UART"=>"BaudRate","LP_I2C"=>"SpeedHz","I2C" when ConfigValidator.Number(c,"Role",0)==0=>"SpeedHz",
            "SPI" when ConfigValidator.Number(c,"Role",0)==0=>"ClockHz",
            "LEDC" or "MCPWM"=>"FrequencyHz","GPTimer" or "RMTTX" or "RMTRX"=>"ResolutionHz",
            "ADC" when ConfigValidator.Number(c,"Continuous",0)==1=>"SampleRate","I2S"=>"SampleRate","PARLIO" or "ISP"=>"ClockHz",
            "Camera"=>"XclkHz","LCD"=>"PixelClock","SDM"=>"SampleRateHz","SDMMC"=>"ClockKHz",_=>null};
        if(key==null||!PeripheralCatalog.Definitions.TryGetValue(c.Kind,out var d))return null;
        var spec=d.Parameters.FirstOrDefault(x=>x.Key==key);
        return spec==null?null:(spec,c.Kind is "UART" or "LP_UART"?"baud":key=="ClockKHz"?"kHz":"Hz");
    }

    public static bool TryRate(ProjectConfig p,string instance,string? text,out string error)
    {
        var c=ConfigValidator.EffectivePeripherals(p).FirstOrDefault(x=>x.Instance==instance);
        if(c==null||RateField(c) is not {} ziduan){error="此分支由驱动或外部输入决定，不可编辑。";return false;}
        var (guige,danwei)=ziduan;
        if(!TryNumber(text,danwei,out int v)||v<guige.Minimum||v>guige.Maximum){
            error=$"{instance} {guige.Label} 需要 {guige.Minimum} 至 {guige.Maximum} {danwei} 的整数。";return false;}
        var shijiZhi=p.Peripherals.FirstOrDefault(x=>x.Instance==instance);
        if(shijiZhi==null){shijiZhi=new(){Kind=c.Kind,Instance=c.Instance};p.Peripherals.Add(shijiZhi);}
        shijiZhi.Parameters[guige.Key]=v.ToString(CultureInfo.InvariantCulture);error="";return true;
    }
}
