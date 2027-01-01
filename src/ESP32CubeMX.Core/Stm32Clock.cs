namespace ESP32CubeMX.Core;

/// <summary>STM32F407 clock limits from the device datasheet and STM32CubeMX RCC rules.</summary>
public static class Stm32Clock
{
    public const double HsiHz=16_000_000, MaxSysClkHz=168_000_000, MaxApb1Hz=42_000_000, MaxApb2Hz=84_000_000;
    // CubeMX RCC-STM32F417: 192 MHz is the default VCO setting, not the minimum.
    public const int MinVcoMHz=100, MaxVcoMHz=432, MinPllOutMHz=24;
    public static readonly int[] HseChoices=[8,12,16,20,25];
    public static readonly int[] ApbChoices=[1,2,4,8,16];
    public static readonly int[] AhbChoices=[1,2,4,8,16,64,128,256,512];
    public static readonly int[] PllPChoices=[2,4,6,8];
    private static readonly int[] BaseCpuChoices=[168,120,84,48,24,16];

    public static Stm32ClockResult Calculate(Stm32ClockConfig c)
    {
        var cuowuJi=new List<string>();
        string laiyuan=(c.Source??"").Trim().ToUpperInvariant();
        if(laiyuan is not ("HSI" or "HSE" or "PLL"))cuowuJi.Add("SYSCLK 时钟源必须是 HSI、HSE 或 PLL。");
        if(!double.IsFinite(c.HseMHz)||c.HseMHz is <4 or >26)cuowuJi.Add("HSE 频率必须在 4–26 MHz 之间。");
        if(!AhbChoices.Contains(c.AhbDiv))cuowuJi.Add("AHB 预分频必须是 1/2/4/8/16/64/128/256/512。");
        if(!ApbChoices.Contains(c.Apb1Div))cuowuJi.Add("APB1 预分频必须是 1/2/4/8/16。");
        if(!ApbChoices.Contains(c.Apb2Div))cuowuJi.Add("APB2 预分频必须是 1/2/4/8/16。");
        if(c.AdcPrescaler is not (2 or 4 or 6 or 8))cuowuJi.Add("ADC 预分频必须是 2/4/6/8。");
        string shishiShizhong=(c.RtcSource??"None").Trim();
        if(shishiShizhong is not ("None" or "LSI" or "LSE" or "HSE"))cuowuJi.Add("RTC 时钟源必须是 None、LSI、LSE 或 HSE。");
        if(shishiShizhong=="HSE"&&c.RtcHseDivider is <2 or >31)cuowuJi.Add("RTC 的 HSE 分频必须在 2–31 之间。");
        double hse=c.HseMHz*1_000_000.0,pllShuru=0,yakongZhendangqi=0,pllOut=0,pllQ=0,sys=0;
        if(laiyuan=="HSI")sys=HsiHz;
        else if(laiyuan=="HSE")sys=hse;
        else if(laiyuan=="PLL")
        {
            string pllLaiyuan=(c.PllSource??"").Trim().ToUpperInvariant();
            double shuru=pllLaiyuan=="HSI"?HsiHz:pllLaiyuan=="HSE"?hse:0;
            if(shuru<=0)cuowuJi.Add("PLL 输入源必须是 HSI 或 HSE。");
            if(c.PllM is <2 or >63)cuowuJi.Add("PLLM 必须在 2–63 之间。");
            if(c.PllN is <50 or >432)cuowuJi.Add("PLLN 必须在 50–432 之间。");
            if(!PllPChoices.Contains(c.PllP))cuowuJi.Add("PLLP 必须是 2/4/6/8。");
            if(c.PllQ is <2 or >15)cuowuJi.Add("PLLQ 必须在 2–15 之间。");
            if(shuru>0&&c.PllM>=2)
            {
                pllShuru=shuru/c.PllM;
                if(pllShuru<950_000||pllShuru>2_100_000)cuowuJi.Add("PLL 输入分频后的 VCO 输入频率必须在 0.95–2.10 MHz 之间。");
                if(c.PllN>=50)
                {
                    yakongZhendangqi=pllShuru*c.PllN;
                    if(yakongZhendangqi<MinVcoMHz*1e6||yakongZhendangqi>MaxVcoMHz*1e6)cuowuJi.Add($"PLL VCO 输出必须在 {MinVcoMHz}–{MaxVcoMHz} MHz 之间。");
                }
                if(PllPChoices.Contains(c.PllP)){
                    pllOut=yakongZhendangqi/c.PllP;
                    if(pllOut<MinPllOutMHz*1e6)cuowuJi.Add($"启用主 PLL 时，PLLP 输出不得低于 {MinPllOutMHz} MHz。");
                }
                if(c.PllQ>=2){
                    pllQ=yakongZhendangqi/c.PllQ;
                    if(pllQ>75e6)cuowuJi.Add("PLLQ 输出不得超过器件电气上限 75 MHz。");
                }
                sys=pllOut;
                if(sys>MaxSysClkHz+1)cuowuJi.Add("PLL 输出 SYSCLK 不能超过 168 MHz。");
            }
        }
        if(sys>MaxSysClkHz+1)cuowuJi.Add("SYSCLK 不能超过 168 MHz。");
        double hclk=sys/Math.Max(1,c.AhbDiv),apb1=hclk/Math.Max(1,c.Apb1Div),apb2=hclk/Math.Max(1,c.Apb2Div);
        if(sys>0&&hclk>MaxSysClkHz+1)cuowuJi.Add("HCLK 不能超过 168 MHz。");
        if(apb1>MaxApb1Hz+1)cuowuJi.Add($"APB1 不能超过 42 MHz（当前 {apb1/1e6:0.###} MHz）。");
        if(apb2>MaxApb2Hz+1)cuowuJi.Add($"APB2 不能超过 84 MHz（当前 {apb2/1e6:0.###} MHz）。");
        if(apb2>0&&c.AdcPrescaler>0&&apb2/c.AdcPrescaler>36_000_000+1)cuowuJi.Add($"ADC 时钟不能超过 36 MHz（当前 {apb2/c.AdcPrescaler/1e6:0.###} MHz）。");
        // Legacy F407 projects use the 2.7–3.6 V (3.3 V nominal) supply profile.
        // Flash hangs off AHB: wait states must follow HCLK after HPRE, not SYSCLK.
        int latency=hclk<=30_000_000?0:hclk<=60_000_000?1:hclk<=90_000_000?2:hclk<=120_000_000?3:hclk<=150_000_000?4:5;
        bool youxiao=cuowuJi.Count==0;
        return new(youxiao,cuowuJi,HsiHz,hse,pllShuru,yakongZhendangqi,pllOut,pllQ,youxiao?sys:0,youxiao?hclk:0,youxiao?apb1:0,youxiao?apb2:0,
            youxiao?(c.Apb1Div==1?apb1:apb1*2):0,youxiao?(c.Apb2Div==1?apb2:apb2*2):0,youxiao?latency:0,
            laiyuan=="PLL",laiyuan=="PLL"?(c.PllSource??"").ToUpperInvariant()+" → PLL":laiyuan){AdcPrescaler=c.AdcPrescaler};
    }

