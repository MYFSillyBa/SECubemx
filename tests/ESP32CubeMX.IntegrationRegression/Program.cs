using System.Diagnostics;
using System.Text;
using ESP32CubeMX.Core;

// Keep Windows CMake object paths short when verifying an actual ESP-IDF project.
string work=Directory.CreateTempSubdirectory("mxqa-").FullName;
string Option(string key)=>Array.IndexOf(args,key) is var i && i>=0 && i+1<args.Length ? args[i+1] : "";
string compiler=Option("--cc"), sdk=Option("--sdk");
var failures=new List<string>();int passed=0, skipped=0;
void Check(bool test,string description){Console.WriteLine((test?"PASS ":"FAIL ")+description);if(test)passed++;else failures.Add(description);}
Console.WriteLine("OUTPUT "+work);
if(args.Contains("--online")){
    try{
        var choices=await ComponentRegistry.SearchAsync("mqtt","esp32s3");
        var versions=await ComponentRegistry.VersionsAsync("espressif/mqtt","esp32s3");
        Check(choices.Any(x=>x.Name.Equals("espressif/mqtt",StringComparison.OrdinalIgnoreCase)),"public component registry search returns espressif/mqtt for ESP32-S3");
        Check(versions.Count>0&&versions.All(x=>!string.IsNullOrWhiteSpace(x.Version)),"public component registry returns compatible versions: "+versions.Count);
    }catch(HttpRequestException e){skipped++;Console.WriteLine("BLOCKED public Espressif component service: "+e.Message);}
}
{ // Baseline reliability and timing CSV fixtures.
    string csv=Path.Combine(work,"sample.csv");
    void Reject(string payload,Action<string> analyze,string label){
        File.WriteAllText(csv,payload);
        try{analyze(csv);Check(false,"invalid "+label+" was accepted");}catch(InvalidDataException){Check(true,"reject "+label+" with readable validation error");}
        catch(Exception e){Check(false,"reject "+label+" with readable validation error, but got "+e.GetType().Name);}
    }
    string header="TimestampUs,Level\n";
    string faultHeader="Fault,InjectedUs,RecoveredUs,Success\n";
    string traceHeader="Task,Count,MaxExecutionUs,MaxResponseUs,MaxJitterUs,DeadlineMisses,StackWatermark\n";
    Action<string> pulse=f=>ReliabilityAnalysis.AnalyzePulseCsv(f,1000,1,1);
    Action<string> fault=f=>ReliabilityAnalysis.AnalyzeFaultCsv(f,10);
    Reject(header+"0,1,extra\n500,0\n1000,1\n1500,0\n2000,1",pulse,"extra pulse column");
    Reject(header+"0,1\n500\n1000,1\n1500,0\n2000,1",pulse,"missing pulse level");
    Reject(faultHeader+"Bus,0,1000,true,garbage",fault,"extra fault column");
    Reject(faultHeader+",1000,2000,true",fault,"empty fault name");
    Reject(traceHeader+"worker,2,1,2,0,0,4294967296",f=>RtosTiming.ReadTrace(f),"out-of-range 32-bit stack watermark");
    Reject(traceHeader,f=>RtosTiming.ReadTrace(f),"empty RTOS trace");
    File.WriteAllText(csv,traceHeader+"worker,2,1,2,0,0,4294967295");
    try{Check((long)RtosTiming.ReadTrace(csv).Tasks.Single().StackWatermark==4294967295L,"maximum uint32 MCU stack watermark imports");}
    catch(Exception e){Check(false,"maximum uint32 stack watermark import: "+e.GetType().Name);}
    File.WriteAllText(csv,header+"0,1\n250,0\n1000,1\n1250,0\n2000,1");var wave=ReliabilityAnalysis.AnalyzePulseCsv(csv,1000,0,0);
    Check(wave.Passed&&wave.Periods==2&&wave.DutyPercent==25,"valid pulse file exact frequency, two periods, 25% duty");
    File.WriteAllText(csv,faultHeader+"bus,1000,3000,true\nbus,1000,6000,false");
    var summary=ReliabilityAnalysis.AnalyzeFaultCsv(csv,10).Single();Check(!summary.Passed&&summary.Trials==2&&summary.Failed==1&&summary.MaximumRecoveryMs==5,"fault recovery groups trials and preserves true failure");
}
if(args.Contains("--suites"))
{
    if(!Directory.Exists(sdk))throw new ArgumentException("--sdk must point to an ESP-IDF SDK.");
    foreach(var suite in new (string Name,Func<Task<int>> Run)[]{
        ("Schematic EDA",()=>SchematicV071Tests.RunAsync(sdk)),
        ("Engineering",()=>EngineeringTests.RunAsync(work,sdk,args.Contains("--verify-sdk"))),
        ("Portable firmware",()=>PortableFirmwareTests.RunAsync(work,sdk,false,false,compiler.Length>0?compiler:null))})
    {try{int count=await suite.Run();passed+=count;Console.WriteLine($"SUITE {suite.Name}: {count}");}catch(Exception e){Check(false,suite.Name+" / "+e);}}
}

