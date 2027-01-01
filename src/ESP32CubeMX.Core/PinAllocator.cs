using System.Diagnostics.CodeAnalysis;
using System.Security.Cryptography;
using System.Text.Json;

namespace ESP32CubeMX.Core;

public sealed record PinReassignmentChange(string Signal,int? FromGpio,int ToGpio,int? FromPad,int? ToPad,string Label);

/// <summary>Immutable public description. Applying a plan requires the exact unchanged source project.</summary>
public sealed class PinReassignmentPlan
{
    internal PinReassignmentPlan(string sourceFingerprint,IReadOnlyList<PinAssignment> pins,
        IReadOnlyList<PinReassignmentChange> changes,int preserved,int fixedCount)
    {
        SourceFingerprint=sourceFingerprint;PlannedPins=pins;Changes=changes;
        PreservedCount=preserved;FixedCount=fixedCount;
    }
    internal string SourceFingerprint{get;}
    internal IReadOnlyList<PinAssignment> PlannedPins{get;}
    public IReadOnlyList<PinReassignmentChange> Changes{get;}
    public int PreservedCount{get;}
    public int FixedCount{get;}
    public int MovedCount=>Changes.Count(c=>c.FromGpio.HasValue);
    public int AddedCount=>Changes.Count(c=>!c.FromGpio.HasValue);
}

public static class PinAllocator
{
    public static IReadOnlyList<int> Candidates(ProjectConfig project, string signal) => ChipCatalog.Get(project.Target).Pins
        .Where(p=>!p.Reserved && PackageCatalog.IsExposed(project,p.Number) && !ConfigValidator.IsMemoryReserved(project,p.Number) && p.Functions.Contains(signal))
        .OrderBy(p=>p.Note.Contains("启动") || p.Note.Contains("USB"))
        .ThenByDescending(p=>PinRouting.NativeAvailable(project,p.Number,signal))
        .ThenBy(p=>p.Number).Select(p=>p.Number).ToArray();

    // Preserve existing assignments, including manually selected and locked pins. Solve all new signals together.
    public static bool TryAssign(ProjectConfig project, IEnumerable<string> requested, out string error)
    {
        if(!CheckExisting(project,out error))return false;
        var input=requested.ToArray();
        if(input.Any(string.IsNullOrWhiteSpace)){error="信号名称无效。";return false;}
        var xinhaoJi=input.Distinct().Where(s=>project.Pins.All(p=>p.Function!=s)).ToArray();
        var yishiyongXiang=project.Pins.Select(p=>p.Pin).ToHashSet();
        var xuanzeXiangJi=xinhaoJi.ToDictionary(s=>s,s=>Candidates(project,s).Where(p=>!yishiyongXiang.Contains(p)).ToArray());
        var ordered=xinhaoJi.OrderBy(s=>xuanzeXiangJi[s].Length).ToArray();
        // A bipartite matching can find a full assignment even when several signals share limited pins.
        var pipeiXiang=new Dictionary<int,string>();
        bool Match(string signal,HashSet<int> visited)
        {
            foreach(int tongyongYinjiao in xuanzeXiangJi[signal])
            {
                if(!visited.Add(tongyongYinjiao))continue;
                if(!pipeiXiang.TryGetValue(tongyongYinjiao,out var shangyiZhi) || Match(shangyiZhi,visited))
                {
                    pipeiXiang[tongyongYinjiao]=signal;
                    return true;
                }
            }
            return false;
        }
        foreach(string xinhao in ordered)
            if(!Match(xinhao,[])){error=$"无法同时满足 {xinhao} 和其他信号的引脚要求。请检查已占用引脚。";return false;}
        project.Pins.AddRange(pipeiXiang.Select(p=>new PinAssignment{Pin=p.Key,Function=p.Value}));
        error="";
        return true;
    }

    public static bool TryReassign(ProjectConfig project,out string error)=>
        TryPlanReassignment(project,out var plan,out error)&&TryApplyReassignment(project,plan,out error);

    private static bool CheckExisting(ProjectConfig project,out string error)
    {
        if(project.Pins.Any(p=>p is null||string.IsNullOrWhiteSpace(p.Function)))
        {error="已有引脚的信号名称无效。";return false;}
        if(project.Pins.GroupBy(p=>p.Pin).FirstOrDefault(g=>g.Count()>1) is {} duplicatePin)
        {error=$"GPIO{duplicatePin.Key} 被重复分配；请先修正。";return false;}
        if(project.Pins.Where(p=>!p.Function.StartsWith("GPIO_",StringComparison.Ordinal))
            .GroupBy(p=>p.Function,StringComparer.Ordinal).FirstOrDefault(g=>g.Count()>1) is {} duplicateSignal)
        {error=$"信号 {duplicateSignal.Key} 被重复分配；请先修正。";return false;}
        if(project.Peripherals.GroupBy(p=>p.Instance,StringComparer.Ordinal).Any(g=>g.Count()>1))
        {error="外设实例重复；请先修正。";return false;}
        error="";return true;
    }

