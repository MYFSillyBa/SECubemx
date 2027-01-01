using System.Text.Json;
using System.Text.Json.Nodes;

namespace ESP32CubeMX.Core;

public sealed record AiProjectResult(bool Ok,string Message,object? Data=null,ProjectConfig? ChangedProject=null)
{
    public string ToToolOutput()=>JsonSerializer.Serialize(new{ok=Ok,message=Message,data=Data},AiToolCatalog.Json);
}

/// <summary>Allowlisted project operations used by the AI assistant. Changes are made on a copy and validated before commit.</summary>
public static class AiProjectTools
{
    public static AiProjectResult Execute(string name,string arguments,ProjectConfig? current)
    {
        try
        {
            var canshuJi=JsonNode.Parse(arguments,new JsonNodeOptions{PropertyNameCaseInsensitive=true}) as JsonObject??throw new ArgumentException("工具参数必须是 JSON 对象。");
            return name switch
            {
                "get_catalog"=>Catalog(canshuJi),
                "get_project"=>current is null?new(true,"尚未打开工程。",new{hasProject=false}):new(true,"当前工程配置。",Describe(current)),
                "inspect_hardware"=>Inspect(canshuJi,current),
                "search_datasheet"=>current is null?new(false,"请先打开工程。"):jsqjsc(canshuJi,current),
                "analyze_timing"=>current is null?new(false,"请先打开工程。"):new(true,"任务时序分析完成。",RtosTiming.Analyze(current)),
                "simulate_firmware"=>current is null?new(false,"请先打开工程。"):SimulateFirmware(current),
                "preview_migration"=>current is null?new(false,"请先打开工程。"):ylqy(canshuJi,current),
                "create_project"=>Create(canshuJi),
                "apply_configuration"=>current is null?new(false,"请先创建或打开工程。\n") : Apply(canshuJi,current),
                _=>new(false,$"不支持工具 {name}。")
            };
        }
        catch(Exception cuowu) when(cuowu is JsonException or ArgumentException or InvalidOperationException or IOException or FormatException or OverflowException)
        {
            return new(false,cuowu.Message);
        }
    }

    private static AiProjectResult jsqjsc(JsonObject args,ProjectConfig project)
    {
        Keys(args,["query","part"]);string chaxun=RequiredText(args,"query");string? bujian=Text(args,"part");
        var excerpts=project.Datasheets.Where(d=>bujian is null||d.Part.Contains(bujian,StringComparison.OrdinalIgnoreCase))
            .SelectMany(d=>DatasheetLibrary.Search(d,chaxun,limit:6)).OrderByDescending(e=>e.Score).Take(12).ToArray();
        return new(true,"手册检索完成。",excerpts);
    }

    private static AiProjectResult SimulateFirmware(ProjectConfig project)
    {
        var report=FirmwareSimulation.Run(project);
        return new(report.Passed,$"仿真 {report.Scenarios.Count(s=>s.Passed)}/{report.Scenarios.Count} 通过。",new{report.HasUnsimulatedExtension,scenarios=report.Scenarios.Select(s=>new{s.Name,s.Passed,s.Assertions,s.Jobs,s.Detail})});
    }
    private static AiProjectResult ylqy(JsonObject args,ProjectConfig project)
    {
        Keys(args,["target","packageId","sdkPath"]);
        string mubiao=RequiredText(args,"target");
        if(mubiao.Equals(Stm32Migration.Target,StringComparison.OrdinalIgnoreCase))
            return new(true,"STM32 迁移预览完成。",Stm32Migration.Plan(project));
        mubiao=Target(mubiao);var fengzhuang=Package(mubiao,RequiredText(args,"packageId"));
        var plan=EspMigration.Plan(project,mubiao,fengzhuang.Id,Text(args,"sdkPath")??project.SdkPath);
        return new(true,"ESP 迁移预览完成。",new{plan.Ready,plan.Mappings,plan.Diagnostics});
    }

