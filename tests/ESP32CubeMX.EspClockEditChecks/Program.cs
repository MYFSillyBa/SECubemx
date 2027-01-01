using ESP32CubeMX.Core;

int count=0;
void Check(bool pass,string name){if(!pass)throw new InvalidOperationException(name);Console.WriteLine("PASS "+name);count++;}
foreach(var row in new (string input,string unit,int expected)[]{(" 160 ","MHz",160),("160 MHz","MHz",160),("160000 kHz","MHz",160),("160000000 Hz","MHz",160),("44.1 kHz","Hz",44100),("0.5 MHz","Hz",500000),("115.2 kbaud","baud",115200),("１２．５ ｋＨｚ","Hz",12500),("2147483647 Hz","Hz",int.MaxValue),("20 MHz","kHz",20000)})
    Check(ClockValueEditor.TryNumber(row.input,row.unit,out var value)&&value==row.expected,"exact | "+row.input+" -> "+value+" "+row.unit);
foreach(var x in new[]{""," ","0","-1","+1","40.5","159.999999999999999999999999999999999999","1e2","nan","inf","0xA0","160,0","1 MHz MHz","300 baud","2147483648","999999999999999999999999999999999999999"})
    Check(!ClockValueEditor.TryNumber(x,"MHz",out _),"reject | "+x);