    /// <summary>Finds a small integer PLL setup for a standard CPU target. Only returns a configuration which passes Calculate.</summary>
    public static bool TryPreset(string source,int hseMhz,int cpuMhz,out Stm32ClockConfig clock)
    {
        source=(source??"").Trim().ToUpperInvariant();clock=new Stm32ClockConfig{HseMHz=hseMhz};
        if(source is not ("HSI" or "HSE")||cpuMhz is <=0 or >168)return false;
        int shuru=source=="HSI"?16:hseMhz;
        if(cpuMhz==shuru)
        {
            clock=new Stm32ClockConfig{Source=source,PllSource=source,HseMHz=hseMhz};
            SetBuses(clock,cpuMhz);
            return Calculate(clock).Valid;
        }
        double bestQError=double.PositiveInfinity;
        foreach(int p in PllPChoices)
        {
            int yakongZhendangqi=cpuMhz*p;if(yakongZhendangqi is <MinVcoMHz or >MaxVcoMHz)continue;
            foreach(int m in Enumerable.Range(2,62).Reverse())
            {
                if(shuru%m!=0)continue;
                int divided=shuru/m;if(divided is <1 or >2)continue;
                if(yakongZhendangqi%divided!=0)continue;
                int n=yakongZhendangqi/divided;if(n is <50 or >432)continue;
                int q=Enumerable.Range(2,14).OrderBy(x=>Math.Abs(yakongZhendangqi/(double)x-48)).ThenBy(x=>x).First();
                var houxuanXiang=new Stm32ClockConfig{Source="PLL",PllSource=source,HseMHz=hseMhz,PllM=m,PllN=n,PllP=p,PllQ=q};
                SetBuses(houxuanXiang,cpuMhz);
                // Prefer a valid 48 MHz USB/SDIO clock when this target offers one.
                double qError=Math.Abs(yakongZhendangqi/(double)q-48);
                if(qError<bestQError&&Calculate(houxuanXiang).Valid){clock=houxuanXiang;bestQError=qError;if(qError==0)return true;}
            }
        }
        return double.IsFinite(bestQError);
    }