    private static string? Text(JsonObject obj,string key)=>obj[key]?.GetValue<string>();
    private static string RequiredText(JsonObject obj,string key)=>Text(obj,key) is {Length:>0} zhi?zhi:throw new ArgumentException($"缺少 {key} 参数。");
    private static bool Flag(JsonObject obj,string key,bool fallback=false)=>obj[key]?.GetValue<bool>()??fallback;
    private static string Target(string value)=>ChipCatalog.All.FirstOrDefault(c=>c.Target.Equals(value.Replace("-","").Replace(" ",""),StringComparison.OrdinalIgnoreCase))?.Target??throw new ArgumentException($"未知芯片 {value}，请查询芯片目录。");

    private static DevicePackage Package(string target,string? value)
    {
        var fengzhuangJi=PackageCatalog.ForTarget(target);
        return string.IsNullOrWhiteSpace(value)?fengzhuangJi.First():fengzhuangJi.FirstOrDefault(p=>p.Id.Equals(value,StringComparison.OrdinalIgnoreCase)||p.Name.Equals(value,StringComparison.OrdinalIgnoreCase))??throw new ArgumentException($"{target} 没有该封装 {value}。");
    }

    private static void Keys(JsonObject input,IEnumerable<string> allowed)
    {
        foreach(string jian in input.Select(pair=>pair.Key))if(!allowed.Contains(jian,StringComparer.OrdinalIgnoreCase))throw new ArgumentException($"不支持参数 {jian}。");
    }

    private static object PackageInfo(DevicePackage p)=>new{p.Id,p.Name,p.PackageType,p.HasVerifiedPinout,p.IntegratedFlashMb,p.IntegratedPsramMb,p.OctalMemoryRequired,p.Geometry.WidthMm,p.Geometry.HeightMm,Pads=p.Pins.Count};

    private static AiProjectResult Catalog(JsonObject args)
    {
        Keys(args,["target"]);
        string? qingqiuZhi=Text(args,"target");
        string? mubiao=string.IsNullOrWhiteSpace(qingqiuZhi)?null:Target(qingqiuZhi);
        var chips=ChipCatalog.All.Where(c=>mubiao is null||c.Target==mubiao).Select(chip=>new{chip.Target,chip.Name,chip.Description,chip.CpuFrequenciesMHz,chip.CoreCount,chip.Wifi,chip.Bluetooth,PlatformIO=ProjectFrameworks.SupportsPlatformIO(chip.Target),Packages=mubiao is null?null:PackageCatalog.ForTarget(chip.Target).Select(PackageInfo).ToArray()}).ToArray();
        var sdks=SdkRunner.DiscoverAll().Select(s=>new{s.Path,s.Version,SupportedTargets=IdfVersionSupport.SupportedTargets(s.Version)}).ToArray();
        return new(true,"芯片目录及本机 SDK。",new{chips,sdks,frameworks=new[]{ProjectFrameworks.EspIdf,ProjectFrameworks.PlatformIO}});
    }

    private static ProjectConfig xjpz(string target,DevicePackage package,string framework,string? sdk,string? name)
    {
        var xinpian=ChipCatalog.Get(target);
        if(!ProjectFrameworks.IsKnown(framework))throw new ArgumentException("开发框架应为 ESP-IDF 或 PlatformIO。");
        if(framework==ProjectFrameworks.PlatformIO&&!ProjectFrameworks.SupportsPlatformIO(target))throw new ArgumentException("当前芯片没有 PlatformIO 开发板适配，请选择 ESP-IDF。");
        if(framework==ProjectFrameworks.EspIdf)
        {
            sdk??=SdkRunner.DiscoverAll().FirstOrDefault(s=>IdfVersionSupport.SupportsTarget(s.Version,target))?.Path;
            if(target is not ("esp32h4" or "esp32h21")&&(sdk is null||!IdfVersionSupport.SupportsTarget(SdkRunner.ReadVersion(sdk),target)))throw new ArgumentException("没有选择支持该芯片的 ESP-IDF SDK，请查询 SDK 目录或打开安装 SDK 页面。");
        }
        else sdk="";
        return new ProjectConfig{Name=name??"MyESP32Project",Target=target,PackageId=package.Id,Framework=framework,SdkPath=sdk??"",CpuFrequencyMHz=xinpian.CpuFrequenciesMHz.Max(),FlashSizeMb=package.IntegratedFlashMb>0?package.IntegratedFlashMb:4,EnablePsram=package.IntegratedPsramMb>0,OctalMemory=package.OctalMemoryRequired,Power=new(){MinimumMHz=xinpian.CpuFrequenciesMHz.Min()}};
    }

