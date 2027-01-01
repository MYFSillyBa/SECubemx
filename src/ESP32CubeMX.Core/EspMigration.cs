using System.Text.Json;
using System.Text.RegularExpressions;

namespace ESP32CubeMX.Core;

public sealed record MigrationMapping(string Item,string Source,string Destination,string State,string Detail);
public sealed record EspMigrationResult(ProjectConfig Project,IReadOnlyList<MigrationMapping> Mappings,IReadOnlyList<Diagnostic> Diagnostics)
{
    public bool Ready=>Diagnostics.All(d=>d.Severity!="错误")&&Mappings.All(m=>m.State!="待处理");
}

public static class EspMigration
{
    public static EspMigrationResult Plan(ProjectConfig source,string target,string packageId,string sdkPath)
    {
        var xinpian=ChipCatalog.Get(target);
        var fengzhuang=PackageCatalog.ForTarget(target).Single(p=>p.Id==packageId);
        var next=JsonSerializer.Deserialize<ProjectConfig>(JsonSerializer.Serialize(source,ProjectStore.Json),ProjectStore.Json)!;
        next.Name=source.Name.Length>53?source.Name[..53]+"_migrated":source.Name+"_migrated";
        next.Target=target;next.PackageId=packageId;next.SdkPath=sdkPath;next.Framework=ProjectFrameworks.EspIdf;
        next.CpuFrequencyMHz=xinpian.CpuFrequenciesMHz.Contains(source.CpuFrequencyMHz)?source.CpuFrequencyMHz:xinpian.CpuFrequenciesMHz.Max();
        next.FlashSizeMb=fengzhuang.IntegratedFlashMb>0?fengzhuang.IntegratedFlashMb:source.FlashSizeMb;
        next.EnablePsram=fengzhuang.IntegratedPsramMb>0;next.OctalMemory=fengzhuang.OctalMemoryRequired;
        next.EnableWifi=source.EnableWifi&&xinpian.Wifi;next.EnableBluetooth=source.EnableBluetooth&&xinpian.Bluetooth;
        next.Pins=[];next.Peripherals=[];next.SchematicSync=null;next.BoardDevices=[];next.ApplicationActions=[];
        next.Verification=new(){InterruptBudgetUs=source.Verification.InterruptBudgetUs};next.Kconfig=[];next.Power.MinimumMHz=xinpian.CpuFrequenciesMHz.Min();next.Power.WakeupGpio=-1;
        var mappings=new List<MigrationMapping>();
        void Note(string item,string before,string after,string state,string detail)=>mappings.Add(new(item,before,after,state,detail));
        Note("主控",source.Target,target,"已迁移","目标封装重新匹配，CPU 频率 "+next.CpuFrequencyMHz+" MHz。");
        if(source.Kconfig.TryGetValue("CONFIG_FREERTOS_HZ",out string? tick)&&int.TryParse(tick,out int tickHz)&&tickHz is >=100 and <=1000)next.Kconfig["CONFIG_FREERTOS_HZ"]=tick;
        if(source.EnableWifi&&!next.EnableWifi||source.EnableBluetooth&&!next.EnableBluetooth)Note("无线功能","已启用","部分关闭","待处理","新目标不支持原来的无线能力。");
        MigrationImpact.AdaptTasks(source,next,mappings);
        if(source.Power.SleepMode!="None"&&source.Power.WakeupGpio>=0)Note("唤醒源",source.Power.WakeupGpio.ToString(),"待分配","待处理","目标芯片 RTC/LP 唤醒能力需重新校验。");
        var shiliJi=new Dictionary<string,string>(StringComparer.Ordinal);
        var used=new HashSet<string>();
        foreach(var waishe in ConfigValidator.EffectivePeripherals(source))
        {
            var available=PeripheralCatalog.Names(target,waishe.Kind).Where(i=>!used.Contains(i)).ToArray();
            string? instance=available.Contains(waishe.Instance)?waishe.Instance:available.FirstOrDefault();
            if(instance is null||!PeripheralCatalog.Definitions.ContainsKey(waishe.Kind))
            {Note("外设",waishe.Instance,"无","待处理","目标芯片不存在对应实例。");continue;}
            if(IdfVersionSupport.TryResolve(next,out var profile,out _)&&!PeripheralCatalog.CanGenerate(target,waishe.Kind,profile))
            {Note("外设",waishe.Instance,"无","待处理","目标 SDK 尚无生成适配。");continue;}
            used.Add(instance);shiliJi[waishe.Instance]=instance;
            var copy=JsonSerializer.Deserialize<PeripheralConfig>(JsonSerializer.Serialize(waishe))!;
            copy.Instance=instance;
            if(copy.ClockSource.Length>0&&!ClockCatalog.Options(next,copy.Kind).Contains(copy.ClockSource)){Note("外设时钟",waishe.ClockSource,"SDK 自动","待处理",instance+" 时钟源不同。");copy.ClockSource="";}
            if(copy.Kind=="UART"&&ConfigValidator.Number(copy,"DmaMode",0)>0&&!PeripheralCatalog.SupportsUartDma(next)){copy.Parameters["DmaMode"]="0";Note("UART DMA",waishe.Instance,instance,"待处理","目标不支持原 UHCI 模式。");}
            if(copy.Kind=="RMTTX"||copy.Kind=="RMTRX")if(ConfigValidator.Number(copy,"Dma",0)>0&&HardwareDatabase.Get(target).Count("RMT_SUPPORT_DMA")==0){copy.Parameters["Dma"]="0";Note("RMT DMA",waishe.Instance,instance,"待处理","目标不支持 RMT DMA。");}
            next.Peripherals.Add(copy);Note("外设",waishe.Instance,instance,"已迁移","参数将按新目标重新校验。");
        }
        var pinMap=new Dictionary<int,int>();
        var occupied=new HashSet<int>();
        foreach(var original in source.Pins.OrderByDescending(p=>p.Locked).ThenBy(p=>p.Function.StartsWith("ADC")?0:1).ThenBy(p=>p.Pin))
        {
            string function=original.Function;
            if(!function.StartsWith("GPIO_")&&!DedicatedPinFunctions.IsDedicated(function))
            {
                string instance=Regex.Match(function,@"^(.+?\d+)_").Groups[1].Value;
                if(!shiliJi.TryGetValue(instance,out string? replacement)){Note("GPIO"+original.Pin,function,"无","待处理","相应外设未迁移。");continue;}
                function=replacement+function[instance.Length..];
            }
            var possible=PinAllocator.Candidates(next,function).Where(p=>!occupied.Contains(p)).ToArray();
            if(original.Locked&&!possible.Contains(original.Pin)){Note("锁定 GPIO"+original.Pin,original.Function,"无","待处理","目标无法保持锁定的 GPIO 编号。");continue;}
            if(possible.Length==0){Note("GPIO"+original.Pin,original.Function,"无","待处理","目标没有空闲且兼容的引脚。");continue;}
            int chosen=possible.Contains(original.Pin)?original.Pin:possible[0];
            var copy=JsonSerializer.Deserialize<PinAssignment>(JsonSerializer.Serialize(original))!;copy.Pin=chosen;copy.Function=function;
            var shijiZhi=xinpian.Pins.Single(p=>p.Number==chosen);
            if(!shijiZhi.HasPull&&(copy.PullUp||copy.PullDown)){copy.PullUp=copy.PullDown=false;Note("上下拉",original.Pin.ToString(),chosen.ToString(),"待处理","目标焊盘不具备内部上下拉。");}
            next.Pins.Add(copy);pinMap[original.Pin]=chosen;occupied.Add(chosen);
            Note("GPIO"+original.Pin,original.Function,$"GPIO{chosen} / {function}",chosen==original.Pin&&function==original.Function?"已迁移":"重新布线","请将目标原理图与新引脚对应。");
        }
        foreach(var qijian in source.BoardDevices)
        {
            if(qijian.Pins.Values.Any(n=>!pinMap.ContainsKey(n))||qijian.BusInstance.Length>0&&!shiliJi.ContainsKey(qijian.BusInstance))
            {Note("板级器件",qijian.Name,"无","待处理","引脚或总线尚未迁移。");continue;}
            var copy=JsonSerializer.Deserialize<BoardDeviceConfig>(JsonSerializer.Serialize(qijian))!;
            copy.Pins=copy.Pins.ToDictionary(p=>p.Key,p=>pinMap[p.Value]);
            if(copy.BusInstance.Length>0)copy.BusInstance=shiliJi[copy.BusInstance];
            copy.AutoDiscovered=false;next.BoardDevices.Add(copy);
        }
        foreach(var caozuo in source.ApplicationActions)
        {
            if(!next.BoardDevices.Any(d=>d.Name==caozuo.Device)||caozuo.OutputDevice.Length>0&&!next.BoardDevices.Any(d=>d.Name==caozuo.OutputDevice))
            {Note("业务动作",caozuo.Name,"无","待处理","依赖板级设备没有迁移。");continue;}
            next.ApplicationActions.Add(JsonSerializer.Deserialize<ApplicationAction>(JsonSerializer.Serialize(caozuo))!);
        }
        string xtal=ClockTreeCatalog.SelectedXtal(source),rtc=ClockTreeCatalog.SelectedRtc(source);
        if(xtal!=ClockTreeCatalog.Automatic&&!ClockTreeCatalog.TrySelectXtal(next,xtal,out string xtalError))
            Note("主晶振",xtal,ClockTreeCatalog.Automatic,"待处理",xtalError);
        if(rtc!=ClockTreeCatalog.Automatic&&!ClockTreeCatalog.TrySelectRtc(next,rtc,out string rtcError))
            Note("RTC 时钟",rtc,ClockTreeCatalog.Automatic,"待处理",rtcError);
        var remaining=source.Kconfig.Keys.Where(k=>!next.Kconfig.ContainsKey(k)).ToArray();
        if(remaining.Length>0)Note("SDK 自定义配置",$"{remaining.Length} 项","待适配","待处理","目标 SDK 需重新核对 "+string.Join(", ",remaining.Take(8)));
        if(source.Verification.EnableTargetAgent)Note("硬件测试","已启用","关闭","待处理","新硬件需确认测试接线后重新启用。");
        mappings.AddRange(MigrationImpact.Compare(source,next,shiliJi));
        return new(next,mappings,ConfigValidator.Validate(next));
    }
}
