using System.Text.Json;

namespace ESP32CubeMX.Core;

public static class MigrationImpact
{
    public static IReadOnlyList<MigrationMapping> Compare(ProjectConfig source,ProjectConfig target,IReadOnlyDictionary<string,string>? instances=null)
    {
        List<MigrationMapping> jieguo=[];
        string Destination(string name)=>instances?.GetValueOrDefault(name)??name;
        void Add(string item,string before,string after,string detail)
        {
            if(before!=after)jieguo.Add(new(item,before,after,"重新校验",detail));
        }
        var jiuShizhong=ClockTreeCatalog.Describe(source);var xinjianShizhong=ClockTreeCatalog.Describe(target);
        Add("时钟 CPU",jiuShizhong.Cpu.Rate,xinjianShizhong.Cpu.Rate,"CPU 时钟变化影响执行预算和任务响应时间。");
        Add("时钟 RTC",jiuShizhong.Rtc.Rate,xinjianShizhong.Rtc.Rate,"重新核对 RTC 及低功耗配置。");
        foreach(var old in jiuShizhong.Branches.Where(b=>b.Enabled))
        {
            var next=xinjianShizhong.Branches.FirstOrDefault(b=>b.Enabled&&b.Peripheral.Instance==Destination(old.Peripheral.Instance));
            Add("外设时钟 "+old.Peripheral.Instance,$"{old.Source} · {old.Rate} · {old.Divider}",next is null?"未配置":$"{next.Source} · {next.Rate} · {next.Divider}","比较实际 SDK 时钟源、输出速率和分频。");
        }
        var jiuDma=ResourceAllocation.GdmaDemand(source);var xinjianDma=ResourceAllocation.GdmaDemand(target);
        Add("GDMA 资源",jiuDma.ToString(),xinjianDma.ToString(),"重新计算 TX/RX 需求及芯片预算。");
        foreach(var old in ResourceAllocation.Describe(source))
        {
            var next=ResourceAllocation.Describe(target).FirstOrDefault(r=>r.Instance==Destination(old.Instance));
            Add("DMA / IRQ "+old.Instance,$"{old.Dma} · {old.Interrupt}",next is null?"未配置":$"{next.Dma} · {next.Interrupt}","联合检查驱动资源与中断策略。");
        }
        foreach(var old in RtosTiming.Analyze(source))
        {
            var next=RtosTiming.Analyze(target).FirstOrDefault(t=>t.Name==old.Name);
            Add("RTOS "+old.Name,Timing(old),next is null?"未配置":Timing(next),"执行预算与核亲和性变化后的响应时间估算。");
        }
        foreach(var wenti in ConfigValidator.Validate(target).Where(d=>d.Severity is "错误" or "警告"))
            jieguo.Add(new(wenti.Category,"配置迁移",wenti.Message,wenti.Severity=="错误"?"待处理":"重新校验",wenti.Suggestion));
        if(target.Firmware is not null&&BoardSupport.Validate(target).Concat(FirmwareProgramRules.Validate(target)).All(d=>d.Severity!="错误"))
        {
            var simulation=FirmwareSimulation.Run(target);
            foreach(var changjing in simulation.Scenarios)
                jieguo.Add(new("业务仿真 "+changjing.Name,"原工程场景",$"{changjing.Assertions.Count(a=>a.Passed)}/{changjing.Assertions.Count} 项通过",changjing.Passed?"已验证":"待处理",changjing.Detail));
        }
        return jieguo;
    }
    private static string Timing(TaskTimingResult result)=>$"Core {result.Core} · WCET {result.ExecutionUs} μs · R={result.ResponseUs?.ToString()??"待测"} μs · {result.State}";