    private static AiProjectResult Create(JsonObject args)
    {
        Keys(args,["target","packageId","framework","sdkPath","name"]);
        string mubiao=Target(RequiredText(args,"target"));var fengzhuang=Package(mubiao,RequiredText(args,"packageId"));
        var gongcheng=xjpz(mubiao,fengzhuang,Text(args,"framework")??ProjectFrameworks.EspIdf,Text(args,"sdkPath"),Text(args,"name"));
        var cuowuJi=ConfigValidator.Validate(gongcheng).Where(d=>d.Severity=="错误").ToArray();
        if(cuowuJi.Length>0&&fengzhuang.HasVerifiedPinout)return new(false,"工程基本配置不合法。",cuowuJi);
        if(!ProjectNames.IsEspProjectName(gongcheng.Name))return new(false,"工程名应以英文字母开头，只含字母、数字、_ 或 -。");
        return new(true,$"已创建 {fengzhuang.Name} 工程。",Describe(gongcheng),gongcheng);
    }

    private static AiProjectResult Inspect(JsonObject args,ProjectConfig? current)
    {
        Keys(args,["target","packageId","kind","pin","signal","kconfigQuery"]);
        string mubiao=Target(Text(args,"target")??current?.Target??throw new ArgumentException("请先提供目标芯片。"));
        var fengzhuang=Package(mubiao,Text(args,"packageId")??(current?.Target==mubiao?current.PackageId:null));
        var chip=ChipCatalog.Get(mubiao);
        var shangxiawen=current?.Target==mubiao&&PackageCatalog.ForProject(current).Id==fengzhuang.Id?current:new ProjectConfig{Target=mubiao,PackageId=fengzhuang.Id,CpuFrequencyMHz=chip.CpuFrequenciesMHz.Max(),SdkPath=SdkRunner.DiscoverAll().FirstOrDefault(s=>IdfVersionSupport.SupportsTarget(s.Version,mubiao))?.Path??"",EnablePsram=fengzhuang.IntegratedPsramMb>0,OctalMemory=fengzhuang.OctalMemoryRequired};
        IdfVersionSupport.TryResolve(shangxiawen,out var peizhiZiliao,out _);
        string? leibie=Text(args,"kind");
        int? tongyongYinjiao=args["pin"]?.GetValue<int>();
        string? xinhao=Text(args,"signal");
        string? chaxun=Text(args,"kconfigQuery");
        if(tongyongYinjiao is int yinjiao)
        {
            var definition=chip.Pins.FirstOrDefault(p=>p.Number==yinjiao)??throw new ArgumentException("当前芯片不存在该 GPIO。");
            return new(true,$"GPIO{yinjiao} 能力。",new{definition,exposed=PackageCatalog.IsExposed(shangxiawen,yinjiao),memoryReserved=ConfigValidator.IsMemoryReserved(shangxiawen,yinjiao),assignment=shangxiawen.Pins.FirstOrDefault(p=>p.Pin==yinjiao)});
        }
        if(xinhao is not null)
        {
            var houxuanJi=PinAllocator.Candidates(shangxiawen,xinhao).Select(n=>new{gpio=n,note=chip.Pins.First(p=>p.Number==n).Note,route=PinRouting.Describe(shangxiawen,n,xinhao).Label,usedBy=shangxiawen.Pins.FirstOrDefault(p=>p.Pin==n)?.Function,locked=shangxiawen.Pins.FirstOrDefault(p=>p.Pin==n)?.Locked??false});
            return new(true,$"{xinhao} 的引脚候选。",houxuanJi);
        }
        if(chaxun is not null)
        {
            if(string.IsNullOrWhiteSpace(shangxiawen.SdkPath))return new(false,"请先选择本机 ESP-IDF SDK。");
            return new(true,"SDK Kconfig 搜索结果。",KconfigCatalog.Read(shangxiawen.SdkPath,mubiao).Where(option=>JsonSerializer.Serialize(option).Contains(chaxun,StringComparison.OrdinalIgnoreCase)).Take(40).ToArray());
        }
        if(leibie is not null&&leibie!="GPIO")
        {
            if(!PeripheralCatalog.Definitions.TryGetValue(leibie,out var schema))return new(false,"未知外设类型，请查询芯片外设列表。");
            var instances=PeripheralCatalog.Names(mubiao,leibie);
            return new(true,$"{leibie} 配置定义。",new{schema,instances,canGenerate=peizhiZiliao is not null&&PeripheralCatalog.CanGenerate(mubiao,leibie,peizhiZiliao),clockSources=ClockCatalog.Options(shangxiawen,leibie),uartDmaSupported=leibie=="UART"&&PeripheralCatalog.SupportsUartDma(shangxiawen),uhciControllers=leibie=="UART"?PeripheralCatalog.UartDmaControllers(mubiao):0,configured=ConfigValidator.EffectivePeripherals(shangxiawen).Where(p=>p.Kind==leibie)});
        }
        return new(true,"芯片硬件资源。",new{chip.Target,chip.Name,package=PackageInfo(fengzhuang),chip.CpuFrequenciesMHz,chip.CoreCount,chip.Wifi,chip.Bluetooth,pins=fengzhuang.Pins.Select(p=>new{p.Number,p.Name,p.Gpio,p.Category,note=p.Gpio is int n?chip.Pins.FirstOrDefault(c=>c.Number==n)?.Note:null}),peripherals=PeripheralCatalog.Instances(mubiao).Select(p=>new{kind=p.Key,instances=PeripheralCatalog.Names(mubiao,p.Key),mode=PeripheralCatalog.Definitions[p.Key].Mode,canGenerate=peizhiZiliao is not null&&PeripheralCatalog.CanGenerate(mubiao,p.Key,peizhiZiliao)})});
    }