Check(!ClockValueEditor.TryNumber("115 kHz","baud",out _),"UART rejects data rate with frequency unit");
var sdk=args.FirstOrDefault()??SdkRunner.Discover()??throw new InvalidOperationException("Pass an installed ESP-IDF directory");
ProjectConfig P(string target,int freq)=>new(){Target=target,Name="clock_input_check",PackageId=PackageCatalog.ForTarget(target).First().Id,CpuFrequencyMHz=freq,SdkPath=sdk};
foreach(var chip in ChipCatalog.All)
{
    var candidate=P(chip.Target,chip.CpuFrequenciesMHz.Max());
    foreach(int mhz in ClockHardwareRules.CpuFrequencies(candidate))
        Check(ClockValueEditor.TryCpu(candidate,mhz+" MHz",out _)&&ClockTreeCatalog.Describe(candidate).Cpu.Hertz==mhz*1e6,chip.Target+" | "+mhz+" MHz");
    int original=candidate.CpuFrequencyMHz;
    Check(!ClockValueEditor.TryCpu(candidate,"23",out _)&&candidate.CpuFrequencyMHz==original,"unsupported value preserves "+chip.Target);
}
var p=P("esp32s3",240);
p.Power.DynamicFrequency=true;p.Power.MinimumMHz=160;
Check(!ClockValueEditor.TryCpu(p,"80 MHz",out _)&&p.CpuFrequencyMHz==240,"DFS conflict leaves CPU unchanged");
p.Power.DynamicFrequency=false;
Check(ClockValueEditor.TryCpu(p,"160 MHz",out _)&&ClockTreeCatalog.Describe(p).Cpu.Relation=="÷ 3","typed CPU recomputes divider");
Check(!ClockValueEditor.TryXtal(p,"26 MHz",out _),"S3 fixed oscillator is not writable");
Check(!ClockValueEditor.CrystalEditable(ClockTreeCatalog.Describe(p)),"no fake crystal editor on fixed S3");
Check(!ClockValueEditor.CrystalEditable(ClockTreeCatalog.Describe(P("esp32c5",160))),"automatic-only C5 has no tunable crystal");
var esp=P("esp32",160);
Check(ClockValueEditor.CrystalEditable(ClockTreeCatalog.Describe(esp)),"selectable ESP32 crystal is editable");
Check(ClockValueEditor.TryXtal(esp,"26 MHz",out _)&&ClockTreeCatalog.Describe(esp).Sources["XTAL"].Hertz==26000000,"typed ESP32 XTAL");
Check(!ClockValueEditor.TryXtal(esp,"37 MHz",out _)&&ClockTreeCatalog.SelectedXtal(esp)=="CONFIG_XTAL_FREQ_26","bad crystal input is not committed");
Check(ClockValueEditor.TryXtal(esp,"SDK 默认",out _)&&ClockTreeCatalog.SelectedXtal(esp)==ClockTreeCatalog.Automatic,"explicit SDK default clears override");
p.Pins.Add(new(){Pin=6,Function="UART1_TX"});p.Pins.Add(new(){Pin=7,Function="UART1_RX"});
Check(ClockValueEditor.TryRate(p,"UART1","460.8 kbaud",out _)&&p.Peripherals.Single().Parameters["BaudRate"]=="460800","rate materializes pin-inferred UART");
Check(!ClockValueEditor.TryRate(p,"UART1","99999999 baud",out _)&&p.Peripherals.Single().Parameters["BaudRate"]=="460800","bounds reject without mutation");
Check(!ClockValueEditor.TryRate(p,"SPI2","1 MHz",out _),"editing never enables an absent peripheral");
Check(ClockValueEditor.RateField(new(){Kind="SPI",Instance="SPI2",Parameters={{"Role","1"}}})==null,"external SPI is read-only");
Check(ClockValueEditor.RateField(new(){Kind="I2C",Instance="I2C0",Parameters={{"Role","1"}}})==null,"external I2C is read-only");
Check(ClockValueEditor.RateField(new(){Kind="ADC",Instance="ADC1"})==null,"oneshot ADC is read-only");
Check(ClockValueEditor.PeripheralChoice(" xtal ",["UART_SCLK_APB","UART_SCLK_XTAL"])=="UART_SCLK_XTAL","simple UART source names resolve exactly");
Check(ClockValueEditor.PeripheralChoice("apb",["LEDC_USE_APB_CLK"])=="LEDC_USE_APB_CLK","simple LEDC source name");
Check(ClockValueEditor.PeripheralChoice("XT",["SPI_CLK_SRC_XTAL"])==null,"partial peripheral names are not guessed");
Check(ClockValueEditor.PeripheralChoice("APB",["DEMO1_CLK_SRC_APB","DEMO2_CLK_SRC_APB"])==null,"ambiguous short source is not guessed");
var choices=ClockTreeCatalog.RtcChoices(p);
Check(ClockValueEditor.MatchChoice("ext_crys",choices,x=>x,"CONFIG_RTC_CLK_SRC_")=="CONFIG_RTC_CLK_SRC_EXT_CRYS","RTC accepts unambiguous short SDK name");
Check(ClockValueEditor.MatchChoice("EXT",choices,x=>x,"CONFIG_RTC_CLK_SRC_")==null,"RTC rejects ambiguous abbreviated source");
string dir=Path.Combine(Path.GetTempPath(),"secubemx-clock-input-"+Guid.NewGuid().ToString("N"));Directory.CreateDirectory(dir);
ProjectStore.Save(p,Path.Combine(dir,"draft.espmx"));var loaded=ProjectStore.Load(Path.Combine(dir,"draft.espmx"));
Check(loaded.CpuFrequencyMHz==160&&loaded.Peripherals.Single().Parameters["BaudRate"]=="460800","save/reopen preserves typed inputs");
var output=Path.Combine(dir,"firmware");
ProjectGenerator.Generate(loaded,output);
Check(File.ReadAllText(Path.Combine(output,"sdkconfig.defaults")).Contains("CONFIG_ESP_DEFAULT_CPU_FREQ_MHZ_160=y"),"on-disk defaults reflect 160 MHz");
Check(File.ReadAllText(Path.Combine(output,"components","esp32mx_config","esp32mx.c")).Contains("460800"),"on-disk UART source uses 460800 baud");
Check(ClockValueEditor.TryCpu(loaded,"80 MHz",out _)&&ClockValueEditor.TryRate(loaded,"UART1","230400",out _),"second edit accepted");
ProjectGenerator.Generate(loaded,output);
var final=ProjectStore.Load(Path.Combine(output,"project.espmx"));var defaults=File.ReadAllText(Path.Combine(output,"sdkconfig.defaults"));
Check(final.CpuFrequencyMHz==80&&defaults.Contains("CONFIG_ESP_DEFAULT_CPU_FREQ_MHZ_80=y")&&!defaults.Contains("CONFIG_ESP_DEFAULT_CPU_FREQ_MHZ_160=y"),"regeneration removes stale CPU defaults");
Check(File.ReadAllText(Path.Combine(output,"components","esp32mx_config","esp32mx.c")).Contains("230400"),"regeneration updates UART source");
await SdkConsoleChecks.Run(dir,Check);
Console.WriteLine($"{count}/{count} checks | {output}");
