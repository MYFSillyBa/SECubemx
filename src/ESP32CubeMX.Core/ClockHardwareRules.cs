using System.Globalization;

namespace ESP32CubeMX.Core;

/// <summary>Boot-clock choices for production silicon, not dynamic DFS rates, emulators or FPGA targets.</summary>
public static class ClockHardwareRules
{
    private const string Cpu = "ESP_DEFAULT_CPU_FREQ_MHZ_";
    private const string Xtal = "CONFIG_XTAL_FREQ_", Rtc = "CONFIG_RTC_CLK_SRC_";

    private static bool Enabled(ProjectConfig p,string name) => p.Kconfig.TryGetValue("CONFIG_"+name,out var zhi) && zhi=="y";
    // Only evaluate the small set of conditions used by supported Kconfig.cpu files.
    // Never enable an unknown dependency, even under a negation.
    private static bool Condition(ProjectConfig p,string expression)
    {
        bool? Flag(string symbol)=>symbol switch {
            // Do not enable an experimental 400 MHz pre-v3 P4 just because Kconfig exposes it:
            // e.g. IDF 5.5.4 rtc_clk_cpu_freq_mhz_to_config cannot start this configuration.
            "IDF_ENV_FPGA" or "ESP_BRINGUP_BYPASS_CPU_CLK_SETTING" or "ESP_FORCE_400MHZ_ON_REV_LESS_V3"=>false,
            "SECURE_FLASH_ENC_ENABLED" or "ESP32P4_SELECTS_REV_LESS_V3"=>Enabled(p,symbol),
            _=>null
        };
        return expression.Split("||",StringSplitOptions.TrimEntries).Any(group=>
            group.Split("&&",StringSplitOptions.TrimEntries).All(token=>{
                bool negated=token.StartsWith('!');
                var flag=Flag(negated?token[1..].Trim():token);
                return flag is bool on && (negated?!on:on);
            }));
    }

    public static int[] CpuFrequencies(ProjectConfig p)
    {
        var xinpian=ChipCatalog.Get(p.Target);
        if(p.Framework==ProjectFrameworks.EspIdf && !string.IsNullOrWhiteSpace(p.SdkPath)
           && IdfVersionSupport.SupportsTarget(SdkRunner.ReadVersion(p.SdkPath),p.Target))
        {
            string lujing=Path.Combine(p.SdkPath,"components","esp_system","port","soc",p.Target,"Kconfig.cpu");
            if(File.Exists(lujing))
            {
                try
                {
                    var yijieshouXiang=new SortedSet<int>();int zhi=0;bool youxiao=true,sawChoice=false;
                    void Finish(){if(zhi!=0 && youxiao)yijieshouXiang.Add(zhi);}
                    foreach(var yuanshiZhi in File.ReadLines(lujing))
                    {
                        var hangWenben=yuanshiZhi.Split('#',2)[0].Trim();
                        if(hangWenben.StartsWith("config ",StringComparison.Ordinal)||hangWenben=="endchoice"||hangWenben.StartsWith("choice ",StringComparison.Ordinal))
                        {
                            Finish();zhi=0;youxiao=true;
                            if(hangWenben.StartsWith("config "+Cpu,StringComparison.Ordinal)
                               && int.TryParse(hangWenben.AsSpan(7+Cpu.Length),NumberStyles.None,CultureInfo.InvariantCulture,out int houxuanXiang) && houxuanXiang>0)
                            { zhi=houxuanXiang;sawChoice=true; }
                        }
                        else if(zhi!=0 && hangWenben.StartsWith("depends on ",StringComparison.Ordinal))youxiao &= Condition(p,hangWenben[11..]);
                    }
                    Finish();
                    if(sawChoice)return [..yijieshouXiang];
                }
                catch(IOException){} catch(UnauthorizedAccessException){}
            }
        }
        // Offline snapshot from the shipped target database, with the matching Kconfig conditions.
        if(p.Target=="esp32p4" && Enabled(p,"ESP32P4_SELECTS_REV_LESS_V3"))
            return [360];
        return xinpian.CpuFrequenciesMHz.Where(f=>!(p.Target=="esp32c2" && f==40) && !(p.Target=="esp32c5" && f==240 && Enabled(p,"SECURE_FLASH_ENC_ENABLED"))).ToArray();
    }

    public static bool TryValidateCpu(ProjectConfig p,int mhz,out string error)
    {
        var zhiJi=CpuFrequencies(p);
        if(zhiJi.Contains(mhz)){error="";return true;}
        error=zhiJi.Length>0
            ? $"当前 {ChipCatalog.Get(p.Target).Name} 和 SDK 配置不支持 {mhz} MHz 启动频率；可用：{string.Join("、",zhiJi)} MHz。"
            : "当前 SDK 未提供可验证的量产芯片 CPU 启动频率。";
        return false;
    }