    public static object Describe(ProjectConfig project)
    {
        var config=JsonSerializer.SerializeToNode(project,AiToolCatalog.Json)!.AsObject();
        var wireless=config["wireless"]!.AsObject();
        foreach(string key in new[]{"staPassword","apPassword"})if(wireless[key]?.GetValue<string>().Length>0)wireless[key]="[已配置，隐藏]";
        var kconfig=config["kconfig"]!.AsObject();
        foreach(string key in kconfig.Select(pair=>pair.Key).Where(k=>k.Contains("PASSWORD",StringComparison.OrdinalIgnoreCase)||k.Contains("SECRET",StringComparison.OrdinalIgnoreCase)||k.Contains("TOKEN",StringComparison.OrdinalIgnoreCase)||k.Contains("KEY",StringComparison.OrdinalIgnoreCase)).ToArray())kconfig[key]="[已配置，隐藏]";
        return new{hasProject=true,config,package=PackageInfo(PackageCatalog.ForProject(project)),effectivePeripherals=ConfigValidator.EffectivePeripherals(project),partitionLayout=ConfigValidator.EffectivePartitions(project),resources=ResourceAllocation.Describe(project),diagnostics=ConfigValidator.Validate(project)};
    }

    private static T Merge<T>(T existing,JsonObject patch,IEnumerable<string>? allowed=null)
    {
        var jiedian=JsonSerializer.SerializeToNode(existing,AiToolCatalog.Json)!.AsObject();
        Keys(patch,allowed??jiedian.Select(p=>p.Key));
        foreach(var peidui in patch)
        {
            if(peidui.Value is null)throw new ArgumentException($"参数 {peidui.Key} 不能为 null。");
            string jian=jiedian.Select(p=>p.Key).First(k=>k.Equals(peidui.Key,StringComparison.OrdinalIgnoreCase));
            jiedian[jian]=peidui.Value.DeepClone();
        }
        return jiedian.Deserialize<T>(AiToolCatalog.Json)??throw new InvalidOperationException("配置内容为空。");
    }

    private static List<T> dqlb<T>(JsonNode value)=>value.Deserialize<List<T>>(AiToolCatalog.Json)??throw new ArgumentException("列表内容为空。");
    private static JsonObject Patch(JsonNode value)=>value as JsonObject??throw new ArgumentException("配置项必须是对象。");

