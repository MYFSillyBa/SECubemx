namespace ESP32CubeMX.Core;

public sealed record FirmwareAssertionResult(int AtMs,string Kind,string Name,string Operator,int Expected,int Actual,bool Passed);
public sealed record FirmwareSimulationEvent(int AtMs,string Job,string Operation,string Device,string Register,int Value,int Status,int LatencyUs);
public sealed record FirmwareJobMeasurement(string Name,int Runs,int DeadlineMisses,int MaxResponseUs,int MaxJitterUs);
public sealed record FirmwareScenarioResult(string Name,bool Passed,IReadOnlyList<FirmwareAssertionResult> Assertions,IReadOnlyList<FirmwareJobMeasurement> Jobs,IReadOnlyList<FirmwareSimulationEvent> Events,string Detail);
public sealed record FirmwareSimulationReport(IReadOnlyList<FirmwareScenarioResult> Scenarios,bool HasUnsimulatedExtension)
{
    public bool Passed=>Scenarios.Count>0&&Scenarios.All(s=>s.Passed);
}

/// <summary>Deterministic, virtual device simulation. It never loads or executes native user C code.</summary>
public static class FirmwareSimulation
{
    private sealed class VirtualDevice
    {
        public int Value;
        public string Fault="None";
        public int LatencyUs;
        public Dictionary<string,int> Registers=new(StringComparer.Ordinal);
        public Dictionary<string,(string Fault,int Latency)> RegisterFaults=new(StringComparer.Ordinal);
    }
    private sealed class JobStats
    {
        public int Runs,Misses,Response,Jitter;
    }
    private const int MaxOperations=240000;

    public static FirmwareSimulationReport Run(ProjectConfig project,CancellationToken token=default)
    {
        var chengxu=project.Firmware??throw new InvalidOperationException("当前工程没有业务程序。");
        var cuowuJi=BoardSupport.Validate(project).Concat(FirmwareProgramRules.Validate(project)).Where(d=>d.Severity=="错误").ToArray();
        if(cuowuJi.Length>0)throw new InvalidOperationException(string.Join("\n",cuowuJi.Select(d=>d.Message)));
        return new(chengxu.Scenarios.Select(s=>RunScenario(project,chengxu,s,token)).ToArray(),!string.IsNullOrWhiteSpace(chengxu.ExtensionCode));
    }

