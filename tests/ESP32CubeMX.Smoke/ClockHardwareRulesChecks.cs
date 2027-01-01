using ESP32CubeMX.Core;

internal static class ClockHardwareRulesChecks
{
    public static int Run(string sdk,string? discovered=null)
    {
        int checks=0;
        void Check(bool ok,string what){if(!ok)throw new Exception("FAIL: "+what);checks++;Console.WriteLine("PASS: "+what);}
        ProjectConfig P(string target)=>new(){Name="clock_qa",Target=target,PackageId=PackageCatalog.ForTarget(target).First().Id,Framework=ProjectFrameworks.EspIdf,SdkPath=sdk,CpuFrequencyMHz=ChipCatalog.Get(target).CpuFrequenciesMHz.Max()};
        bool ClockDiagnostic(ProjectConfig p,string token)=>ConfigValidator.Validate(p).Any(d=>d.Severity=="错误"&&d.Message.Contains(token));
        var table=new Dictionary<string,int[]> {
            ["esp32"]=[80,160,240],["esp32s2"]=[80,160,240],["esp32s3"]=[80,160,240],["esp32c2"]=[80,120],["esp32c3"]=[80,160],["esp32c5"]=[80,160,240],
            ["esp32c6"]=[80,120,160],["esp32c61"]=[80,160],["esp32h2"]=[48,64,96],["esp32p4"]=[400]
        };
        foreach(var (target,expected) in table)
        {
            var p=P(target);
            Check(ClockHardwareRules.CpuFrequencies(p).SequenceEqual(expected),target+" production boot rates");
            foreach(int value in expected)
            {
                p.CpuFrequencyMHz=value;
                var cfg=ProjectGenerator.Render(p)["sdkconfig.defaults"];
                Check(ClockHardwareRules.TryValidateCpu(p,value,out _) && cfg.Split('\n').Count(l=>l.Trim().StartsWith("CONFIG_ESP_DEFAULT_CPU_FREQ_MHZ_")&&l.Trim().EndsWith("=y"))==1 &&
                    cfg.Contains($"CONFIG_ESP_DEFAULT_CPU_FREQ_MHZ_{value}=y"),target+" generates exactly selected boot rate "+value);
            }
        }
        var s3=P("esp32s3");var timer=new PeripheralConfig{Kind="GPTimer",Instance="GPTimer0"};
        timer.Parameters["ResolutionHz"]="3000000";s3.Peripherals.Add(timer);
        var branch=ClockTreeCatalog.Describe(s3).Branches.Single(b=>b.Peripheral.Instance=="GPTimer0");
        Check(branch.Divider=="÷ 26"&&branch.Rate.Contains("3076923 Hz"),"80 MHz / 3 MHz displays the real integer divisor and resulting rate");
        string generated=ProjectGenerator.Render(s3)["components/esp32mx_config/esp32mx.c"];
        Check(generated.Contains("gptimer_get_resolution(")&&generated.Contains("_actual_hz * 1000000ULL"),"timer alarm uses real driver rate and 64-bit microsecond conversion");
        timer.Parameters["ResolutionHz"]="1000";
        Check(ClockDiagnostic(s3,"预分频"),"80 MHz / 1000 Hz exceeds GPTimer prescaler limit");
        timer.ClockSource="GPTIMER_CLK_SRC_XTAL";timer.Parameters["ResolutionHz"]="30000000";
        Check(ClockDiagnostic(s3,"预分频"),"GPTimer rejects a prescale of one");
        timer.Parameters["ResolutionHz"]="20000000";Check(!ClockDiagnostic(s3,"预分频"),"GPTimer permits minimum prescale of two");
        var c2=P("esp32c2");c2.CpuFrequencyMHz=40;
        Check(ClockDiagnostic(c2,"启动频率"),"C2 rejects FPGA-only 40 MHz on imported projects");
        var c5=P("esp32c5");c5.Kconfig["CONFIG_SECURE_FLASH_ENC_ENABLED"]="y";
        Check(!ClockHardwareRules.CpuFrequencies(c5).Contains(240)&&ClockDiagnostic(c5,"启动频率"),"C5 flash encryption removes 240 MHz");
        var p4=P("esp32p4");p4.Kconfig["CONFIG_ESP32P4_SELECTS_REV_LESS_V3"]="y";
        Check(ClockHardwareRules.CpuFrequencies(p4).SequenceEqual([360])&&ClockDiagnostic(p4,"启动频率"),"P4 pre-v3 blocks 400 without override");
        p4.CpuFrequencyMHz=360;var legacy=ClockTreeCatalog.Describe(p4);
        Check(legacy.Sources["APB"].Hertz==90e6&&legacy.Sources["MEM"].Hertz==180e6,"P4 pre-v3 360 MHz bus tree");
        p4.Kconfig["CONFIG_ESP_FORCE_400MHZ_ON_REV_LESS_V3"]="y";
        Check(ClockHardwareRules.CpuFrequencies(p4).SequenceEqual([360]),"P4 old silicon: Kconfig escape hatch does not override production startup restrictions");
        Check(ClockTreeCatalog.Describe(s3).Sources["RTC_FAST"].Parent=="RC_FAST","application init clock, not silicon reset clock");
        Check(ClockTreeCatalog.TrySelectRtcFast(p4,"CONFIG_RTC_FAST_CLK_SRC_XTAL",out _)&&ClockTreeCatalog.Describe(p4).Sources["RTC_FAST"] is {Parent:"XTAL",Hertz:40000000}&&ProjectGenerator.Render(p4)["sdkconfig.defaults"].Contains("CONFIG_RTC_FAST_CLK_SRC_XTAL=y"),"P4 fast RTC routing updates both clock tree and SDK config");
        Check(ClockTreeCatalog.TrySelectRtcFast(p4,ClockTreeCatalog.Automatic,out _)&&!p4.Kconfig.ContainsKey("CONFIG_RTC_FAST_CLK_SRC_XTAL")&&ClockTreeCatalog.Describe(p4).Sources["RTC_FAST"].Parent=="RC_FAST","returning to default restores fast RC");
        Check(!ClockTreeCatalog.TrySelectRtcFast(s3,"CONFIG_RTC_FAST_CLK_SRC_XTAL",out _)&&!s3.Kconfig.ContainsKey("CONFIG_RTC_FAST_CLK_SRC_XTAL"),"S3 fixed RTC fast source cannot be overwritten");
        var s31=P("esp32s31");s31.CpuFrequencyMHz=240;
        var tree31=ClockTreeCatalog.Describe(s31);
        Check(ClockHardwareRules.CpuFrequencies(s31).SequenceEqual([240,320])&&tree31.Cpu.Parent=="PLL_F240M"&&tree31.Sources["APB"].Hertz==40e6,"S31 240 MHz is a real startup choice with the correct clock path");
        s31.CpuFrequencyMHz=320;tree31=ClockTreeCatalog.Describe(s31);
        Check(tree31.Cpu.Parent=="CPLL"&&Math.Abs(tree31.Sources["SYS"].Hertz!.Value-320e6/3)<1,"S31 320 MHz RTC SDK clock path");
        var classic=P("esp32");Check(ClockTreeCatalog.Describe(classic).Sources["XTAL"].Hertz==40e6,"classic ESP32 SDK default is 40 MHz");
        Check(ClockTreeCatalog.TrySelectXtal(classic,"CONFIG_XTAL_FREQ_AUTO",out _)&&ClockTreeCatalog.SelectedXtal(classic)=="CONFIG_XTAL_FREQ_AUTO"&&ClockTreeCatalog.Describe(classic).Sources["XTAL"].Hertz is null,"explicit detection remains unknown until measured");
        Check(ClockTreeCatalog.TrySelectXtal(classic,ClockTreeCatalog.Automatic,out _)&&!classic.Kconfig.ContainsKey("CONFIG_XTAL_FREQ_AUTO")&&ClockTreeCatalog.Describe(classic).Sources["XTAL"].Hertz==40e6,"return to SDK default clears autodetect");
        classic.Kconfig["CONFIG_XTAL_FREQ_24"]="y";
        Check(ClockDiagnostic(classic,"CONFIG_XTAL_FREQ_24"),"unsupported crystal imported from raw Kconfig is rejected");
        classic.Kconfig.Clear();classic.Kconfig["CONFIG_XTAL_FREQ_26"]="y";classic.Kconfig["CONFIG_XTAL_FREQ_40"]="y";
        Check(ClockDiagnostic(classic,"多个选项"),"mutually exclusive crystal choices cannot be emitted simultaneously");
        c2.CpuFrequencyMHz=120;c2.Pins.Add(new(){Pin=0,Function="GPIO_Input"});
        Check(!ClockTreeCatalog.TrySelectRtc(c2,"CONFIG_RTC_CLK_SRC_EXT_OSC",out string msg)&&msg.Contains("GPIO0")&&c2.Kconfig.Count==0,"C2 external oscillator conflict leaves project unchanged");
        c2.Kconfig["CONFIG_RTC_CLK_SRC_EXT_OSC"]="y";Check(ClockDiagnostic(c2,"GPIO0"),"later GPIO allocation also blocks generation");
        var c6=P("esp32c6");
        Check(!ClockTreeCatalog.RtcChoices(c6).Contains("CONFIG_RTC_CLK_SRC_INT_RC32K"),"C6 unrecommended RC32K hidden without consent");
        c6.Kconfig["CONFIG_RTC_CLK_SRC_INT_RC32K"]="y";Check(ClockDiagnostic(c6,"CONFIG_RTC_CLK_SRC_INT_RC32K"),"C6 raw unsupported oscillator rejected");
        c6.Kconfig["CONFIG_RTC_CLK_SRC_USE_DANGEROUS_RC32K_ALLOWED"]="y";
        Check(ClockTreeCatalog.RtcChoices(c6).Contains("CONFIG_RTC_CLK_SRC_INT_RC32K"),"C6 v5 explicit prerequisite permits RC32K");
        if(!string.IsNullOrWhiteSpace(discovered)&&File.Exists(Path.Combine(discovered,"components","esp_system","port","soc","esp32c2","Kconfig.cpu")))
        {
            var real=P("esp32c2");real.SdkPath=discovered;
            Check(ClockHardwareRules.CpuFrequencies(real).SequenceEqual([80,120]),"installed SDK independently confirms C2 production choices");
        }
        return checks;
    }
}