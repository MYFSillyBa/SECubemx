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
        string normalized;
        try{normalized=text.Trim().Normalize(NormalizationForm.FormKC);}catch(ArgumentException){return false;}
        var m=Quantity.Match(normalized);
        if(!m.Success)return false;
        string input=m.Groups["u"].Value;
        if(input.Length==0)input=unit;
        if(input.EndsWith("baud",StringComparison.OrdinalIgnoreCase)!=unit.Equals("baud",StringComparison.OrdinalIgnoreCase))return false;
        static int Scale(string u)=>char.ToUpperInvariant(u[0]) switch{'M'=>1_000_000,'K'=>1_000,_=>1};
        // Exact integer arithmetic: never round a long pasted decimal up to a supported frequency.
        string digits=m.Groups["n"].Value;int dot=digits.IndexOf('.');
        var number=BigInteger.Parse(digits.Replace(".","",StringComparison.Ordinal),CultureInfo.InvariantCulture);
        var denominator=Scale(unit)*BigInteger.Pow(10,dot<0?0:digits.Length-dot-1);
        var result=BigInteger.DivRem(number*Scale(input),denominator,out var remainder);
        if(!remainder.IsZero||result<1||result>int.MaxValue)return false;
        value=(int)result;return true;
    }

    public static bool TryCpu(ProjectConfig p,string? text,out string error)
    {
        if(!TryNumber(text,"MHz",out int mhz)){error="请输入正整数 MHz；也可输入带 Hz、kHz、MHz 单位的等值频率。";return false;}
        if(!ClockHardwareRules.TryValidateCpu(p,mhz,out error))return false;
        if(p.Power.DynamicFrequency&&p.Power.MinimumMHz>mhz){error=$"动态调频下限为 {p.Power.MinimumMHz} MHz，请先在电源配置中调低下限。";return false;}
        p.CpuFrequencyMHz=mhz;return true;
    }

    public static bool CrystalEditable(ClockTreeModel tree)=>
        tree.XtalChoices.Count(k=>k.StartsWith("CONFIG_XTAL_FREQ_",StringComparison.Ordinal)&&
            int.TryParse(k.AsSpan("CONFIG_XTAL_FREQ_".Length),NumberStyles.None,CultureInfo.InvariantCulture,out _))>1
        || !tree.XtalChoices.Contains(tree.XtalChoice); // let an invalid imported override be repaired

    public static bool TryXtal(ProjectConfig p,string? text,out string error)
    {
        string value=text?.Trim()??"";
        string key=IsDefault(value)?ClockTreeCatalog.Automatic:
            value.Equals("auto",StringComparison.OrdinalIgnoreCase)||value is "自动检测" or "自动"?"CONFIG_XTAL_FREQ_AUTO":
            TryNumber(value,"MHz",out int mhz)?"CONFIG_XTAL_FREQ_"+mhz:value.ToUpperInvariant();
        return ClockTreeCatalog.TrySelectXtal(p,key,out error);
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
        var exact=MatchChoice(text,choices,k=>k);
        if(exact!=null)return exact;
        string? raw=text?.Trim();
        if(string.IsNullOrEmpty(raw))return null;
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
        var found=choices.Where(k=>string.Equals(raw,ShortName(k),StringComparison.OrdinalIgnoreCase)).Distinct().Take(2).ToArray();
        return found.Length==1?found[0]:null;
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
        if(c==null||RateField(c) is not {} field){error="此分支由驱动或外部输入决定，不可编辑。";return false;}
        var (spec,unit)=field;
        if(!TryNumber(text,unit,out int v)||v<spec.Minimum||v>spec.Maximum){
            error=$"{instance} {spec.Label} 需要 {spec.Minimum} 至 {spec.Maximum} {unit} 的整数。";return false;}
        var actual=p.Peripherals.FirstOrDefault(x=>x.Instance==instance);
        if(actual==null){actual=new(){Kind=c.Kind,Instance=c.Instance};p.Peripherals.Add(actual);}
        actual.Parameters[spec.Key]=v.ToString(CultureInfo.InvariantCulture);error="";return true;
    }
}