    private static AiProjectResult Apply(JsonObject args,ProjectConfig current)
    {
        Keys(args,["options","pins","peripherals","power","wireless","watchdog","partitions","tasks","rtosObjects","components","boardDevices","applicationActions","kconfig","removeKconfig","autoReassign"]);
        var xiayiXiang=JsonSerializer.Deserialize<ProjectConfig>(JsonSerializer.Serialize(current,ProjectStore.Json),ProjectStore.Json)!;
        if(args["options"] is JsonNode xuanxiang)xiayiXiang=Merge(xiayiXiang,Patch(xuanxiang),AiToolCatalog.OptionNames);
        if(args["power"] is JsonNode power)xiayiXiang.Power=Merge(xiayiXiang.Power,Patch(power));
        if(args["wireless"] is JsonNode wifi)
        {
            foreach(string key in new[]{"staPassword","apPassword"})if(Patch(wifi)[key]?.GetValue<string>()=="[已配置，隐藏]")throw new ArgumentException("密码占位文字不能写入工程，请保留原值。");
            xiayiXiang.Wireless=Merge(xiayiXiang.Wireless,Patch(wifi));
        }
        if(args["watchdog"] is JsonNode watchdog)xiayiXiang.Watchdog=Merge(xiayiXiang.Watchdog,Patch(watchdog));
        if(args["partitions"] is JsonNode partitions)xiayiXiang.Partitions=dqlb<PartitionConfig>(partitions);
        if(args["tasks"] is JsonNode renwuJi)xiayiXiang.Tasks=dqlb<TaskConfig>(renwuJi);
        if(args["rtosObjects"] is JsonNode rtos)xiayiXiang.RtosObjects=dqlb<RtosObjectConfig>(rtos);
        if(args["components"] is JsonNode zujianJi)xiayiXiang.Components=dqlb<ComponentDependency>(zujianJi);
        if(args["boardDevices"] is JsonNode banQijianjihe)xiayiXiang.BoardDevices=dqlb<BoardDeviceConfig>(banQijianjihe);
        if(args["applicationActions"] is JsonNode applicationActions)xiayiXiang.ApplicationActions=dqlb<ApplicationAction>(applicationActions);
        if(args["kconfig"] is JsonNode kconfig)foreach(var peidui in Patch(kconfig))
        {
            string zhi=peidui.Value?.GetValue<string>()??throw new ArgumentException("Kconfig 值不能为空。");
            if(zhi=="[已配置，隐藏]")throw new ArgumentException("敏感 Kconfig 占位文字不能写入工程。");
            xiayiXiang.Kconfig[peidui.Key]=zhi;
        }
        if(args["removeKconfig"] is JsonNode removeKconfig)foreach(string key in dqlb<string>(removeKconfig))xiayiXiang.Kconfig.Remove(key);
        var auto=new List<PeripheralConfig>();
        if(args["peripherals"] is JsonArray waisheJi)foreach(var item in waisheJi)gxws(xiayiXiang,Patch(item!),auto);
        if(args["pins"] is JsonArray yinjiaoJi)
        {
            var yijianXiang=new HashSet<int>();
            foreach(var item in yinjiaoJi)
            {
                var patch=Patch(item!);int yinjiao=patch["pin"]?.GetValue<int>()??throw new ArgumentException("引脚操作缺少 pin。");
                if(!yijianXiang.Add(yinjiao))throw new ArgumentException($"GPIO{yinjiao} 在本次操作中重复。");
                var yiyouXiang=xiayiXiang.Pins.FirstOrDefault(p=>p.Pin==yinjiao);
                if(yiyouXiang?.Locked==true&&patch["locked"]?.GetValue<bool>()!=false)throw new ArgumentException($"GPIO{yinjiao} 已锁定，请先明确解锁。");
                var fuben=(JsonObject)patch.DeepClone();fuben.Remove("remove");
                if(Flag(patch,"remove")){if(yiyouXiang is not null)xiayiXiang.Pins.Remove(yiyouXiang);continue;}
                var changed=Merge(yiyouXiang??new PinAssignment{Pin=yinjiao},fuben);
                if(yiyouXiang is not null)xiayiXiang.Pins.Remove(yiyouXiang);
                xiayiXiang.Pins.Add(changed);
            }
        }
        if(!PinAllocator.TryAssign(xiayiXiang,auto.SelectMany(peripheral=>MissingSignals(xiayiXiang,peripheral)),out string assignError))return new(false,assignError);
        if(Flag(args,"autoReassign")&&!PinAllocator.TryReassign(xiayiXiang,out string yuanyin))return new(false,yuanyin);
        var zhiqianZhi=ConfigValidator.Validate(current).Where(d=>d.Severity=="错误").Select(d=>d.Message).ToHashSet();
        var cuowuJi=ConfigValidator.Validate(xiayiXiang).Where(d=>d.Severity=="错误"&&!zhiqianZhi.Contains(d.Message)).ToArray();
        if(cuowuJi.Length>0)return new(false,"配置存在新增错误，未提交。请修正后重新提交完整操作。",cuowuJi);
        return new(true,ConfigValidator.Validate(xiayiXiang).Any(d=>d.Severity=="错误")?"已应用配置，仍存在原有校验错误。":"配置变更已通过校验。",Describe(xiayiXiang),xiayiXiang);
    }