    /// <summary>Exact inverse SYSCLK solve. Preserve the selected oscillator and legal user bus
    /// ratios; only raise unpinned dividers where a downstream maximum requires it.</summary>
    public static bool TrySystemTarget(Stm32ClockConfig current,string text,out Stm32ClockConfig result,out string error,
        bool autoApb1=true,bool autoApb2=true,bool autoAdc=true)
    {
        result=current;error="";
        if(string.IsNullOrWhiteSpace(text)||text.Length>80){error="请输入 SYSCLK 目标频率。";return false;}
        try{text=text.Trim().Normalize(System.Text.NormalizationForm.FormKC);}catch(ArgumentException){error="无效的频率文本。";return false;}
        if(!text.Any(char.IsLetter))text+=" MHz";
        if(!ClockValueEditor.TryNumber(text,"Hz",out int hezi)||hezi>MaxSysClkHz){error="SYSCLK 应为 0–168 MHz 范围内可精确表示的正频率；可填 MHz、kHz 或 Hz。";return false;}
        if(!double.IsFinite(current.HseMHz)||current.HseMHz is <4 or >26){error="HSE 晶振频率必须在 4–26 MHz 之间。";return false;}
        string oscillator=current.Source is "HSI" or "HSE"?current.Source:current.PllSource;
        if(oscillator is not ("HSE" or "HSI")){error="请指定 HSI 或 HSE 作为输入。";return false;}
        decimal shuru=oscillator=="HSI"?16_000_000m:(decimal)current.HseMHz*1_000_000m;
        Stm32ClockConfig Clone()=>new(){HseMHz=current.HseMHz,Source=current.Source,PllSource=current.PllSource,
            PllM=current.PllM,PllN=current.PllN,PllP=current.PllP,PllQ=current.PllQ,AhbDiv=current.AhbDiv,
            Apb1Div=current.Apb1Div,Apb2Div=current.Apb2Div,AdcPrescaler=current.AdcPrescaler,
            RtcSource=current.RtcSource,RtcHseDivider=current.RtcHseDivider};
        var unmodified=Calculate(current);
        if(unmodified.Valid&&Math.Abs(unmodified.SysClkHz-hezi)<0.000001)return true;
        if(shuru==hezi){
            var zhijieXiang=Clone();zhijieXiang.Source=oscillator;AdjustDependentDividers(zhijieXiang,autoApb1,autoApb2,autoAdc);
            var check=Calculate(zhijieXiang);if(check.Valid){result=zhijieXiang;return true;}
        }
        (decimal qError,int changes,decimal deltaVco,int deltaM)? best=null;Stm32ClockConfig? bestClock=null;
        foreach(int p in PllPChoices)
        {
            long vco=(long)hezi*p;if(vco<MinVcoMHz*1_000_000L||vco>MaxVcoMHz*1_000_000L)continue;
            for(int m=2;m<=63;m++){
                if(shuru<950_000m*m||shuru>2_100_000m*m)continue;
                decimal n0=vco*m/shuru;
                if(n0<50||n0>432||n0!=decimal.Truncate(n0))continue;
                int n=(int)n0;
                for(int q=2;q<=15;q++){
                    var score=(Math.Abs((decimal)vco/q-48_000_000m),(m!=current.PllM?1:0)+(n!=current.PllN?1:0)+(p!=current.PllP?1:0)+(q!=current.PllQ?1:0),Math.Abs(vco-(decimal)unmodified.VcoHz),Math.Abs(m-current.PllM));
                    if(best is not null&&score.CompareTo(best.Value)>=0)continue;
                    var c=Clone();c.Source="PLL";c.PllSource=oscillator;c.PllM=m;c.PllN=n;c.PllP=p;c.PllQ=q;
                    AdjustDependentDividers(c,autoApb1,autoApb2,autoAdc);
                    var measured=Calculate(c);
                    if(!measured.Valid||Math.Abs(measured.SysClkHz-hezi)>0.000001)continue;
                    best=score;bestClock=c;
                }
            }
        }
        if(bestClock!=null){result=bestClock;return true;}
        error=$"保持当前 {oscillator} 输入及固定分频，无法精确得到 {hezi} Hz；未改动原时钟树。";return false;
    }