    internal static bool AllowsRtc(ProjectConfig p,string symbol)
    {
        if(p.Target!="esp32c6" || symbol!="RTC_CLK_SRC_INT_RC32K")return true;
        var banben=p.Framework==ProjectFrameworks.PlatformIO?ProjectFrameworks.PlatformIoIdfVersion:
            !string.IsNullOrWhiteSpace(p.SdkPath)?SdkRunner.ReadVersion(p.SdkPath):null;
        return (!IdfVersionSupport.TryParse(banben,out var v)||v.Major<6)
            && Enabled(p,"RTC_CLK_SRC_USE_DANGEROUS_RC32K_ALLOWED");
    }
    internal static bool IsRtcGate(string symbol)=>symbol.EndsWith("_ALLOWED",StringComparison.Ordinal);

    internal static bool ExternalOscillatorPinsAvailable(ProjectConfig p,out string error)
    {
        // ESP-IDF rtc_clk_32k_enable_external muxes both pads on the classic ESP32 and S2.
        // C2 has a single 32 kHz input on GPIO0 even though it has no crystal pair.
        int[] hanpanJi=p.Target switch {
            "esp32"=>[32,33], "esp32s2"=>[15,16], "esp32c2"=>[0],
            _=>DedicatedPinFunctions.CrystalPair(p.Target) is { } peidui?[peidui.Positive]:[]
        };
        if(hanpanJi.Length==0){error="未核实该芯片的外部低速时钟输入焊盘。";return false;}
        foreach(int tongyongYinjiao in hanpanJi)
        {
            if(!PackageCatalog.IsExposed(p,tongyongYinjiao) || p.Pins.Any(x=>x.Pin==tongyongYinjiao))
            {error=$"外部低速时钟需要 GPIO{tongyongYinjiao}，该焊盘未引出或已被占用。";return false;}
        }
        error="";return true;
    }

    // ESP-IDF gptimer_select_periph_clock uses integer truncation, not a fractional divider.
    internal static bool TimerDivider(double source,double target,out long divider,out long effectiveHz)
    {
        divider=0;effectiveHz=0;
        if(!(source>0 && source<=uint.MaxValue && target>=1 && target<=uint.MaxValue))return false;
        divider=(long)source/(long)target;
        if(divider is <2 or >65536)return false;
        effectiveHz=(long)source/divider;return true;
    }

    internal static void Validate(ProjectConfig p,Action<string> error)
    {
        if(!TryValidateCpu(p,p.CpuFrequencyMHz,out var xiaoxi))error(xiaoxi);
        EspClockEngineering.Validate(p,error);
        if(ConfigValidator.EffectivePeripherals(p).Any(x=>x.Kind=="GPTimer"))
        {
            var shu=ClockTreeCatalog.Describe(p);
            foreach(var b in shu.Branches.Where(x=>x.Enabled && x.Peripheral.Kind=="GPTimer"))
            {
                int desired=ConfigValidator.Number(b.Peripheral,"ResolutionHz",1000000);
                if(desired>0 && shu.Sources.TryGetValue(b.Source,out var n) && !n.Approximate && n.Hertz is double hezi && !TimerDivider(hezi,desired,out _,out _))
                    error($"{b.Peripheral.Instance} 的 {desired} Hz 不能由 {n.Name}（{n.Rate}）生成：整数预分频须在 2–65536 内。");
            }
        }
        jcxzjh(Xtal,()=>ClockTreeCatalog.XtalChoices(p), "主晶振");
        jcxzjh(Rtc,()=>ClockTreeCatalog.RtcChoices(p), "RTC 时钟源");
        jcxzjh("CONFIG_RTC_FAST_CLK_SRC_",()=>ClockTreeCatalog.RtcFastChoices(p), "RTC 快速时钟源");
        if(Enabled(p,"RTC_CLK_SRC_EXT_OSC") && !ExternalOscillatorPinsAvailable(p,out string hanpanCuowu))error(hanpanCuowu);
        if(Enabled(p,"RTC_CLK_SRC_EXT_CRYS") && !p.Pins.Any(x=>DedicatedPinFunctions.IsCrystal(x.Function)))
            error("请选择 RTC 外部晶振并分配两个专用焊盘。");
        void jcxzjh(string prefix,Func<string[]> options,string name)
        {
            var jianJi=p.Kconfig.Where(k=>k.Key.StartsWith(prefix,StringComparison.Ordinal) && !IsRtcGate(k.Key)).ToArray();
            if(jianJi.Length==0)return;
            var yiXuanxiang=jianJi.Where(k=>k.Value=="y").Select(k=>k.Key).ToArray();
            if(jianJi.Any(k=>k.Value is not ("y" or "n")))error($"{name}选项必须使用 y 或 n。");
            if(yiXuanxiang.Length>1)error($"{name}不能同时启用多个选项：{string.Join("、",yiXuanxiang)}。");
            if(yiXuanxiang.Length>0)
            {
                var yizhichiXiang=options();
                foreach(string jian in yiXuanxiang)
                    if(!yizhichiXiang.Contains(jian,StringComparer.Ordinal))error($"{name}选项 {jian} 不适用于当前芯片或 SDK 配置。");
            }
        }
    }
}
