using ESP32CubeMX.Core;
using System.Text.RegularExpressions;
using System.Text.Json;
using System.Globalization;

if (args.Length < 2) throw new ArgumentException("Usage: <fresh output> <official ESP-IDF root> [more SDK roots]");
var output=Path.GetFullPath(args[0]); Directory.CreateDirectory(output);
if(Directory.EnumerateFileSystemEntries(output).Any()) throw new IOException("A fresh output folder is required.");
var rows=new List<object>(); var errors=new List<string>(); int checks=0,compares=0,skipped=0,scenarios=0;
void Check(bool ok,string label){checks++;if(!ok){errors.Add(label);Console.Error.WriteLine("FAIL "+label);}}
const string cal="CONFIG_RTC_CLK_CAL_CYCLES", flash="CONFIG_ESPTOOLPY_FLASHFREQ", ram="CONFIG_SPIRAM_SPEED";
string Snap(ProjectConfig p)=>JsonSerializer.Serialize(p);
bool S(ProjectConfig p,string key,string value)=>EspClockSdkCatalog.TrySet(p,key,value,out _);
bool E(ProjectConfig p,string key,string value)=>EspClockEngineering.TrySet(p,key,value,out _);
ProjectConfig P(string id,string sdk){var p=new ProjectConfig{Target=id,Name="clock_matrix",SdkPath=sdk,PackageId=PackageCatalog.ForTarget(id).First().Id};p.CpuFrequencyMHz=ClockHardwareRules.CpuFrequencies(p).Max();return p;}
foreach(var sdk in args.Skip(1)){
 string version=SdkRunner.ReadVersion(sdk)??throw new IOException("No SDK version: "+sdk);
 foreach(var chip in ChipCatalog.All){
  string tag=version+" / "+chip.Target;string k=Path.Combine(sdk,"components","esp_hw_support","port",chip.Target,"Kconfig.rtc");
  if(!IdfVersionSupport.SupportsTarget(version,chip.Target)||!File.Exists(k)){
   var unsupported=new ProjectConfig{Target=chip.Target,CpuFrequencyMHz=chip.CpuFrequenciesMHz.Last(),SdkPath=sdk};
   var unchanged=Snap(unsupported);
   Check(EspClockSdkCatalog.Fields(unsupported).All(f=>f.Id!=cal)&&!S(unsupported,cal,"512")&&Snap(unsupported)==unchanged,tag+" do not claim an unavailable SDK target");
   rows.Add(new{tag,status="SDK target not supported"});skipped++;continue;
  }
  scenarios++;
  var p=P(chip.Target,sdk); var old=Snap(p);
  var fields=EspClockSdkCatalog.Fields(p);
  Check(old==Snap(p),tag+" reading editable fields must not modify the user's default project");
  Check(fields.Select(f=>f.Id).Distinct().Count()==fields.Count,tag+" field IDs unique");
  var sdkText=File.ReadAllText(k);
  var block=Regex.Match(sdkText,@"(?ms)^config RTC_CLK_CAL_CYCLES\s*\r?\n(?<range>.*?)(?=^(?:choice|config|endmenu)\b|\z)").Groups["range"].Value;
  if(block.Length==0){Check(fields.All(f=>f.Id!=cal),tag+" absent calibration register not editable");continue;}
  Check(fields.Any(f=>f.Id==cal),tag+" SDK exposes RTC calibration");
  int cases=0;
  foreach(Match line in Regex.Matches(block,@"(?m)^\s*range (\d+) (\d+) if ([A-Z0-9_| ]+)\s*$")){
   int lower=int.Parse(line.Groups[1].Value),upper=int.Parse(line.Groups[2].Value);
   foreach(var symbol in line.Groups[3].Value.Split("||",StringSplitOptions.RemoveEmptyEntries|StringSplitOptions.TrimEntries)){
    var t=P(chip.Target,sdk);string choice="CONFIG_"+symbol;
    if(!ClockTreeCatalog.RtcChoices(t).Contains(choice))continue;
    // Use real user-facing source routing; bonded pads/conflicts can exclude an option on a given concrete package.
    if(!ClockTreeCatalog.TrySelectRtc(t,choice,out var why)){rows.Add(new{tag,choice,status="Not available on this package",why});continue;}
    cases++;compares++;
    Check(S(t,cal,lower.ToString())&&t.Kconfig.GetValueOrDefault(cal)==lower.ToString(),tag+" "+choice+" lower="+lower);
    Check(S(t,cal,upper.ToString())&&t.Kconfig.GetValueOrDefault(cal)==upper.ToString(),tag+" "+choice+" upper="+upper);
    var fingerprint=Snap(t);
    foreach(var bad in new[]{"-1",(upper+1).ToString(),"1e3","NaN","2 MHz"})Check(!S(t,cal,bad)&&Snap(t)==fingerprint,tag+" "+choice+" invalid unchanged: "+bad);
    Check(S(t,cal,"")&&!t.Kconfig.ContainsKey(cal),tag+" reset calibration overrides without writing a default");
   }
  }
  Check(cases>0,tag+" exercised at least one official calibration range");
  rows.Add(new{tag,status="compared",sourceRanges=cases,exposed=fields.Select(f=>f.Id).ToArray(),cpuMHz=ClockHardwareRules.CpuFrequencies(p)});
 }
}
var sdk55=args.Skip(1).FirstOrDefault(x=>(SdkRunner.ReadVersion(x)??"").Contains("5.5"))??throw new ArgumentException("Include an ESP-IDF v5.5 installation");
var s3=P("esp32s3",sdk55);
Check(E(s3,"DfsEnabled","1")&&E(s3,"DfsMinMHz","４０ MHz")&&s3.Power.MinimumMHz==40,"ESP32-S3 runtime XTAL 40 MHz accepted separately from boot options");
var fp=Snap(s3);Check(!E(s3,"DfsMinMHz","37 MHz")&&Snap(s3)==fp,"ESP32-S3 unsupported DFS 37 MHz preserves value");
Check(E(s3,"DfsLightSleep","1")&&s3.Power.AutomaticLightSleep,"DFS automatic Light-sleep editable");
Check(!ClockValueEditor.TryXtal(s3,"26 MHz",out _),"S3 immutable external XTAL");
Check(S(s3,cal,"2048")&&S(s3,flash,"40 MHz"),"set distinct RTC and Flash fields");
Check(!S(s3,ram,"40 MHz"),"PSRAM off cannot set speed");
if(s3.EnablePsram){throw new Exception("Invalid fixture");}
var userPath=Path.Combine(output,"user.espmx");ProjectStore.Save(s3,userPath);var copy=ProjectStore.Load(userPath);
Check(copy.Kconfig.GetValueOrDefault(cal)=="2048" && copy.Kconfig.GetValueOrDefault(flash+"_40M")=="y" && copy.Power.MinimumMHz==40,"reload keeps RTC, Flash and dynamic floor");
string dest=Path.Combine(output,"firmware");ProjectGenerator.Generate(copy,dest);
ProjectGenerator.Generate(copy,Path.Combine(output,"sdk-build-firmware"));
var defaults=File.ReadAllText(Path.Combine(dest,"sdkconfig.defaults"));var src=File.ReadAllText(Path.Combine(dest,"components","esp32mx_config","esp32mx.c"));
Check(defaults.Contains(cal+"=2048")&&defaults.Contains(flash+"_40M=y"),"RTC + Flash reach SDK config");
Check(defaults.Contains("CONFIG_PM_ENABLE=y")&&defaults.Contains("CONFIG_FREERTOS_USE_TICKLESS_IDLE=y")&&src.Contains("esp_pm_configure")&&Regex.IsMatch(src,@"\.min_freq_mhz\s*=\s*40\b"),"runtime DFS and tickless requirements emitted");
Check(S(copy,cal,"")&&S(copy,flash,""),"restore RTC + Flash to SDK default");
ProjectGenerator.Generate(copy,dest);defaults=File.ReadAllText(Path.Combine(dest,"sdkconfig.defaults"));
Check(!defaults.Contains(cal+"=")&&!defaults.Contains(flash+"_40M=y"),"regeneration removes both stale user overrides");
var timber=P("esp32s3",sdk55);timber.Peripherals.Add(new(){Kind="GPTimer",Instance="GPTIMER0",ClockSource="GPTIMER_CLK_SRC_APB",Parameters={{"ResolutionHz","1000000"}}});
Check(E(timber,"GPTIMER0.Prescaler","26")&&timber.Peripherals[0].Parameters["ResolutionHz"]=="3076923","S3 GPTimer: /26 from 80 MHz requests driver-accurate integer target");
var pathT=Path.Combine(output,"typed-divider.espmx");ProjectStore.Save(timber,pathT);var tback=ProjectStore.Load(pathT);
Check(EspClockEngineering.Fields(tback).Single(x=>x.Id=="GPTIMER0.Prescaler").Value=="26","save/reopen recomputes same divider");
Check(ClockValueEditor.TryRate(tback,"GPTIMER0","2 MHz",out _)&&EspClockEngineering.Fields(tback).Single(x=>x.Id=="GPTIMER0.Prescaler").Value=="40","editing target instead recomputes /40");
var beforeBad=Snap(tback);Check(!E(tback,"GPTIMER0.Prescaler","1")&&Snap(tback)==beforeBad,"invalid divider never commits a partial change");
var cpuBefore=ClockTreeCatalog.Describe(tback).Cpu; Check(ClockValueEditor.TryCpu(tback,"160 MHz",out _)&&ClockTreeCatalog.Describe(tback).Cpu.Hertz==160000000&&ClockTreeCatalog.Describe(tback).Cpu.Relation.Contains("3")&&cpuBefore.Hertz!=160000000,"CPU target 160 changes PLL route divider on current chip");
var esp32=P("esp32",sdk55);Check(ClockValueEditor.TryXtal(esp32,"26 MHz",out _)&&ClockTreeCatalog.Describe(esp32).Sources["XTAL"].Hertz==26000000,"ESP32 physically selectable crystal reroutes source; not permitted on fixed S3");
var bogus=Snap(esp32);Check(!S(esp32,"CONFIG_NONEXISTENT_CLOCK_OVERRIDE","1")&&Snap(esp32)==bogus,"unsupported override never creates a fake clock register");

var candidate=P("esp32s3",sdk55);candidate.EnablePsram=true;
Check(S(candidate,ram,"80 MHz"),"PSRAM-on accepts supported 80 MHz");
var previous=Snap(candidate);Check(!S(candidate,ram,"81 MHz")&&Snap(candidate)==previous,"illegal PSRAM speed rejected transactionally");
candidate.EnablePsram=false;Check(ConfigValidator.Validate(candidate).Any(x=>x.Severity=="错误"),"stale forged PSRAM override gets flagged");
File.WriteAllText(Path.Combine(output,"matrix.json"),JsonSerializer.Serialize(new{scenarios,skipped,sourceRanges=compares,checks,failures=errors,targets=rows},new JsonSerializerOptions{WriteIndented=true}));
Console.WriteLine($"Official SDK: {scenarios} target-versions, {skipped} not applicable, {compares} route/ranges; {checks-errors.Count}/{checks} checks. {output}");
return errors.Count==0?0:1;