    public static void AdjustDependentDividers(Stm32ClockConfig c,bool apb1=true,bool apb2=true,bool adc=true)
    {
        if(!AhbChoices.Contains(c.AhbDiv)||!ApbChoices.Contains(c.Apb1Div)||!ApbChoices.Contains(c.Apb2Div)||c.AdcPrescaler is not (2 or 4 or 6 or 8))return;
        double zhendangqi=c.PllSource=="HSE"?c.HseMHz*1e6:HsiHz;
        double sys=c.Source switch{"HSI"=>HsiHz,"HSE"=>c.HseMHz*1e6,"PLL" when c.PllM>=2&&PllPChoices.Contains(c.PllP)=>zhendangqi/c.PllM*c.PllN/c.PllP,_=>0};
        if(!double.IsFinite(sys)||sys<=0||sys>MaxSysClkHz)return;
        double hclk=sys/c.AhbDiv;
        if(apb1&&hclk/c.Apb1Div>MaxApb1Hz)c.Apb1Div=ApbChoices.First(d=>hclk/d<=MaxApb1Hz);
        if(apb2&&hclk/c.Apb2Div>MaxApb2Hz)c.Apb2Div=ApbChoices.First(d=>hclk/d<=MaxApb2Hz);
        if(adc&&hclk/c.Apb2Div/c.AdcPrescaler>36e6)c.AdcPrescaler=new[]{2,4,6,8}.First(d=>hclk/c.Apb2Div/d<=36e6);
    }

    public static Stm32ClockConfig Preset(string source,int hseMhz,int cpuMhz)=>TryPreset(source,hseMhz,cpuMhz,out var shizhong)?shizhong:throw new ArgumentException($"不能用 {source} {hseMhz} MHz 生成 {cpuMhz} MHz 的合法 STM32 时钟。");
    public static IReadOnlyList<int> CpuChoices(string source,int hseMhz)
    {
        var zhiJi=new List<int>();
        foreach(int zhaohezi in BaseCpuChoices.Concat(new[]{hseMhz}).Distinct().OrderByDescending(v=>v))
            if(TryPreset(source,hseMhz,zhaohezi,out _))zhiJi.Add(zhaohezi);
        return zhiJi;
    }
    public static int BusMax(int cpuHz,int apbDiv) => cpuHz/apbDiv;
    public static double? RtcHz(Stm32ClockConfig c)=>c.RtcSource switch
    {
        "LSI"=>32_000,"LSE"=>32_768,"HSE"=>c.HseMHz*1_000_000.0/Math.Max(2,c.RtcHseDivider),_=>null
    };
    private static void SetBuses(Stm32ClockConfig clock,int cpuMhz)
    {
        clock.AhbDiv=1;
        clock.Apb1Div=ApbChoices.First(d=>cpuMhz/(double)d<=42);
        clock.Apb2Div=ApbChoices.First(d=>cpuMhz/(double)d<=84);
    }
    public static string Describe(Stm32ClockResult r)
        => $"SYSCLK {r.Rate(r.SysClkHz)} · HCLK {r.Rate(r.HclkHz)} · APB1 {r.Rate(r.Apb1Hz)} / 定时器 {r.Rate(r.Apb1TimerHz)} · APB2 {r.Rate(r.Apb2Hz)} / 定时器 {r.Rate(r.Apb2TimerHz)}";
}
