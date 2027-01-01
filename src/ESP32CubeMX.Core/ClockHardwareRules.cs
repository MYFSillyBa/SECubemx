using System.Globalization;

namespace ESP32CubeMX.Core;

/// <summary>Boot-clock choices for production silicon, not dynamic DFS rates, emulators or FPGA targets.</summary>
public static class ClockHardwareRules
{
    private const string Cpu = "ESP_DEFAULT_CPU_FREQ_MHZ_";
    private const string Xtal = "CONFIG_XTAL_FREQ_", Rtc = "CONFIG_RTC_CLK_SRC_";

    private static bool Enabled(ProjectConfig p,string name) => p.Kconfig.TryGetValue("CONFIG_"+name,out var value) && value=="y";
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
        var chip=ChipCatalog.Get(p.Target);
        if(p.Framework==ProjectFrameworks.EspIdf && !string.IsNullOrWhiteSpace(p.SdkPath)
           && IdfVersionSupport.SupportsTarget(SdkRunner.ReadVersion(p.SdkPath),p.Target))
        {
            string path=Path.Combine(p.SdkPath,"components","esp_system","port","soc",p.Target,"Kconfig.cpu");
            if(File.Exists(path))
            {
                try
                {
                    var accepted=new SortedSet<int>();int value=0;bool valid=true,sawChoice=false;
                    void Finish(){if(value!=0 && valid)accepted.Add(value);}
                    foreach(var raw in File.ReadLines(path))
                    {
                        var line=raw.Split('#',2)[0].Trim();
                        if(line.StartsWith("config ",StringComparison.Ordinal)||line=="endchoice"||line.StartsWith("choice ",StringComparison.Ordinal))
                        {
                            Finish();value=0;valid=true;
                            if(line.StartsWith("config "+Cpu,StringComparison.Ordinal)
                               && int.TryParse(line.AsSpan(7+Cpu.Length),NumberStyles.None,CultureInfo.InvariantCulture,out int candidate) && candidate>0)
                            { value=candidate;sawChoice=true; }
                        }
                        else if(value!=0 && line.StartsWith("depends on ",StringComparison.Ordinal))valid &= Condition(p,line[11..]);
                    }
                    Finish();
                    if(sawChoice)return [..accepted];
                }
                catch(IOException){} catch(UnauthorizedAccessException){}
            }
        }
        // Offline snapshot from the shipped target database, with the matching Kconfig conditions.
        if(p.Target=="esp32p4" && Enabled(p,"ESP32P4_SELECTS_REV_LESS_V3"))
            return [360];
        return chip.CpuFrequenciesMHz.Where(f=>!(p.Target=="esp32c2" && f==40) && !(p.Target=="esp32c5" && f==240 && Enabled(p,"SECURE_FLASH_ENC_ENABLED"))).ToArray();
    }

    public static bool TryValidateCpu(ProjectConfig p,int mhz,out string error)
    {
        var values=CpuFrequencies(p);
        if(values.Contains(mhz)){error="";return true;}
        error=values.Length>0
            ? $"当前 {ChipCatalog.Get(p.Target).Name} 和 SDK 配置不支持 {mhz} MHz 启动频率；可用：{string.Join("、",values)} MHz。"
            : "当前 SDK 未提供可验证的量产芯片 CPU 启动频率。";
        return false;
    }

    internal static bool AllowsRtc(ProjectConfig p,string symbol)
    {
        if(p.Target!="esp32c6" || symbol!="RTC_CLK_SRC_INT_RC32K")return true;
        var version=p.Framework==ProjectFrameworks.PlatformIO?ProjectFrameworks.PlatformIoIdfVersion:
            !string.IsNullOrWhiteSpace(p.SdkPath)?SdkRunner.ReadVersion(p.SdkPath):null;
        return (!IdfVersionSupport.TryParse(version,out var v)||v.Major<6)
            && Enabled(p,"RTC_CLK_SRC_USE_DANGEROUS_RC32K_ALLOWED");
    }
    internal static bool IsRtcGate(string symbol)=>symbol.EndsWith("_ALLOWED",StringComparison.Ordinal);

    internal static bool ExternalOscillatorPinsAvailable(ProjectConfig p,out string error)
    {
        // ESP-IDF rtc_clk_32k_enable_external muxes both pads on the classic ESP32 and S2.
        // C2 has a single 32 kHz input on GPIO0 even though it has no crystal pair.
        int[] pads=p.Target switch {
            "esp32"=>[32,33], "esp32s2"=>[15,16], "esp32c2"=>[0],
            _=>DedicatedPinFunctions.CrystalPair(p.Target) is { } pair?[pair.Positive]:[]
        };
        if(pads.Length==0){error="未核实该芯片的外部低速时钟输入焊盘。";return false;}
        foreach(int gpio in pads)
        {
            if(!PackageCatalog.IsExposed(p,gpio) || p.Pins.Any(x=>x.Pin==gpio))
            {error=$"外部低速时钟需要 GPIO{gpio}，该焊盘未引出或已被占用。";return false;}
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
        if(!TryValidateCpu(p,p.CpuFrequencyMHz,out var message))error(message);
        EspClockEngineering.Validate(p,error);
        if(ConfigValidator.EffectivePeripherals(p).Any(x=>x.Kind=="GPTimer"))
        {
            var tree=ClockTreeCatalog.Describe(p);
            foreach(var b in tree.Branches.Where(x=>x.Enabled && x.Peripheral.Kind=="GPTimer"))
            {
                int desired=ConfigValidator.Number(b.Peripheral,"ResolutionHz",1000000);
                if(desired>0 && tree.Sources.TryGetValue(b.Source,out var n) && !n.Approximate && n.Hertz is double hz && !TimerDivider(hz,desired,out _,out _))
                    error($"{b.Peripheral.Instance} 的 {desired} Hz 不能由 {n.Name}（{n.Rate}）生成：整数预分频须在 2–65536 内。");
            }
        }
        CheckChoices(Xtal,()=>ClockTreeCatalog.XtalChoices(p), "主晶振");
        CheckChoices(Rtc,()=>ClockTreeCatalog.RtcChoices(p), "RTC 时钟源");
        CheckChoices("CONFIG_RTC_FAST_CLK_SRC_",()=>ClockTreeCatalog.RtcFastChoices(p), "RTC 快速时钟源");
        if(Enabled(p,"RTC_CLK_SRC_EXT_OSC") && !ExternalOscillatorPinsAvailable(p,out string padError))error(padError);
        if(Enabled(p,"RTC_CLK_SRC_EXT_CRYS") && !p.Pins.Any(x=>DedicatedPinFunctions.IsCrystal(x.Function)))
            error("请选择 RTC 外部晶振并分配两个专用焊盘。");
        void CheckChoices(string prefix,Func<string[]> options,string name)
        {
            var keys=p.Kconfig.Where(k=>k.Key.StartsWith(prefix,StringComparison.Ordinal) && !IsRtcGate(k.Key)).ToArray();
            if(keys.Length==0)return;
            var selected=keys.Where(k=>k.Value=="y").Select(k=>k.Key).ToArray();
            if(keys.Any(k=>k.Value is not ("y" or "n")))error($"{name}选项必须使用 y 或 n。");
            if(selected.Length>1)error($"{name}不能同时启用多个选项：{string.Join("、",selected)}。");
            if(selected.Length>0)
            {
                var supported=options();
                foreach(string key in selected)
                    if(!supported.Contains(key,StringComparer.Ordinal))error($"{name}选项 {key} 不适用于当前芯片或 SDK 配置。");
            }
        }
    }
}