    private static void gxws(ProjectConfig project,JsonObject patch,List<PeripheralConfig> auto)
    {
        Keys(patch,["kind","instance","clockSource","parameters","devices","enabled","autoAssign"]);
        string shili=RequiredText(patch,"instance");
        string leibie=Text(patch,"kind")??PeripheralCatalog.Instances(project.Target).Keys.FirstOrDefault(k=>PeripheralCatalog.Names(project.Target,k).Contains(shili))??throw new ArgumentException($"无法识别外设实例 {shili}。");
        if(!PeripheralCatalog.IsAvailable(project.Target,leibie,shili))throw new ArgumentException($"当前芯片不支持 {shili}。");
        var yiyouXiang=project.Peripherals.FirstOrDefault(p=>p.Instance==shili);
        if(!Flag(patch,"enabled",true))
        {
            if(project.Pins.Any(p=>p.Locked&&p.Function.StartsWith(shili+"_")))throw new ArgumentException($"{shili} 有锁定引脚，不能直接关闭。");
            if(yiyouXiang is not null)project.Peripherals.Remove(yiyouXiang);
            project.Pins.RemoveAll(p=>p.Function.StartsWith(shili+"_"));return;
        }
        var peizhi=yiyouXiang??new PeripheralConfig{Kind=leibie,Instance=shili};
        if(patch["clockSource"] is not null)peizhi.ClockSource=Text(patch,"clockSource")??"";
        if(patch["parameters"] is JsonObject zhiJi)
        {
            var yunxuXiang=PeripheralCatalog.Definitions[leibie].Parameters.Select(p=>p.Key).ToArray();
            foreach(var peidui in zhiJi)
            {
                string jian=yunxuXiang.FirstOrDefault(k=>k.Equals(peidui.Key,StringComparison.OrdinalIgnoreCase))??throw new ArgumentException($"{shili} 不支持参数 {peidui.Key}。");
                if(peidui.Value is null)throw new ArgumentException($"{shili}.{jian} 不可为空。");
                peizhi.Parameters[jian]=peidui.Value is JsonValue v&&v.TryGetValue<string>(out var wenben)?wenben:peidui.Value.ToJsonString();
            }
        }
        if(patch["devices"] is JsonNode qijianJi)peizhi.Devices=dqlb<BusDeviceConfig>(qijianJi);
        if(yiyouXiang is null)project.Peripherals.Add(peizhi);
        if(Flag(patch,"autoAssign",true))auto.Add(peizhi);
    }

    private static IReadOnlyList<string> MissingSignals(ProjectConfig project,PeripheralConfig config)
    {
        var xinhaoJi=PeripheralCatalog.RequiredSignals(config).ToList();
        if(config.Kind=="SPI")xinhaoJi.AddRange(config.Devices.Select(device=>$"{config.Instance}_CS{device.ChipSelect}"));
        if(config.Kind is "ADC" or "Touch"&&!project.Pins.Any(p=>p.Function.StartsWith(config.Instance+"_")))
        {
            var houxuanXiang=ChipCatalog.Get(project.Target).Pins.SelectMany(p=>p.Functions).Distinct().FirstOrDefault(f=>f.StartsWith(config.Instance+"_",StringComparison.Ordinal)&&ConfigValidator.SuggestPin(project,f).HasValue);
            if(houxuanXiang is null)throw new ArgumentException($"{config.Instance} 无可用通道。");
            xinhaoJi.Add(houxuanXiang);
        }
        return xinhaoJi;
    }
}
