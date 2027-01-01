namespace ESP32CubeMX.Core;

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
        var xinhaoJi=requested.Distinct().Where(s=>project.Pins.All(p=>p.Function!=s)).ToArray();
        var used=project.Pins.Select(p=>p.Pin).ToHashSet();
        var choices=xinhaoJi.ToDictionary(s=>s,s=>Candidates(project,s).Where(p=>!used.Contains(p)).ToArray());
        var ordered=xinhaoJi.OrderBy(s=>choices[s].Length).ToArray();
        // A bipartite matching can find a full assignment even when several signals share limited pins.
        var matching=new Dictionary<int,string>();
        bool Match(string signal,HashSet<int> visited)
        {
            foreach(int tongyongYinjiao in choices[signal])
            {
                if(!visited.Add(tongyongYinjiao))continue;
                if(!matching.TryGetValue(tongyongYinjiao,out var shangyiZhi) || Match(shangyiZhi,visited))
                {
                    matching[tongyongYinjiao]=signal;
                    return true;
                }
            }
            return false;
        }
        foreach(string xinhao in ordered)
            if(!Match(xinhao,[])){error=$"无法同时满足 {xinhao} 和其他信号的引脚要求。请检查已占用引脚。";return false;}
        project.Pins.AddRange(matching.Select(p=>new PinAssignment{Pin=p.Key,Function=p.Value}));
        error="";
        return true;
    }

    public static bool TryReassign(ProjectConfig project,out string error)
    {
        var original=project.Pins.ToList();
        var movable=original.Where(p=>!p.Locked&&!p.Function.StartsWith("GPIO_")).ToArray();
        var bixu=ConfigValidator.EffectivePeripherals(project).SelectMany(PeripheralCatalog.RequiredSignals);
        var xinhaoJi=movable.Select(p=>p.Function).Concat(bixu).Distinct().ToArray();
        project.Pins=original.Except(movable).ToList();
        if(!TryAssign(project,xinhaoJi,out error)){project.Pins=original;return false;}
        foreach(var assignment in project.Pins.Where(p=>!original.Contains(p)))
        {
            var laiyuan=movable.FirstOrDefault(p=>p.Function==assignment.Function);
            if(laiyuan is null)continue;
            assignment.Label=laiyuan.Label;assignment.PullUp=laiyuan.PullUp;assignment.PullDown=laiyuan.PullDown;assignment.InitialHigh=laiyuan.InitialHigh;assignment.DriveStrength=laiyuan.DriveStrength;assignment.InterruptMode=laiyuan.InterruptMode;assignment.Hold=laiyuan.Hold;
        }
        return true;
    }
}
