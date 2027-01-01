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

    public static bool TryReassign(ProjectConfig project,out string error)
    {
        var yuanshiXiang=project.Pins.ToList();
        var movable=yuanshiXiang.Where(p=>!p.Locked&&!p.Function.StartsWith("GPIO_")).ToArray();
        var bixu=ConfigValidator.EffectivePeripherals(project).SelectMany(PeripheralCatalog.RequiredSignals);
        var xinhaoJi=movable.Select(p=>p.Function).Concat(bixu).Distinct().ToArray();
        project.Pins=yuanshiXiang.Except(movable).ToList();
        if(!TryAssign(project,xinhaoJi,out error)){project.Pins=yuanshiXiang;return false;}
        foreach(var fenpei in project.Pins.Where(p=>!yuanshiXiang.Contains(p)))
        {
            var laiyuan=movable.FirstOrDefault(p=>p.Function==fenpei.Function);
            if(laiyuan is null)continue;
            fenpei.Label=laiyuan.Label;fenpei.PullUp=laiyuan.PullUp;fenpei.PullDown=laiyuan.PullDown;fenpei.InitialHigh=laiyuan.InitialHigh;fenpei.DriveStrength=laiyuan.DriveStrength;fenpei.InterruptMode=laiyuan.InterruptMode;fenpei.Hold=laiyuan.Hold;
        }
        return true;
    }
}