    private static string Fingerprint(ProjectConfig project)=>
        Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(project,ProjectStore.Json)));

    private static PinAssignment Copy(PinAssignment pin,int gpio)=>new()
    {
        Pin=gpio,Function=pin.Function,Label=pin.Label,Locked=pin.Locked,PullUp=pin.PullUp,PullDown=pin.PullDown,
        InitialHigh=pin.InitialHigh,DriveStrength=pin.DriveStrength,InterruptMode=pin.InterruptMode,Hold=pin.Hold
    };

    /// <summary>
    /// Plan a complete matching without mutating the input. Moving any existing signal
    /// costs more than the sum of all secondary routing preferences, so the primary
    /// optimum is always the smallest possible number of moved signals.
    /// </summary>
    public static bool TryPlanReassignment(ProjectConfig project,[NotNullWhen(true)]out PinReassignmentPlan? plan,out string error)
    {
        plan=null;
        if(!CheckExisting(project,out error))return false;
        if((!string.IsNullOrWhiteSpace(project.PackageId)&&!PackageCatalog.ForTarget(project.Target).Any(p=>p.Id==project.PackageId))||
            !PackageCatalog.ForProject(project).HasVerifiedPinout)
        {error="当前封装没有可验证的引脚映射。";return false;}
        var sourceFingerprint=Fingerprint(project);
        var chip=ChipCatalog.Get(project.Target);
        bool Fixed(PinAssignment p)=>p.Locked||p.Function.StartsWith("GPIO_",StringComparison.Ordinal);
        bool Electrical(PinAssignment? p,int gpio)
        {
            if(p is null)return true;
            return !(p.PullUp&&p.PullDown)&&p.DriveStrength is >=-1 and <=3&&
                p.InterruptMode is "Both" or "Rising" or "Falling" or "Low" or "High"&&
                (!(p.PullUp||p.PullDown)||
                    (chip.Pins.Any(pin=>pin.Number==gpio&&pin.HasPull)&&
                     !p.Function.StartsWith("ADC",StringComparison.Ordinal)&&
                     !p.Function.StartsWith("DAC",StringComparison.Ordinal)&&
                     !p.Function.StartsWith("Touch",StringComparison.Ordinal)&&!DedicatedPinFunctions.IsDedicated(p.Function)));
        }
        var fixedPins=project.Pins.Where(Fixed).ToArray();
        foreach(var pin in fixedPins)
            if(!Candidates(project,pin.Function).Contains(pin.Pin)||!Electrical(pin,pin.Pin))
            {error=$"固定 GPIO{pin.Pin}（{pin.Function}）在当前封装、内存或电气配置下不可用；无法安全保留。";return false;}
        var occupied=fixedPins.Select(p=>p.Pin).ToHashSet();
        var fixedSignals=fixedPins.Select(p=>p.Function).ToHashSet(StringComparer.Ordinal);
        var movable=project.Pins.Where(p=>!Fixed(p)).ToDictionary(p=>p.Function,StringComparer.Ordinal);
        var signals=movable.Keys.Concat(ConfigValidator.EffectivePeripherals(project).SelectMany(PeripheralCatalog.RequiredSignals))
            .Where(s=>!fixedSignals.Contains(s)).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToArray();
        var graph=new Dictionary<string,int[]>(StringComparer.Ordinal);
        foreach(string signal in signals)
        {
            movable.TryGetValue(signal,out var old);
            graph[signal]=Candidates(project,signal).Where(gpio=>!occupied.Contains(gpio)&&Electrical(old,gpio)).ToArray();
            if(graph[signal].Length==0)
            {error=$"信号 {signal} 没有可用的兼容 GPIO；请检查已锁定引脚及封装、电气限制。";return false;}
        }
        if(!MinimumAssignment(signals,graph,movable,out var assignment))
        {error="所有必需信号无法在当前可用 GPIO 上同时分配；已保留原布线。";return false;}

        var output=new List<PinAssignment>();
        var changes=new List<PinReassignmentChange>();
        var package=PackageCatalog.ForProject(project);
        int? Pad(int gpio)=>package.Pins.FirstOrDefault(p=>p.IsExposedGpio&&p.Gpio==gpio)?.Number;
        // Maintain original row order, including unchanged GPIO/locked entries.
        foreach(var pin in project.Pins)
        {
            int gpio=Fixed(pin)?pin.Pin:assignment[pin.Function];
            output.Add(Copy(pin,gpio));
            if(gpio!=pin.Pin)changes.Add(new(pin.Function,pin.Pin,gpio,Pad(pin.Pin),Pad(gpio),pin.Label));
        }
        foreach(string signal in signals.Where(s=>!movable.ContainsKey(s)))
        {
            int gpio=assignment[signal];
            output.Add(new(){Pin=gpio,Function=signal});
            changes.Add(new(signal,null,gpio,null,Pad(gpio),""));
        }
        int preserved=project.Pins.Count-changes.Count(c=>c.FromGpio.HasValue);
        plan=new(sourceFingerprint,output.AsReadOnly(),changes.AsReadOnly(),preserved,fixedPins.Length);
        error="";return true;
    }

    public static bool TryApplyReassignment(ProjectConfig project,PinReassignmentPlan plan,out string error)
    {
        if(plan.SourceFingerprint!=Fingerprint(project))
        {error="工程已改变，请重新预览引脚分配。";return false;}
        // Even an accepted zero-change plan leaves the list and existing objects unchanged.
        if(plan.Changes.Count>0)
        {
            var existing=project.Pins.ToDictionary(p=>(p.Pin,p.Function));
            project.Pins=plan.PlannedPins.Select(p=>existing.TryGetValue((p.Pin,p.Function),out var same)?same:Copy(p,p.Pin)).ToList();
        }
        error="";return true;
    }

    private static bool MinimumAssignment(string[] signals,IReadOnlyDictionary<string,int[]> graph,
        IReadOnlyDictionary<string,PinAssignment> existing,out Dictionary<string,int> result)
    {
        result=new(StringComparer.Ordinal);
        int rows=signals.Length;
        if(rows==0)return true;
        int[] pins=graph.Values.SelectMany(p=>p).Distinct().Order().ToArray();
        int cols=pins.Length;
        if(rows>cols)return false;
        // Upper bound for the sum of the secondary ranks is rows*(cols-1).
        long moveCost=(long)rows*cols+1;
        const long infinity=long.MaxValue/8;
        var costs=new long[rows+1,cols+1];
        var pinIndex=pins.Select((pin,index)=>(pin,index:index+1)).ToDictionary(p=>p.pin,p=>p.index);
        for(int i=1;i<=rows;i++)
        {
            for(int j=1;j<=cols;j++)costs[i,j]=infinity;
            string signal=signals[i-1];
            var candidates=graph[signal];
            for(int rank=0;rank<candidates.Length;rank++)
            {
                int pin=candidates[rank];
                bool moved=existing.TryGetValue(signal,out var old)&&old.Pin!=pin;
                costs[i,pinIndex[pin]]=(moved?moveCost:0)+rank;
            }
        }
        // Rectangular Hungarian assignment with forbidden edges omitted. Potentials allow
        // augmenting routes to displace several signals; greedy matching is not sufficient.
        var u=new long[rows+1];var v=new long[cols+1];
        var assignedRow=new int[cols+1];var previous=new int[cols+1];
        for(int i=1;i<=rows;i++)
        {
            assignedRow[0]=i;int col=0;
            var distance=Enumerable.Repeat(infinity,cols+1).ToArray();
            var visited=new bool[cols+1];
            do
            {
                visited[col]=true;
                int row=assignedRow[col],next=0;
                long delta=infinity;
                for(int j=1;j<=cols;j++)
                {
                    if(visited[j])continue;
                    if(costs[row,j]!=infinity)
                    {
                        long reduced=costs[row,j]-u[row]-v[j];
                        if(reduced<distance[j]){distance[j]=reduced;previous[j]=col;}
                    }
                    if(distance[j]<delta){delta=distance[j];next=j;}
                }
                if(next==0)return false;
                for(int j=0;j<=cols;j++)
                {
                    if(visited[j]){u[assignedRow[j]]+=delta;v[j]-=delta;}
                    else if(distance[j]!=infinity)distance[j]-=delta;
                }
                col=next;
            }while(assignedRow[col]!=0);
            do
            {
                int before=previous[col];assignedRow[col]=assignedRow[before];col=before;
            }while(col!=0);
        }
        for(int j=1;j<=cols;j++)
            if(assignedRow[j]>0)result.Add(signals[assignedRow[j]-1],pins[j-1]);
        return result.Count==rows;
    }
}