    public static void AdaptTasks(ProjectConfig source,ProjectConfig target,List<MigrationMapping> mappings)
    {
        int cores=ChipCatalog.Get(target.Target).CoreCount;
        double[] load=new double[cores];
        foreach(var renwu in target.Tasks.OrderByDescending(t=>t.Priority))
        {
            var shangyiZhi=source.Tasks.Single(t=>t.Name==renwu.Name);
            int oldCore=renwu.Core,oldExecution=renwu.WorstExecutionUs;
            if(renwu.Core<0||renwu.Core>=cores)renwu.Core=Array.IndexOf(load,load.Min());
            if(renwu.WorstExecutionUs>0&&source.CpuFrequencyMHz!=target.CpuFrequencyMHz)
                renwu.WorstExecutionUs=(int)Math.Min(int.MaxValue,Math.Ceiling((double)renwu.WorstExecutionUs*source.CpuFrequencyMHz/target.CpuFrequencyMHz));
            if(renwu.PeriodMs>0)load[renwu.Core]+=(double)renwu.WorstExecutionUs/(renwu.PeriodMs*1000L);
            if(oldCore!=renwu.Core||oldExecution!=renwu.WorstExecutionUs)
                mappings.Add(new("RTOS "+renwu.Name,$"Core {oldCore} / {oldExecution} μs",$"Core {renwu.Core} / {renwu.WorstExecutionUs} μs","重新配置","按核负载和 CPU 频率重算执行预算；跨芯片 WCET 仍为估算。"));
        }
        if(target.Firmware is { } firmware&&source.CpuFrequencyMHz!=target.CpuFrequencyMHz)
            foreach(var zuoye in firmware.Jobs)
            {
                int jiuXiang=zuoye.ExecutionUs;
                zuoye.ExecutionUs=(int)Math.Min(10000000,Math.Ceiling((double)jiuXiang*source.CpuFrequencyMHz/target.CpuFrequencyMHz));
                if(jiuXiang!=zuoye.ExecutionUs)mappings.Add(new("业务任务 "+zuoye.Name,jiuXiang+" μs",zuoye.ExecutionUs+" μs","重新配置","按新 CPU 预算重新进行软件仿真。"));
            }
    }
}

public sealed record PeripheralReplacementResult(ProjectConfig Project,IReadOnlyList<MigrationMapping> Impacts,IReadOnlyList<Diagnostic> Diagnostics);
public static class PeripheralReplacement
{
    public static IReadOnlyList<FirmwareRegister> MatchManualRegisters(ProjectConfig project,string deviceName,string newModel)
    {
        var wendang=project.Datasheets.FirstOrDefault(d=>d.Part.Equals(newModel.Trim(),StringComparison.OrdinalIgnoreCase))
            ??throw new InvalidOperationException("请先导入新型号的器件手册。");
        List<FirmwareRegister> matched=[];
        foreach(var jiuXiang in project.Firmware?.Registers.Where(r=>r.Device==deviceName)??[])
        {
            string yingjian=jiuXiang.HardwareName.Length>0?jiuXiang.HardwareName:jiuXiang.Name;
            var fact=wendang.Facts.FirstOrDefault(f=>f.Kind.Equals("Register",StringComparison.OrdinalIgnoreCase)&&f.Name.Equals(yingjian,StringComparison.OrdinalIgnoreCase)&&
                (!wendang.OcrPages.Contains(f.Page)||f.Verified));
            if(fact is null)continue;
            var dizhi=System.Text.RegularExpressions.Regex.Match(fact.Value,@"\b0x[0-9A-Fa-f]+\b");
            if(!dizhi.Success||!FirmwareProgramRules.Literal(dizhi.Value,out int n)||n is <0 or >255)continue;
            var replacement=JsonSerializer.Deserialize<FirmwareRegister>(JsonSerializer.Serialize(jiuXiang))!;
            replacement.Address=n;replacement.HardwareName=fact.Name;replacement.DocumentSha256=wendang.Sha256;replacement.Page=fact.Page;replacement.Evidence=fact.Evidence;
            if(System.Text.RegularExpressions.Regex.IsMatch(fact.Value,@"\bRO\b|\bREAD[- ]ONLY\b",System.Text.RegularExpressions.RegexOptions.IgnoreCase))replacement.Access="RO";
            else if(System.Text.RegularExpressions.Regex.IsMatch(fact.Value,@"\bWO\b|\bWRITE[- ]ONLY\b",System.Text.RegularExpressions.RegexOptions.IgnoreCase))replacement.Access="WO";
            else if(System.Text.RegularExpressions.Regex.IsMatch(fact.Value,@"\bRW\b|\bR/W\b",System.Text.RegularExpressions.RegexOptions.IgnoreCase))replacement.Access="RW";
            var kuandu=System.Text.RegularExpressions.Regex.Match(fact.Evidence,@"\b(8|16|24|32)[- ]?bit\b",System.Text.RegularExpressions.RegexOptions.IgnoreCase);
            if(kuandu.Success)replacement.Width=int.Parse(kuandu.Groups[1].Value)/8;
            matched.Add(replacement);
        }
        return matched;
    }

