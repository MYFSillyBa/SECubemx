using ESP32CubeMX.Core;

if(args.Length is <2 or >3)throw new ArgumentException("Usage: <ESP-IDF 5.5+ checkout> <scratch directory> [ESP-IDF 5.2.7 checkout]");
string sdk=Path.GetFullPath(args[0]), root=Path.GetFullPath(args[1]);
if(!File.Exists(Path.Combine(sdk,"tools","idf.py")))throw new ArgumentException("Expected ESP-IDF checkout.");
Directory.CreateDirectory(root);
void Check(bool ok,string msg){if(!ok)throw new InvalidOperationException(msg);Console.WriteLine("PASS "+msg);}
PeripheralConfig Add(ProjectConfig p,string kind,string src="",params (string key,string value)[] inputs)
{
    var d=new PeripheralConfig{Kind=kind,Instance=PeripheralCatalog.Names(p.Target,kind).First(),ClockSource=src};
    foreach(var (k,v) in inputs)d.Parameters[k]=v;
    if(!PinAllocator.TryAssign(p,PeripheralCatalog.RequiredSignals(d),out string error))throw new InvalidOperationException(error);
    p.Peripherals.Add(d);return d;
}
string Generate(ProjectConfig p)
{
    var dir=Path.Combine(root,p.Target);
    var scratch=Path.Combine(root,p.Target+".espmx");ProjectStore.Save(p,scratch);
    var q=ProjectStore.Load(scratch);ProjectGenerator.Generate(q,dir);
    return File.ReadAllText(Path.Combine(dir,"components","esp32mx_config","esp32mx.c"));
}
var s3=new ProjectConfig{Name="sec_clock_s3",Target="esp32s3",CpuFrequencyMHz=160,SdkPath=sdk,EnablePsram=true,
    Power=new(){DynamicFrequency=true,MinimumMHz=80}};
void Set(ProjectConfig p,string id,string value){if(!EspClockSdkCatalog.TrySet(p,id,value,out string e))throw new InvalidOperationException(e);}
Set(s3,EspClockSdkCatalog.Calibration,"1234");
Set(s3,EspClockSdkCatalog.Flash,"40 MHz");
Set(s3,EspClockSdkCatalog.Ram,"40 MHz");
var i2s=Add(s3,"I2S","I2S_CLK_SRC_EXTERNAL",("Bits","24"),("SampleRate","48000"),("MclkTargetHz","27648000"),("ExternalClockHz","27648000"));
if(!PinAllocator.TryAssign(s3,[i2s.Instance+"_MCLK"],out string pinError))throw new InvalidOperationException(pinError);
Add(s3,"MCPWM","",("ResolutionHz","2000000"),("FrequencyHz","2000"),("DutyPercent","35"),("Complementary","1"),("DeadTimeTicks","3"));
string code=Generate(s3);
Check(code.Contains(".clk_src = I2S_CLK_SRC_EXTERNAL;")&&code.Contains(".ext_clk_freq_hz = 27648000;"),"I2S routes a real external 27.648MHz MCLK input");
Check(code.Contains(".mclk_multiple = I2S_MCLK_MULTIPLE_576;"),"I2S requests 576*Fs (24-bit)");
Check(code.Contains(".resolution_hz = 2000000, .period_ticks = 1000,"),"MCPWM 2MHz / 1000 ticks = 2kHz");
Check(code.Contains(".posedge_delay_ticks = 6")&&code.Contains(".negedge_delay_ticks = 6"),"legacy 3 us deadtime is 6 ticks at 2MHz");
Check(code.Contains(".max_freq_mhz = 160, .min_freq_mhz = 80"),"PM applies upper and lower rates");
i2s.Parameters.Remove("MclkMultiple");
i2s.Parameters["MclkTargetHz"]="27648000";
Check(ProjectGenerator.Render(s3)["components/esp32mx_config/esp32mx.c"].Contains(".mclk_multiple = I2S_MCLK_MULTIPLE_576;"),"target 27.648MHz / retained 48kHz automatically emits official I2S_MCLK_MULTIPLE_576");
i2s.Parameters["MclkMultiple"]="384";
Check(ConfigValidator.Validate(s3).Any(d=>d.Severity=="错误"),"contradictory user MCLK locks block generation");
Check(i2s.Parameters["MclkMultiple"]=="384" && i2s.Parameters["SampleRate"]=="48000","checking does not silently change a locked ratio or sample rate");
i2s.Parameters.Remove("MclkMultiple");i2s.Parameters.Remove("MclkTargetHz");i2s.Parameters.Remove("ExternalClockHz");i2s.ClockSource="";
Check(ProjectGenerator.Render(s3)["components/esp32mx_config/esp32mx.c"].Contains(".mclk_multiple = I2S_MCLK_MULTIPLE_384;"),"old 24-bit projects use a compatible implicit MCLK");
i2s.Parameters["Bits"]="16";
foreach(var (target,ratio) in new[]{(18432000,384),(12288000,256)}){
    i2s.Parameters["MclkTargetHz"]=target.ToString();
    Check(ProjectGenerator.Render(s3)["components/esp32mx_config/esp32mx.c"].Contains($".mclk_multiple = I2S_MCLK_MULTIPLE_{ratio};"),$"16-bit at 48kHz: {target}Hz target automatically yields {ratio}x");
}
var c6=new ProjectConfig{Name="sec_clock_c6",Target="esp32c6",CpuFrequencyMHz=160,SdkPath=sdk};
Set(c6,EspClockSdkCatalog.Calibration,"777");
Add(c6,"ULP");Add(c6,"LP_UART","LP_UART_SCLK_XTAL_D2");Add(c6,"LP_I2C","LP_I2C_SCLK_XTAL_D2");
Add(c6,"TWAI","TWAI_CLK_SRC_XTAL");
code=Generate(c6);
Check(code.Contains(".lp_uart_source_clk = LP_UART_SCLK_XTAL_D2"),"C6 LP_UART connects XTAL/2");
Check(code.Contains(".i2c_src_clk = LP_I2C_SCLK_XTAL_D2"),"C6 LP_I2C connects XTAL/2");
Check(code.Contains(".clk_src = TWAI_CLK_SRC_XTAL"),"C6 TWAI connects XTAL");
var p4=new ProjectConfig{Name="sec_clock_p4",Target="esp32p4",CpuFrequencyMHz=160,SdkPath=sdk};
p4.CpuFrequencyMHz=ClockHardwareRules.CpuFrequencies(p4).First();
Add(p4,"MIPI_CSI","MIPI_CSI_PHY_CLK_SRC_PLL_F25M");
code=Generate(p4);Check(code.Contains(".clk_src = MIPI_CSI_PHY_CLK_SRC_PLL_F25M,"),"P4 MIPI CSI PHY routes 25MHz");
if(args.Length==3){
    var legacy=new ProjectConfig{Name="legacy_i2s",Target="esp32s3",CpuFrequencyMHz=160,SdkPath=Path.GetFullPath(args[2])};
    var old=Add(legacy,"I2S","",("Bits","24"),("SampleRate","48000"),("MclkMultiple","576"));
    Check(ConfigValidator.Validate(legacy).Any(d=>d.Severity=="错误"),"IDF 5.2.7 rejects 576x absent from its public header");
    old.Parameters["MclkMultiple"]="384";
    Check(!ConfigValidator.Validate(legacy).Any(d=>d.Severity=="错误"),"IDF 5.2.7 accepts supported 384x at 24 bits");
}
Console.WriteLine($"Generated SDK projects: {root}");