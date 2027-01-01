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
        var xiayiXiang=JsonSerializer.Deserialize<ProjectConfig>(JsonSerializer.Serialize(source,ProjectStore.Json),ProjectStore.Json)!;
        xiayiXiang.Name=source.Name.Length>53?source.Name[..53]+"_migrated":source.Name+"_migrated";
        xiayiXiang.Target=target;xiayiXiang.PackageId=packageId;xiayiXiang.SdkPath=sdkPath;xiayiXiang.Framework=ProjectFrameworks.EspIdf;
        xiayiXiang.CpuFrequencyMHz=xinpian.CpuFrequenciesMHz.Contains(source.CpuFrequencyMHz)?source.CpuFrequencyMHz:xinpian.CpuFrequenciesMHz.Max();
        xiayiXiang.FlashSizeMb=fengzhuang.IntegratedFlashMb>0?fengzhuang.IntegratedFlashMb:source.FlashSizeMb;
        xiayiXiang.EnablePsram=fengzhuang.IntegratedPsramMb>0;xiayiXiang.OctalMemory=fengzhuang.OctalMemoryRequired;
        xiayiXiang.EnableWifi=source.EnableWifi&&xinpian.Wifi;xiayiXiang.EnableBluetooth=source.EnableBluetooth&&xinpian.Bluetooth;
        xiayiXiang.Pins=[];xiayiXiang.Peripherals=[];xiayiXiang.SchematicSync=null;xiayiXiang.BoardDevices=[];xiayiXiang.ApplicationActions=[];
        xiayiXiang.Verification=new(){InterruptBudgetUs=source.Verification.InterruptBudgetUs};xiayiXiang.Kconfig=[];xiayiXiang.Power.MinimumMHz=xinpian.CpuFrequenciesMHz.Min();xiayiXiang.Power.WakeupGpio=-1;
        var mappings=new List<MigrationMapping>();
        void Note(string item,string before,string after,string state,string detail)=>mappings.Add(new(item,before,after,state,detail));
        Note("主控",source.Target,target,"已迁移","目标封装重新匹配，CPU 频率 "+xiayiXiang.CpuFrequencyMHz+" MHz。");
        if(source.Kconfig.TryGetValue("CONFIG_FREERTOS_HZ",out string? tick)&&int.TryParse(tick,out int tickHz)&&tickHz is >=100 and <=1000)xiayiXiang.Kconfig["CONFIG_FREERTOS_HZ"]=tick;
        if(source.EnableWifi&&!xiayiXiang.EnableWifi||source.EnableBluetooth&&!xiayiXiang.EnableBluetooth)Note("无线功能","已启用","部分关闭","待处理","新目标不支持原来的无线能力。");
        MigrationImpact.AdaptTasks(source,xiayiXiang,mappings);
        if(source.Power.SleepMode!="None"&&source.Power.WakeupGpio>=0)Note("唤醒源",source.Power.WakeupGpio.ToString(),"待分配","待处理","目标芯片 RTC/LP 唤醒能力需重新校验。");
        var shiliJi=new Dictionary<string,string>(StringComparer.Ordinal);
        var yishiyongXiang=new HashSet<string>();
        foreach(var waishe in ConfigValidator.EffectivePeripherals(source))
        {
            var keyongXiang=PeripheralCatalog.Names(target,waishe.Kind).Where(i=>!yishiyongXiang.Contains(i)).ToArray();
            string? instance=keyongXiang.Contains(waishe.Instance)?waishe.Instance:keyongXiang.FirstOrDefault();
            if(instance is null||!PeripheralCatalog.Definitions.ContainsKey(waishe.Kind))
            {Note("外设",waishe.Instance,"无","待处理","目标芯片不存在对应实例。");continue;}
            if(IdfVersionSupport.TryResolve(xiayiXiang,out var peizhiZiliao,out _)&&!PeripheralCatalog.CanGenerate(target,waishe.Kind,peizhiZiliao))
            {Note("外设",waishe.Instance,"无","待处理","目标 SDK 尚无生成适配。");continue;}
            yishiyongXiang.Add(instance);shiliJi[waishe.Instance]=instance;
            var copy=JsonSerializer.Deserialize<PeripheralConfig>(JsonSerializer.Serialize(waishe))!;
            copy.Instance=instance;
            if(copy.ClockSource.Length>0&&!ClockCatalog.Options(xiayiXiang,copy.Kind).Contains(copy.ClockSource)){Note("外设时钟",waishe.ClockSource,"SDK 自动","待处理",instance+" 时钟源不同。");copy.ClockSource="";}
            if(copy.Kind=="UART"&&ConfigValidator.Number(copy,"DmaMode",0)>0&&!PeripheralCatalog.SupportsUartDma(xiayiXiang)){copy.Parameters["DmaMode"]="0";Note("UART DMA",waishe.Instance,instance,"待处理","目标不支持原 UHCI 模式。");}
            if(copy.Kind=="RMTTX"||copy.Kind=="RMTRX")if(ConfigValidator.Number(copy,"Dma",0)>0&&HardwareDatabase.Get(target).Count("RMT_SUPPORT_DMA")==0){copy.Parameters["Dma"]="0";Note("RMT DMA",waishe.Instance,instance,"待处理","目标不支持 RMT DMA。");}
            xiayiXiang.Peripherals.Add(copy);Note("外设",waishe.Instance,instance,"已迁移","参数将按新目标重新校验。");
        }
        var yinjiaoYingshe=new Dictionary<int,int>();
        var occupied=new HashSet<int>();
        foreach(var yuanshiXiang in source.Pins.OrderByDescending(p=>p.Locked).ThenBy(p=>p.Function.StartsWith("ADC")?0:1).ThenBy(p=>p.Pin))
        {
            string gongneng=yuanshiXiang.Function;
            if(!gongneng.StartsWith("GPIO_")&&!DedicatedPinFunctions.IsDedicated(gongneng))
            {
                string instance=Regex.Match(gongneng,@"^(.+?\d+)_").Groups[1].Value;
                if(!shiliJi.TryGetValue(instance,out string? replacement)){Note("GPIO"+yuanshiXiang.Pin,gongneng,"无","待处理","相应外设未迁移。");continue;}
                gongneng=replacement+gongneng[instance.Length..];
            }
            var possible=PinAllocator.Candidates(xiayiXiang,gongneng).Where(p=>!occupied.Contains(p)).ToArray();
            if(yuanshiXiang.Locked&&!possible.Contains(yuanshiXiang.Pin)){Note("锁定 GPIO"+yuanshiXiang.Pin,yuanshiXiang.Function,"无","待处理","目标无法保持锁定的 GPIO 编号。");continue;}
            if(possible.Length==0){Note("GPIO"+yuanshiXiang.Pin,yuanshiXiang.Function,"无","待处理","目标没有空闲且兼容的引脚。");continue;}
            int yixuanzeXiang=possible.Contains(yuanshiXiang.Pin)?yuanshiXiang.Pin:possible[0];
            var copy=JsonSerializer.Deserialize<PinAssignment>(JsonSerializer.Serialize(yuanshiXiang))!;copy.Pin=yixuanzeXiang;copy.Function=gongneng;
            var shijiZhi=xinpian.Pins.Single(p=>p.Number==yixuanzeXiang);
            if(!shijiZhi.HasPull&&(copy.PullUp||copy.PullDown)){copy.PullUp=copy.PullDown=false;Note("上下拉",yuanshiXiang.Pin.ToString(),yixuanzeXiang.ToString(),"待处理","目标焊盘不具备内部上下拉。");}
            xiayiXiang.Pins.Add(copy);yinjiaoYingshe[yuanshiXiang.Pin]=yixuanzeXiang;occupied.Add(yixuanzeXiang);
            Note("GPIO"+yuanshiXiang.Pin,yuanshiXiang.Function,$"GPIO{yixuanzeXiang} / {gongneng}",yixuanzeXiang==yuanshiXiang.Pin&&gongneng==yuanshiXiang.Function?"已迁移":"重新布线","请将目标原理图与新引脚对应。");
        }
        foreach(var qijian in source.BoardDevices)
        {
            if(qijian.Pins.Values.Any(n=>!yinjiaoYingshe.ContainsKey(n))||qijian.BusInstance.Length>0&&!shiliJi.ContainsKey(qijian.BusInstance))
            {Note("板级器件",qijian.Name,"无","待处理","引脚或总线尚未迁移。");continue;}
            var copy=JsonSerializer.Deserialize<BoardDeviceConfig>(JsonSerializer.Serialize(qijian))!;
            copy.Pins=copy.Pins.ToDictionary(p=>p.Key,p=>yinjiaoYingshe[p.Value]);
            if(copy.BusInstance.Length>0)copy.BusInstance=shiliJi[copy.BusInstance];
            copy.AutoDiscovered=false;xiayiXiang.BoardDevices.Add(copy);
        }
        foreach(var caozuo in source.ApplicationActions)
        {
            if(!xiayiXiang.BoardDevices.Any(d=>d.Name==caozuo.Device)||caozuo.OutputDevice.Length>0&&!xiayiXiang.BoardDevices.Any(d=>d.Name==caozuo.OutputDevice))
            {Note("业务动作",caozuo.Name,"无","待处理","依赖板级设备没有迁移。");continue;}
            xiayiXiang.ApplicationActions.Add(JsonSerializer.Deserialize<ApplicationAction>(JsonSerializer.Serialize(caozuo))!);
        }
        string xtal=ClockTreeCatalog.SelectedXtal(source),shishiShizhong=ClockTreeCatalog.SelectedRtc(source);
        if(xtal!=ClockTreeCatalog.Automatic&&!ClockTreeCatalog.TrySelectXtal(xiayiXiang,xtal,out string xtalError))
            Note("主晶振",xtal,ClockTreeCatalog.Automatic,"待处理",xtalError);
        if(shishiShizhong!=ClockTreeCatalog.Automatic&&!ClockTreeCatalog.TrySelectRtc(xiayiXiang,shishiShizhong,out string rtcCuowu))
            Note("RTC 时钟",shishiShizhong,ClockTreeCatalog.Automatic,"待处理",rtcCuowu);
        var remaining=source.Kconfig.Keys.Where(k=>!xiayiXiang.Kconfig.ContainsKey(k)).ToArray();
        if(remaining.Length>0)Note("SDK 自定义配置",$"{remaining.Length} 项","待适配","待处理","目标 SDK 需重新核对 "+string.Join(", ",remaining.Take(8)));
        if(source.Verification.EnableTargetAgent)Note("硬件测试","已启用","关闭","待处理","新硬件需确认测试接线后重新启用。");
        mappings.AddRange(MigrationImpact.Compare(source,xiayiXiang,shiliJi));
        return new(xiayiXiang,mappings,ConfigValidator.Validate(xiayiXiang));
    }
}