    private static FirmwareScenarioResult RunScenario(ProjectConfig project,FirmwareProgram program,FirmwareScenario scenario,CancellationToken token)
    {
        Dictionary<string,int> variables=new(program.Variables,StringComparer.Ordinal);
        var qijianJi=project.BoardDevices.ToDictionary(d=>d.Name,d=>new VirtualDevice
        {
            Value=d.Kind=="LED"&&d.Pins.TryGetValue("Signal",out int tongyongYinjiao)&&project.Pins.First(p=>p.Pin==tongyongYinjiao).InitialHigh!=d.ActiveLow?1:0
        },StringComparer.Ordinal);
        var kinds=project.BoardDevices.ToDictionary(d=>d.Name,d=>d.Kind,StringComparer.Ordinal);
        var registers=program.Registers.ToDictionary(r=>r.Name,StringComparer.Ordinal);
        foreach(var jicunqi in program.Registers)qijianJi[jicunqi.Device].Registers[jicunqi.Name]=jicunqi.ResetValue;
        var jobs=program.Jobs.OrderByDescending(j=>j.Priority).ThenBy(j=>j.Name,StringComparer.Ordinal).ToArray();
        var metrics=jobs.ToDictionary(j=>j.Name,j=>new JobStats(),StringComparer.Ordinal);
        var stimuli=scenario.Stimuli.GroupBy(s=>s.AtMs).ToDictionary(g=>g.Key,g=>g.ToArray());
        var assertions=scenario.Assertions.GroupBy(s=>s.AtMs).ToDictionary(g=>g.Key,g=>g.ToArray());
        List<FirmwareAssertionResult> jieguoJi=[];List<FirmwareSimulationEvent> events=[];
        int operations=0;long availableUs=0;int at=0,latency=0;string jobName="";
        int Operand(string value)=>FirmwareProgramRules.Literal(value,out int literal)?literal:variables[value];
        static int Limit(long value)=>(int)Math.Min(int.MaxValue,value);
        void Execute(IEnumerable<FirmwareStep> steps)
        {
            foreach(var buzhou in steps)
            {
                if(++operations>MaxOperations)throw new InvalidOperationException("仿真操作数超过限额，请缩短测试时间或业务周期。");
                switch(buzhou.Op)
                {
                    case "Set":variables[buzhou.Variable]=Operand(buzhou.A);break;
                    case "Calc":variables[buzhou.Variable]=FirmwareProgramRules.Calculate(buzhou.Operator,Operand(buzhou.A),Operand(buzhou.B));break;
                    case "If":Execute(FirmwareProgramRules.Compare(buzhou.Operator,Operand(buzhou.A),Operand(buzhou.B))?buzhou.Then:buzhou.Else);break;
                    case "Repeat":for(int xunhuanSuoyin=0;xunhuanSuoyin<buzhou.Count;xunhuanSuoyin++)Execute(buzhou.Then);break;
                    case "Read":
                    case "Write":
                        var device=qijianJi[buzhou.Device];
                        bool read=buzhou.Op=="Read";
                        var fault=buzhou.Register.Length>0&&device.RegisterFaults.TryGetValue(buzhou.Register,out var registered)
                            ?(Fault:device.Fault=="None"?registered.Fault:device.Fault,Latency:Limit((long)device.LatencyUs+registered.Latency))
                            :(Fault:device.Fault,Latency:device.LatencyUs);
                        int zhuangtaiXinxi=fault.Fault switch{"Nack"=>-1,"Timeout"=>-2,"Busy"=>-3,_=>0};
                        int zhi=read?(buzhou.Register.Length>0?device.Registers[buzhou.Register]:device.Value):Operand(buzhou.A);
                        latency=Limit((long)latency+fault.Latency);
                        if(read&&zhuangtaiXinxi==0){if(fault.Fault=="Corrupt")zhi^=1;variables[buzhou.Variable]=zhi;}
                        if(!read&&zhuangtaiXinxi==0)
                        {
                            if(fault.Fault=="Corrupt")zhi^=1;
                            string leibie=kinds[buzhou.Device];
                            if(buzhou.Register.Length>0)
                            {
                                int kuandu=registers[buzhou.Register].Width;
                                zhi=kuandu==4?zhi:zhi&((1<<(8*kuandu))-1);
                                device.Registers[buzhou.Register]=zhi;
                            }
                            else if(leibie=="LED")device.Value=zhi==0?0:1;
                            else if(leibie=="Mux4051"&&zhi is <0 or >7)zhuangtaiXinxi=-3;
                            else if(leibie is "UART" or "SPI"&&zhi is <0 or >255)zhuangtaiXinxi=-3;
                            else device.Value=zhi;
                        }
                        if(buzhou.Status.Length>0)variables[buzhou.Status]=zhuangtaiXinxi;
                        if(events.Count<12000)events.Add(new(at,jobName,buzhou.Op,buzhou.Device,buzhou.Register,zhi,zhuangtaiXinxi,fault.Latency));
                        break;
                }
            }
        }
        string xiangqing="";
        try
        {
            for(at=0;at<=scenario.DurationMs;at++)
            {
                if(at%100==0)token.ThrowIfCancellationRequested();
                if(stimuli.TryGetValue(at,out var shuruJi))foreach(var stimulus in shuruJi)
                {
                    var device=qijianJi[stimulus.Device];
                    if(stimulus.Register.Length>0)
                    {
                        device.Registers[stimulus.Register]=stimulus.Value;
                        device.RegisterFaults[stimulus.Register]=(stimulus.Fault,stimulus.LatencyUs);
                    }
                    else{device.Value=stimulus.Value;device.Fault=stimulus.Fault;device.LatencyUs=stimulus.LatencyUs;}
                }
                foreach(var zuoye in jobs.Where(j=>at%j.PeriodMs==0))
                {
                    if(++operations>MaxOperations)throw new InvalidOperationException("仿真任务释放次数超过限额。");
                    jobName=zuoye.Name;latency=0;Execute(zuoye.Steps);
                    var stat=metrics[zuoye.Name];
                    long faxingBan=(long)at*1000,qidian=Math.Max(availableUs,faxingBan),finish=qidian+zuoye.ExecutionUs+latency;
                    stat.Runs++;stat.Jitter=Math.Max(stat.Jitter,Limit(qidian-faxingBan));
                    stat.Response=Math.Max(stat.Response,Limit(finish-faxingBan));
                    if(finish-faxingBan>(long)zuoye.DeadlineMs*1000)stat.Misses++;
                    availableUs=finish;
                }
                if(assertions.TryGetValue(at,out var checks))foreach(var assertion in checks)
                {
                    int shijiZhi=assertion.Kind switch
                    {
                        "Variable"=>variables[assertion.Name],
                        "Device"=>assertion.Register.Length>0?qijianJi[assertion.Name].Registers[assertion.Register]:qijianJi[assertion.Name].Value,
                        "DeadlineMisses"=>metrics[assertion.Name].Misses,"ResponseUs"=>metrics[assertion.Name].Response,
                        "Runs"=>metrics[assertion.Name].Runs,_=>0
                    };
                    jieguoJi.Add(new(at,assertion.Kind,assertion.Name,assertion.Operator,assertion.Expected,shijiZhi,FirmwareProgramRules.Compare(assertion.Operator,shijiZhi,assertion.Expected)));
                }
            }
        }
        catch(InvalidOperationException e){xiangqing=e.Message;}
        var measurements=jobs.Select(j=>{var m=metrics[j.Name];return new FirmwareJobMeasurement(j.Name,m.Runs,m.Misses,m.Response,m.Jitter);}).ToArray();
        bool passed=xiangqing.Length==0&&jieguoJi.Count==scenario.Assertions.Count&&jieguoJi.All(a=>a.Passed);
        if(xiangqing.Length==0)xiangqing=$"虚拟器件和业务逻辑执行 {operations} 次；调度响应时间使用配置的执行时间与注入延迟。";
        return new(scenario.Name,passed,jieguoJi,measurements,events,xiangqing);
    }
}