string cache=Path.Combine(work,"manual-cache");string f1=Path.Combine(work,"original.txt"),f2=Path.Combine(work,"renamed.txt");
File.WriteAllText(f1,"CONFIG register at 0x21.\n");File.Copy(f1,f2);
var ref1=DatasheetLibrary.Import(f1,"MCUTEST_A1",cache); var ref2=DatasheetLibrary.Import(f2,"MCUTEST_B2",cache);
Check(ref1.Sha256==ref2.Sha256&&Directory.GetFiles(cache,"*.json").Length==1,"identical datasheet content is stored only once");
Check(DatasheetLibrary.FindRelevant(["MCUTEST_A1"],"register",cache).Any(x=>x.Part=="MCUTEST_A1"),"shared datasheet remains discoverable for first registered part");
Check(DatasheetLibrary.FindRelevant(["MCUTEST_B2"],"register",cache).Any(x=>x.Part=="MCUTEST_B2"),"shared datasheet discoverable for second part");
Check(DatasheetLibrary.Search(ref1,"register",cache).Single().Document=="original.txt"&&DatasheetLibrary.Search(ref2,"register",cache).Single().Document=="renamed.txt","each reference retains its own source document display name");
Check(!DatasheetLibrary.FindRelevant(["UNRELATED9"],"register",cache).Any(),"unrelated part not attributed a shared manual");
string legacy=Path.Combine(work,"legacy-cache");Directory.CreateDirectory(legacy);
string legacyPath=Path.Combine(legacy,ref1.Sha256+".json");File.WriteAllText(legacyPath,System.Text.Json.JsonSerializer.Serialize(new{Part="LEGACY_4",Name="legacy.txt",Sha256=ref1.Sha256,Pages=new[]{new{Number=1,Text="CONFIG register at 0x21.",Ocr=false}}}));
DatasheetLibrary.Import(f1,"NEWPART_3",legacy);
Check(DatasheetLibrary.FindRelevant(["LEGACY_4"],"register",legacy).Single().Document=="legacy.txt","old content-only cache extends without losing its original part");
Parallel.Invoke(()=>DatasheetLibrary.Import(f1,"MIPART_567",legacy),()=>DatasheetLibrary.Import(f2,"MIPART_891",legacy));
Check(DatasheetLibrary.FindRelevant(["MIPART_567","MIPART_891"],"register",legacy).Select(x=>x.Part).Distinct().Count()==2,"concurrent imports retain both part associations");
var imported=new ProjectConfig();DatasheetLibrary.Attach(imported,ref1);DatasheetLibrary.Attach(imported,ref2);
Check(imported.Datasheets.Count==2,"project retains both parts sharing identical manual bytes");
ref1.Facts.Add(new("Register","CONFIG","0x21",1,"CONFIG register at 0x21.",true));
DatasheetLibrary.Attach(imported,DatasheetLibrary.Import(f1,"MCUTEST_A1",cache));
Check(imported.Datasheets.Count==2&&imported.Datasheets.First(d=>d.Part=="MCUTEST_A1").Facts.Any(f=>f.Name=="CONFIG"&&f.Verified),"reimport retains human-reviewed facts without duplicating reference");
string projectFile=Path.Combine(work,"shared-manual.espmx");ProjectStore.Save(imported,projectFile);
var reopened=ProjectStore.Load(projectFile);if(reopened.Datasheets.Count!=2||!reopened.Datasheets.Single(d=>d.Part=="MCUTEST_A1").Facts.Any(f=>f.Name=="CONFIG"&&f.Verified))throw new InvalidOperationException("saved family-manual references or reviewed facts did not round-trip");
SchematicProposal Bus(string clock,params (string Name,int Address)[] devices)=>new(){
    Id="peripheral:I2C0",Category="peripheral",Kind="I2C",Instance="I2C0",ClockSource=clock,
    Confidence=SchematicConfidence.Confirmed,Devices=devices.Select(d=>new BusDeviceConfig{Name=d.Name,Address=d.Address}).ToList()};