    public static PeripheralReplacementResult Plan(ProjectConfig source,string deviceName,string newModel,int? address,int? clockHz,
        IReadOnlyList<FirmwareRegister> replacementRegisters)
    {
        var xiayiXiang=JsonSerializer.Deserialize<ProjectConfig>(JsonSerializer.Serialize(source,ProjectStore.Json),ProjectStore.Json)!;
        var qijian=xiayiXiang.BoardDevices.Single(d=>d.Name==deviceName);
        if(qijian.Kind is not ("I2CRegister" or "SPI"))throw new ArgumentException("换型适配支持 I²C/SPI 寄存器器件。");
        if(string.IsNullOrWhiteSpace(newModel))throw new ArgumentException("请输入新器件型号。");
        List<MigrationMapping> mappings=[new("器件 "+qijian.Name,qijian.Model,newModel,"重新配置","保留业务中的设备名称，重新校验总线和寄存器。")];
        qijian.Model=newModel;qijian.AutoDiscovered=false;
        var zongxian=xiayiXiang.Peripherals.FirstOrDefault(p=>p.Instance==qijian.BusInstance);
        if(zongxian is null)
        {
            zongxian=ConfigValidator.EffectivePeripherals(xiayiXiang).Single(p=>p.Instance==qijian.BusInstance);
            xiayiXiang.Peripherals.Add(zongxian);
        }
        var zongxianQijian=zongxian.Devices.FirstOrDefault(d=>d.Name==qijian.BusDevice);
        if(address is int a)
        {
            if(qijian.Kind!="I2CRegister"||a is <8 or >119)throw new ArgumentException("I²C 新器件地址须为 7 位有效地址。");
            string zhiqianZhi=zongxianQijian?.Address.ToString()??ConfigValidator.Number(zongxian,"DeviceAddress",80).ToString();
            if(zongxianQijian is not null){zongxianQijian.Address=a;zongxianQijian.TenBitAddress=false;}else zongxian.Parameters["DeviceAddress"]=a.ToString();
            mappings.Add(new("I²C 地址",zhiqianZhi,a.ToString(),"重新配置","更新实际驱动设备地址。"));
        }
        if(clockHz is int hezi)
        {
            if(hezi<=0)throw new ArgumentException("器件时钟须为正数。");
            string jian=qijian.Kind=="I2CRegister"?"SpeedHz":"ClockHz";
            if(zongxianQijian is not null)zongxianQijian.SpeedHz=hezi;else zongxian.Parameters[jian]=hezi.ToString();
            mappings.Add(new("总线时钟",ConfigValidator.Number(source.Peripherals.FirstOrDefault(p=>p.Instance==zongxian.Instance)??zongxian,jian,100000).ToString(),hezi.ToString(),"重新配置","重新核对时钟树与器件时序。"));
        }
        if(xiayiXiang.Firmware is { } firmware)
        {
            var referenced=firmware.Jobs.SelectMany(j=>FirmwareProgramRules.Walk(j.Steps)).Where(s=>s.Device==deviceName&&s.Register.Length>0).Select(s=>s.Register).Distinct().ToArray();
            var oldRegisters=firmware.Registers.Where(r=>r.Device==deviceName).ToArray();
            firmware.Registers.RemoveAll(r=>r.Device==deviceName);
            foreach(var jicunqi in replacementRegisters)
            {
                var fuben=JsonSerializer.Deserialize<FirmwareRegister>(JsonSerializer.Serialize(jicunqi))!;
                fuben.Device=deviceName;firmware.Registers.Add(fuben);
                var jiuXiang=oldRegisters.FirstOrDefault(r=>r.Name==fuben.Name);
                mappings.Add(new("寄存器 "+fuben.Name,jiuXiang is null?"新增":$"0x{jiuXiang.Address:X2}/{jiuXiang.Width}B/{jiuXiang.Access}",$"0x{fuben.Address:X2}/{fuben.Width}B/{fuben.Access}","重新配置","按语义名称替换，业务代码引用保持一致。"));
                if(jiuXiang is not null&&jiuXiang.Width!=fuben.Width)mappings.Add(new("寄存器宽度 "+fuben.Name,jiuXiang.Width.ToString(),fuben.Width.ToString(),"待处理","数据比例、位域与业务阈值需重新核对。"));
            }
            foreach(string missing in referenced.Where(n=>firmware.Registers.All(r=>r.Name!=n)))
                mappings.Add(new("业务寄存器 "+missing,"原器件","新器件缺失","待处理","请补充新器件手册中的等价寄存器或调整业务。"));
        }
        mappings.AddRange(MigrationImpact.Compare(source,xiayiXiang));
        return new(xiayiXiang,mappings,ConfigValidator.Validate(xiayiXiang));
    }
}