SchematicRecognitionResult Recognition(SchematicProposal p)=>new(){
    Snapshot=new(){ProjectId="integration",ProjectName="sync",SchematicUuid="SCH",Hash="sha"},
    SelectedController=new("U1","esp32s3","esp32s3-wroom1","ESP32-S3","fixture",90),Proposals=[p]};
var before=Recognition(Bus("APB",("U2",0x50),("U3",0x51)));
var after=Recognition(Bus("",("U3",0x52)));
var first=SchematicSyncPlanner.CreateProject(before,before.Proposals);
var plan=SchematicSyncPlanner.PlanUpdate(first,after);
Check(plan.Changes.Count==1 && plan.Changes[0].DefaultSelected,"EDA uncomplicated change defaults to selected");
var next=SchematicSyncPlanner.ApplyUpdate(first,plan,plan.Changes.Select(c=>c.Id));
var bus=next.Peripherals.Single();
Check(bus.Devices.Count==1&&bus.Devices.Single().Name=="U3"&&bus.Devices.Single().Address==0x52,
 "EDA accepted bus change removes U2 and changes U3 address; observed "+string.Join(",",bus.Devices.Select(d=>d.Name+"@"+d.Address)));
Check(bus.ClockSource=="","EDA removes old clock source (returns to SDK automatic); observed '"+bus.ClockSource+"'");
Check(first.Peripherals.Single().Devices.Count==2&&first.Peripherals.Single().ClockSource=="APB","EDA source untouched");
first.Peripherals.Single().Devices.Add(new(){Name="LocalOnly",Address=0x65});
var conflict=SchematicSyncPlanner.PlanUpdate(first,after);
Check(conflict.Changes.Single().IsConflict&&!conflict.Changes.Single().DefaultSelected,"EDA hand edit conflicts with changed bus");
var kept=SchematicSyncPlanner.ApplyUpdate(first,conflict,[]);
Check(kept.Peripherals.Single().Devices.Count==3&&kept.SchematicSync!.LastSyncedAt==first.SchematicSync!.LastSyncedAt,"EDA rejected change preserves full project and sync baseline");
var accepted=SchematicSyncPlanner.ApplyUpdate(first,conflict,[conflict.Changes.Single().Id]);
Check(accepted.Peripherals.Single().Devices.Any(d=>d.Name=="LocalOnly")&&accepted.Peripherals.Single().Devices.All(d=>d.Name!="U2"),"EDA accepting conflict keeps locally added unrelated device but removes previously imported device");

var changed=first.Peripherals.Single().Devices.Single(d=>d.Name=="U2");changed.Address=0x67;
first.Peripherals.Single().ClockSource="LOCAL";
var customPlan=SchematicSyncPlanner.PlanUpdate(first,after);
var merged=SchematicSyncPlanner.ApplyUpdate(first,customPlan,[customPlan.Changes.Single().Id]).Peripherals.Single();
Check(merged.Devices.Single(d=>d.Name=="U2").Address==0x67&&merged.ClockSource=="LOCAL","EDA merge preserves a locally customized removed endpoint and independent clock override");

if(compiler.Length>0)
{
    var project=new ProjectConfig{Tasks=[new(){Name="probe",PeriodMs=15,DeadlineMs=15,Core=0,WorstExecutionUs=100}]};
    var (header,source)=RtosTiming.Render(project);
    Directory.CreateDirectory(Path.Combine(work,"freertos"));
    File.WriteAllText(Path.Combine(work,"esp32mx_timing.h"),header);
    File.WriteAllText(Path.Combine(work,"timing.c"),source);
    File.WriteAllText(Path.Combine(work,"freertos","FreeRTOS.h"),"""
        #pragma once
        #include <stdint.h>
        typedef uint32_t TickType_t;
        #ifndef configTICK_RATE_HZ
        #define configTICK_RATE_HZ 100
        #endif
        typedef int portMUX_TYPE;
        #define portMUX_INITIALIZER_UNLOCKED 0
        #define taskENTER_CRITICAL(x) (void)(x)
        #define taskEXIT_CRITICAL(x) (void)(x)
        """);
    File.WriteAllText(Path.Combine(work,"freertos","task.h"),"""
        #pragma once
        #include "FreeRTOS.h"
        TickType_t xTaskGetTickCount(void);
        void vTaskDelayUntil(TickType_t *last, TickType_t period);
        int64_t esp_timer_get_time(void);
        uint32_t uxTaskGetStackHighWaterMark(void *handle);
        """);
    File.WriteAllText(Path.Combine(work,"probe.c"),"#include \"esp32mx_timing.h\"\n#include \"freertos/task.h\"\n"+RtosTiming.RenderTask(project.Tasks[0],0));
    File.WriteAllText(Path.Combine(work,"main.c"),"""
        #include <stdio.h>
        #include <setjmp.h>
        #include <inttypes.h>
        #include "esp32mx_timing.h"
        #include "freertos/task.h"
        void mx_task_probe(void*);
        static jmp_buf jump; static unsigned ticks,iterations;
        TickType_t xTaskGetTickCount(void){return ticks;}
        int64_t esp_timer_get_time(void){return (uint64_t)ticks*1000000/configTICK_RATE_HZ;}
        uint32_t uxTaskGetStackHighWaterMark(void *h){(void)h;return iterations?120:0;}
        void vTaskDelayUntil(TickType_t *last, TickType_t period){*last+=period;ticks=*last;if(++iterations==4000)longjmp(jump,1);}
        int main(void){if(!setjmp(jump))mx_task_probe(NULL);mx_task_timing_t m={0};if(!esp32mx_timing_get(0,&m))return 2;
        printf("%"PRIu64" %"PRId64" %"PRIu64" %u\n",m.count,m.max_jitter_us,m.deadline_misses,(unsigned)m.stack_watermark);esp32mx_timing_record(0,1000,1250,20000,130);if(!esp32mx_timing_get(0,&m)||m.deadline_misses<1||m.max_response_us<19000||m.max_jitter_us<250)return 3;return 0;}
        """);
    async Task<(int Status,string Output)> Run(string exe,params string[] arguments){
        var s=new ProcessStartInfo(exe){WorkingDirectory=work,RedirectStandardOutput=true,RedirectStandardError=true,UseShellExecute=false};
        foreach(string a in arguments)s.ArgumentList.Add(a);
        using var child=Process.Start(s)!;var stdout=child.StandardOutput.ReadToEndAsync();var stderr=child.StandardError.ReadToEndAsync();
        await child.WaitForExitAsync();return (child.ExitCode,(await stdout)+(await stderr));}
    foreach(int hz in new[]{100,333,1000}){
        string exe=Path.Combine(work,"probe"+hz+(OperatingSystem.IsWindows()?".exe":""));
        var build=await Run(compiler,"-std=c11","-Wall","-Wextra","-Werror","-DconfigTICK_RATE_HZ="+hz,"-I.","timing.c","probe.c","main.c","-o",exe);
        Check(build.Status==0,"generated C builds at "+hz+" Hz "+build.Output);if(build.Status!=0)continue;
        var result=await Run(exe);Console.WriteLine($"TRACE {hz}Hz (runs jitter_us misses stack_min) {result.Output.Trim()}");
        Check(result.Status==0,"injected 19 ms response still records a real miss and nonzero jitter at "+hz+" Hz");
        var v=result.Output.Trim().Split(' ');Check(v.Length==4&&v[0]=="4000"&&v[1]=="0"&&v[2]=="0","no artificial timing drift/misses at "+hz+" Hz");
        Check(v.Length==4&&v[3]=="0","true zero stack watermark retained at "+hz+" Hz");
    }
}else{Console.WriteLine("SKIP generated C/FreeRTOS deterministic harness, specify --cc <native GCC>");skipped++;}

Console.WriteLine($"RESULT passed={passed} failed={failures.Count} skipped={skipped}"); return failures.Count==0?0:1;
