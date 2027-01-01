using System.Text.Json;
using System.Text.RegularExpressions;

namespace ESP32CubeMX.Core;

/// <summary>Builds the first project and plans/applys a three-way merge for later schematic updates.</summary>
public static class SchematicSyncPlanner
{
    public static ProjectConfig CreateProject(SchematicRecognitionResult recognition, IEnumerable<SchematicProposal> accepted, string sdkPath = "")
    {
        SchematicControllerCandidate houxuanXiang = recognition.SelectedController ?? throw new InvalidOperationException("请先选择 ESP32 主控。");
        DevicePackage fengzhuang = PackageCatalog.All.FirstOrDefault(p => p.Target == houxuanXiang.Target && p.Id == houxuanXiang.PackageId)
            ?? throw new InvalidOperationException("找不到所选主控的封装资料。");
        ChipDefinition xinpian = ChipCatalog.Get(houxuanXiang.Target);
        ProjectConfig gongcheng = new()
        {
            Name = MakeProjectName(recognition.Snapshot.ProjectName),
            Target = houxuanXiang.Target,
            PackageId = houxuanXiang.PackageId,
            Framework = ProjectFrameworks.EspIdf,
            CpuFrequencyMHz = xinpian.CpuFrequenciesMHz.Max(),
            SdkPath = sdkPath,
            FlashSizeMb = fengzhuang.IntegratedFlashMb > 0 ? fengzhuang.IntegratedFlashMb : 4,
            EnablePsram = fengzhuang.IntegratedPsramMb > 0,
            OctalMemory = fengzhuang.OctalMemoryRequired
        };
        HashSet<string> yiXuanxiang=accepted.Select(p=>p.Id).ToHashSet(StringComparer.Ordinal);
        var youxiao=recognition.Proposals.Where(p=>p.IsApplicable).ToArray();
        var fenzuJi=youxiao.Where(p=>yiXuanxiang.Contains(p.Id)).Select(GroupOf).Where(g=>g.Length>0).ToHashSet(StringComparer.Ordinal);
        List<SchematicProposal> chosen=youxiao.Where(p=>yiXuanxiang.Contains(p.Id)||fenzuJi.Contains(GroupOf(p))).Select(Clone).ToList();
        ApplySelected(gongcheng, chosen);
        gongcheng.SchematicSync = CreateSyncState(recognition, chosen);
        gongcheng.BoardDevices=BoardSupport.Infer(gongcheng,recognition.Snapshot).ToList();
        return gongcheng;
    }

    public static string GroupOf(SchematicProposal? proposal)=>proposal is null?"":proposal.GroupId.Length>0?proposal.GroupId:
        SchematicRecognizer.GroupingFor(proposal.IsPeripheral?proposal.Instance:proposal.Function);

    public static IReadOnlySet<string> DefaultProposalIds(SchematicRecognitionResult recognition)
    {
        var applicable=recognition.Proposals.Where(p=>p.IsApplicable).ToArray();
        var blocked=applicable.Where(p=>!p.DefaultSelected).Select(GroupOf).Where(g=>g.Length>0).ToHashSet(StringComparer.Ordinal);
        return applicable.Where(p=>p.DefaultSelected&&!blocked.Contains(GroupOf(p))).Select(p=>p.Id).ToHashSet(StringComparer.Ordinal);
    }

    public static bool SourceMatches(SchematicSyncState state,SchematicSnapshot snapshot)=>
        !string.IsNullOrWhiteSpace(state.ProjectId)&&state.ProjectId==snapshot.ProjectId&&
        (string.IsNullOrWhiteSpace(state.SchematicUuid)||state.SchematicUuid==snapshot.SchematicUuid);

    public static bool CompatiblePackage(string oldId,string newId)
    {
        if(oldId==newId)return true;
        var old=PackageCatalog.All.FirstOrDefault(p=>p.Id==oldId);
        var next=PackageCatalog.All.FirstOrDefault(p=>p.Id==newId);
        return old is not null&&next is not null&&old.Target==next.Target&&old.Pins.Count==next.Pins.Count&&
            Math.Abs(old.Geometry.WidthMm-next.Geometry.WidthMm)<.01&&Math.Abs(old.Geometry.HeightMm-next.Geometry.HeightMm)<.01&&
            old.Pins.Select(p=>(p.Number,p.Gpio,p.Category)).SequenceEqual(next.Pins.Select(p=>(p.Number,p.Gpio,p.Category)));
    }

    public static string MakeProjectName(string? draft)
    {
        string yuanshiZhi = Regex.Replace(draft?.Trim() ?? "", @"[^A-Za-z0-9_-]+", "_").Trim('_', '-');
        if (yuanshiZhi.Length == 0) yuanshiZhi = "ESP32_Project";
        if (!char.IsAsciiLetter(yuanshiZhi[0])) yuanshiZhi = "P" + yuanshiZhi;
        if (yuanshiZhi.Length > 48) yuanshiZhi = yuanshiZhi[..48].TrimEnd('_', '-');
        return yuanshiZhi.Length == 0 ? "ESP32_Project" : yuanshiZhi;
    }

    public static SchematicSyncState CreateSyncState(SchematicRecognitionResult recognition, IEnumerable<SchematicProposal> baseline) => new()
    {
        Connector = "ESP32CubeMX Connector",
        ProjectId = recognition.Snapshot.ProjectId,
        ProjectName = recognition.Snapshot.ProjectName,
        SchematicUuid = recognition.Snapshot.SchematicUuid,
        ControllerRef = recognition.SelectedController?.Reference ?? "",
        Target = recognition.SelectedController?.Target ?? "",
        PackageId = recognition.SelectedController?.PackageId ?? "",
        SnapshotHash = recognition.Snapshot.Hash,
        LastSyncedAt = DateTimeOffset.UtcNow.ToString("O"),
        Baseline = baseline.Where(p => p.IsApplicable).Select(Clone).ToList()
    };

    private static void ApplySelected(ProjectConfig project, IEnumerable<SchematicProposal> proposals)
    {
        foreach (SchematicProposal proposal in proposals)
        {
            if (proposal.IsPin)
            {
                project.Pins.RemoveAll(p => p.Pin == proposal.Pin);
                project.Pins.Add(new PinAssignment
                {
                    Pin = proposal.Pin, Function = proposal.Function, Label = proposal.Label,
                    PullUp = proposal.PullUp, PullDown = proposal.PullDown, InitialHigh = proposal.InitialHigh,
                    DriveStrength=proposal.DriveStrength,InterruptMode=proposal.InterruptMode,Hold=proposal.Hold
                });
            }
            else if (proposal.IsPeripheral)
            {
                project.Peripherals.RemoveAll(p => p.Instance == proposal.Instance);
                project.Peripherals.Add(new PeripheralConfig
                {
                    Kind = proposal.Kind, Instance = proposal.Instance,
                    Parameters = new Dictionary<string, string>(proposal.Parameters),ClockSource=proposal.ClockSource,Devices=CloneDevices(proposal.Devices)
                });
            }
        }
    }

    public static SchematicUpdatePlan PlanUpdate(ProjectConfig current, SchematicRecognitionResult latest)
    {
        SchematicSyncState? zhuangtai = current.SchematicSync;
        SchematicControllerCandidate? yiXuanxiang = latest.SelectedController;
        if (zhuangtai is null || yiXuanxiang is null)
            return new() { Recognition = latest, Changes = [] };
        if (!string.Equals(zhuangtai.ControllerRef, yiXuanxiang.Reference, StringComparison.OrdinalIgnoreCase)
            || zhuangtai.Target != yiXuanxiang.Target || !CompatiblePackage(zhuangtai.PackageId,yiXuanxiang.PackageId)
            || !SourceMatches(zhuangtai,latest.Snapshot))
            return new() { Recognition = latest, Changes = [] };

        List<SchematicProposal> oldBaseline = zhuangtai.Baseline.Where(p => p.IsPin || p.IsPeripheral).ToList();
        Dictionary<string, SchematicProposal> oldById = oldBaseline.GroupBy(p => p.Id, StringComparer.Ordinal).ToDictionary(g => g.Key, g => g.First(), StringComparer.Ordinal);
        Dictionary<string, SchematicProposal> incomingById = latest.Proposals.Where(p => p.IsApplicable)
            .GroupBy(p => p.Id, StringComparer.Ordinal).ToDictionary(g => g.Key, g => g.First(), StringComparer.Ordinal);
        Dictionary<string, SchematicProposal> currentById = CurrentProposals(current);
        List<SchematicChange> changes = [];
        var unknown=latest.Proposals.Where(p=>p.IsPin&&!p.IsApplicable).Select(p=>p.Id).ToHashSet(StringComparer.Ordinal);
        if(current.PackageId!=yiXuanxiang.PackageId)
        {
            var oldPackage=PackageCatalog.ForProject(current);
            var newPackage=PackageCatalog.All.Single(p=>p.Id==yiXuanxiang.PackageId);
            bool customFlash=current.FlashSizeMb!=(oldPackage.IntegratedFlashMb>0?oldPackage.IntegratedFlashMb:4)&&current.FlashSizeMb!=newPackage.IntegratedFlashMb;
            bool customPsram=current.EnablePsram!=(oldPackage.IntegratedPsramMb>0)&&current.EnablePsram!=(newPackage.IntegratedPsramMb>0);
            bool custom=customFlash||customPsram||current.OctalMemory!=oldPackage.OctalMemoryRequired&&current.OctalMemory!=newPackage.OctalMemoryRequired;
            var before=new SchematicProposal{Id="package:device",Category="package",PackageId=oldPackage.Id,Title=oldPackage.Name,Confidence=SchematicConfidence.Confirmed};
            var after=new SchematicProposal{Id="package:device",Category="package",PackageId=newPackage.Id,Title=newPackage.Name,Confidence=SchematicConfidence.Confirmed};
            changes.Add(new(){Id=after.Id,Category="package",Action=custom?"Conflict":"Update",IsConflict=custom,DefaultSelected=!custom,
                Title=$"具体型号：{newPackage.Name}",Detail=$"Flash {newPackage.IntegratedFlashMb} MB · PSRAM {newPackage.IntegratedPsramMb} MB",Evidence=yiXuanxiang.Evidence,
                Reason=custom?"当前存储配置曾被手动修改，请确认型号规格。":"已识别相同封装的具体订货型号。",Confidence=SchematicConfidence.Confirmed,Baseline=before,Incoming=after,Current=before});
        }

        foreach (string biaoshi in oldById.Keys.Union(incomingById.Keys, StringComparer.Ordinal))
        {
            oldById.TryGetValue(biaoshi, out SchematicProposal? before);
            incomingById.TryGetValue(biaoshi, out SchematicProposal? after);
            currentById.TryGetValue(biaoshi, out SchematicProposal? now);
            if (after is not null)
            {
                if (before is not null && SemanticEqual(before, after)) continue;
                if (now is not null && SemanticEqual(now, after)) continue;
                if (before is not null && now is not null && SemanticEqual(before, now))
                {
                    bool locked = IsLocked(current, before);
                    if (locked) { var conflict=Conflict(before,after,now,"该引脚已锁定，请先在工作台解锁。");conflict.Locked=true;changes.Add(conflict);continue; }
                    changes.Add(Change("Update", after, before, now, after.DefaultSelected,
                        after.Title, after.Detail, after.Evidence, ""));
                }
                else if (before is null && now is null)
                {
                    changes.Add(Change("Add", after, null, null, after.DefaultSelected,
                        after.Title, after.Detail, after.Evidence, ""));
                }
                else
                {
                    string yuanyin = now is null ? "上次导入的项目已从软件中移除，而原理图给出了新的建议。"
                        : before is null ? "软件中已有同一引脚/外设的手工配置，与原理图建议不同。"
                        : IsLocked(current, before) ? "该引脚在软件中已锁定，不会自动采用原理图的新值。"
                        : "软件里的值已被手动修改，与原理图最新建议不同。";
                    var conflict=Conflict(before??now,after,now,yuanyin);
                    conflict.Locked=IsLocked(current,after);changes.Add(conflict);
                }
            }
            else if (before is not null)
            {
                if (now is null)
                {
                    if(unknown.Contains(biaoshi))changes.Add(Conflict(before,null,null,"软件中已删除原配置，当前原理图仍有用途未确认的连接。"));
                    continue;
                }
                bool locked = IsLocked(current, before);
                if (locked) { var conflict=Conflict(before,null,now,"该引脚已锁定，需先解锁才能同步移除。");conflict.Locked=true;changes.Add(conflict);continue; }
                if (!SemanticEqual(before, now))
                {
                    changes.Add(Conflict(before, null, now, "原理图中已没有对应连接，但软件里的值已被手动修改。"));
                    continue;
                }
                bool unresolved=unknown.Contains(biaoshi);
                changes.Add(Change("Remove",null,before,now,!unresolved&&before.DefaultSelected,
                    "移除 "+before.Title,before.Detail,before.Evidence,unresolved?"原理图仍有连接，但用途待确认；请核对后决定是否移除旧功能。":""));
            }
        }
        LinkChanges(current,changes);
        changes = changes.OrderBy(c => (c.Incoming ?? c.Baseline)?.IsPin == true ? 0 : 1)
            .ThenBy(c => (c.Incoming ?? c.Baseline)?.Pin ?? 0)
            .ThenBy(c => (c.Incoming ?? c.Baseline)?.Instance ?? "", StringComparer.Ordinal).ToList();
        return new() { Recognition = latest, Changes = changes };
    }

    private static void LinkChanges(ProjectConfig current,List<SchematicChange> changes)
    {
        Dictionary<string,string> parents=new(StringComparer.Ordinal);
        string Root(string key)
        {
            if(!parents.TryGetValue(key,out string? fuji)){parents[key]=key;return key;}
            return fuji==key?key:parents[key]=Root(fuji);
        }
        foreach(var change in changes)
        {
            string before=GroupOf(change.Baseline),after=GroupOf(change.Incoming);
            if(before.Length>0&&after.Length>0)parents[Root(after)]=Root(before);
        }
        foreach(var change in changes)
        {
            string group=GroupOf(change.Baseline);
            if(group.Length==0)group=GroupOf(change.Incoming);
            if(group.Length>0)change.GroupId=Root(group);
        }
        var lockedGroups=current.Pins.Where(p=>p.Locked).Select(p=>SchematicRecognizer.GroupingFor(p.Function)).Where(g=>g.Length>0).Select(Root).ToHashSet();
        foreach(var group in changes.Where(c=>c.GroupId.Length>0).GroupBy(c=>c.GroupId))
        {
            bool locked=lockedGroups.Contains(group.Key)||group.Any(c=>c.Locked);
            bool yiXuanxiang=!locked&&group.All(c=>c.DefaultSelected&&!c.IsConflict);
            foreach(var change in group)
            {
                change.DefaultSelected=yiXuanxiang;
                if(locked){change.Locked=true;change.Reason="同组外设或专用连接存在锁定引脚，请先解锁。 "+change.Reason;}
            }
        }
    }

    private static SchematicChange Change(string action, SchematicProposal? after, SchematicProposal? before, SchematicProposal? now, bool defaultSelected,
        string title, string detail, string evidence, string reason) => new()
    {
        Id = (after ?? before)!.Id, Action = action, Category = (after ?? before)!.Category,
        Title = title, Detail = detail, Evidence = evidence, Reason = reason, Confidence = after?.Confidence ?? before!.Confidence,
        DefaultSelected = defaultSelected, IsRemoval = action == "Remove", Baseline = before, Incoming = after, Current = now
    };

    private static SchematicChange Conflict(SchematicProposal? before, SchematicProposal? after, SchematicProposal? now, string reason)
    {
        SchematicProposal baseline = before ?? after!;
        string detail = $"当前软件值：{Describe(now)}\n原理图建议：{Describe(after)}";
        return new()
        {
            Id = baseline.Id, Action = "Conflict", Category = baseline.Category,
            Title = "冲突：" + (after?.Title ?? baseline.Title), Detail = detail,
            Evidence = after?.Evidence ?? baseline.Evidence, Reason = reason,
            Confidence = after?.Confidence ?? baseline.Confidence, IsConflict = true, DefaultSelected = false,
            Baseline = before, Incoming = after, Current = now
        };
    }

    public static string Describe(SchematicProposal? proposal) => proposal switch
    {
        null => "（未配置）",
        { IsPin: true } p => $"{p.Function}（GPIO{p.Pin}）",
        { IsPeripheral: true } p => $"{p.Instance} {p.Kind}",
        _ => proposal.Title
    };

    private static bool IsLocked(ProjectConfig project, SchematicProposal proposal) => proposal.IsPin && project.Pins.Any(p => p.Pin == proposal.Pin && p.Locked);

    private static Dictionary<string, SchematicProposal> CurrentProposals(ProjectConfig project)
    {
        Dictionary<string, SchematicProposal> jieguo = new(StringComparer.Ordinal);
        foreach (PinAssignment yinjiao in project.Pins)
        {
            jieguo[$"pin:{yinjiao.Pin}"] = new SchematicProposal
            {
                Id = $"pin:{yinjiao.Pin}", Category = "pin", Pin = yinjiao.Pin, Function = yinjiao.Function, Label = yinjiao.Label,
                PullUp = yinjiao.PullUp, PullDown = yinjiao.PullDown, InitialHigh = yinjiao.InitialHigh,
                DriveStrength=yinjiao.DriveStrength,InterruptMode=yinjiao.InterruptMode,Hold=yinjiao.Hold
            };
        }
        foreach (PeripheralConfig waishe in project.Peripherals)
            jieguo[$"peripheral:{waishe.Instance}"] = new SchematicProposal
            {
                Id = $"peripheral:{waishe.Instance}", Category = "peripheral", Kind = waishe.Kind,
                Instance = waishe.Instance, Parameters = new Dictionary<string, string>(waishe.Parameters),
                ClockSource=waishe.ClockSource,Devices=CloneDevices(waishe.Devices)
            };
        return jieguo;
    }

    private static SchematicProposal? CurrentProposal(ProjectConfig project, SchematicProposal reference)
    {
        if (reference.IsPin)
        {
            PinAssignment? yinjiao = project.Pins.FirstOrDefault(p => p.Pin == reference.Pin);
            return yinjiao is null ? null : new SchematicProposal
            {
                Id = reference.Id, Category = "pin", Pin = yinjiao.Pin, Function = yinjiao.Function, Label = yinjiao.Label,
                PullUp = yinjiao.PullUp, PullDown = yinjiao.PullDown, InitialHigh = yinjiao.InitialHigh,
                DriveStrength=yinjiao.DriveStrength,InterruptMode=yinjiao.InterruptMode,Hold=yinjiao.Hold
            };
        }
        PeripheralConfig? waishe = project.Peripherals.FirstOrDefault(p => p.Instance == reference.Instance);
        return waishe is null ? null : new SchematicProposal
        {
            Id = reference.Id, Category = "peripheral", Kind = waishe.Kind, Instance = waishe.Instance,
            Parameters = new Dictionary<string, string>(waishe.Parameters),ClockSource=waishe.ClockSource,Devices=CloneDevices(waishe.Devices)
        };
    }

    private static bool SemanticEqual(SchematicProposal? left, SchematicProposal? right)
    {
        if (left is null || right is null) return false;
        if (left.Category != right.Category) return false;
        if (left.IsPin)
            return left.Pin == right.Pin && left.Function == right.Function && left.PullUp == right.PullUp && left.PullDown == right.PullDown
                && left.InitialHigh == right.InitialHigh && left.Label == right.Label&&left.DriveStrength==right.DriveStrength&&left.InterruptMode==right.InterruptMode&&left.Hold==right.Hold;
        if (left.IsPeripheral)
            return left.Kind == right.Kind && left.Instance == right.Instance && ParametersEqual(left.Parameters, right.Parameters)&&left.ClockSource==right.ClockSource&&DevicesEqual(left.Devices,right.Devices);
        return false;
    }

    private static bool ParametersEqual(Dictionary<string, string> left, Dictionary<string, string> right) =>
        left.Count == right.Count && left.All(pair => right.TryGetValue(pair.Key, out string? zhi) && zhi == pair.Value);

    private static bool DevicesEqual(IEnumerable<BusDeviceConfig> left,IEnumerable<BusDeviceConfig> right)=>
        left.Select(DeviceValue).OrderBy(d=>d.Name,StringComparer.Ordinal).SequenceEqual(right.Select(DeviceValue).OrderBy(d=>d.Name,StringComparer.Ordinal));
    private static (string Name,int Address,int Speed,int Mode,int Cs,bool TenBit) DeviceValue(BusDeviceConfig d)=>
        (d.Name,d.Address,d.SpeedHz,d.Mode,d.ChipSelect,d.TenBitAddress);
    private static List<BusDeviceConfig> CloneDevices(IEnumerable<BusDeviceConfig> devices)=>devices.Select(d=>new BusDeviceConfig
    {
        Name=d.Name,Address=d.Address,SpeedHz=d.SpeedHz,Mode=d.Mode,ChipSelect=d.ChipSelect,TenBitAddress=d.TenBitAddress
    }).ToList();

    public static ProjectConfig ApplyUpdate(ProjectConfig current, SchematicUpdatePlan plan, IEnumerable<string> acceptedIds)
    {
        HashSet<string> accepted = acceptedIds.ToHashSet(StringComparer.Ordinal);
        var selectedGroups=plan.Changes.Where(c=>accepted.Contains(c.Id)&&c.GroupId.Length>0).Select(c=>c.GroupId).ToHashSet();
        foreach(var fenzu in plan.Changes.Where(c=>selectedGroups.Contains(c.GroupId)).GroupBy(c=>c.GroupId))
        {
            bool locked=fenzu.Any(c=>c.Locked||(c.Incoming??c.Baseline) is {IsPin:true} pin&&IsLocked(current,pin));
            foreach(var change in fenzu){if(locked)accepted.Remove(change.Id);else accepted.Add(change.Id);}
        }
        foreach(var change in plan.Changes.Where(c=>c.Locked||(c.Incoming??c.Baseline) is {IsPin:true} pin&&IsLocked(current,pin)))accepted.Remove(change.Id);
        ProjectConfig next = JsonSerializer.Deserialize<ProjectConfig>(JsonSerializer.Serialize(current))!;
        // Applying nothing is a true no-op, including the sync baseline.
        if(!plan.Changes.Any(c=>accepted.Contains(c.Id)))return next;
        foreach (SchematicChange change in plan.Changes.Where(c => accepted.Contains(c.Id)))
        {
            if(change.Category=="package"&&change.Incoming is { } moxing)
            {
                var fengzhuang=PackageCatalog.All.Single(p=>p.Id==moxing.PackageId);
                next.PackageId=fengzhuang.Id;
                if(fengzhuang.IntegratedFlashMb>0)next.FlashSizeMb=fengzhuang.IntegratedFlashMb;
                if(fengzhuang.IntegratedPsramMb>0)next.EnablePsram=true;
                else if(fengzhuang.IntegratedFlashMb>0)next.EnablePsram=false;
                next.OctalMemory=fengzhuang.OctalMemoryRequired;
            }
            else if (change.Category == "pin")
            {
                int pin = (change.Incoming ?? change.Baseline)!.Pin;
                if (change.Incoming is null) { next.Pins.RemoveAll(p => p.Pin == pin); continue; }
                PinAssignment? existing = next.Pins.FirstOrDefault(p => p.Pin == pin);
                next.Pins.RemoveAll(p => p.Pin == pin);
                PinAssignment assignment = existing is null ? new() { Pin = pin } : ClonePin(existing);
                assignment.Pin = pin; assignment.Function = change.Incoming.Function; assignment.Label = change.Incoming.Label;
                assignment.PullUp = change.Incoming.PullUp; assignment.PullDown = change.Incoming.PullDown; assignment.InitialHigh = change.Incoming.InitialHigh;
                assignment.DriveStrength=change.Incoming.DriveStrength;assignment.InterruptMode=change.Incoming.InterruptMode;assignment.Hold=change.Incoming.Hold;
                next.Pins.Add(assignment);
            }
            else if (change.Category == "peripheral")
            {
                string shili = (change.Incoming ?? change.Baseline)!.Instance;
                if (change.Incoming is null) { next.Peripherals.RemoveAll(p => p.Instance == shili); continue; }
                PeripheralConfig? existing = next.Peripherals.FirstOrDefault(p => p.Instance == shili);
                PeripheralConfig peizhi = existing is null ? new() { Instance = shili } : ClonePeripheral(existing);
                peizhi.Kind = change.Incoming.Kind; peizhi.Instance = change.Incoming.Instance;
                var prior=change.Baseline;
                if(prior is not null)
                    foreach(var jian in prior.Parameters.Keys.Where(k=>!change.Incoming.Parameters.ContainsKey(k)))
                        if(peizhi.Parameters.TryGetValue(jian,out string? zhi)&&zhi==prior.Parameters[jian])peizhi.Parameters.Remove(jian);
                foreach(var pair in change.Incoming.Parameters)peizhi.Parameters[pair.Key]=pair.Value;
                // A removed imported value must disappear, without erasing an unrelated manual override.
                if(!string.IsNullOrWhiteSpace(change.Incoming.ClockSource)||prior is not null&&peizhi.ClockSource==prior.ClockSource)
                    peizhi.ClockSource=change.Incoming.ClockSource;
                if(prior is not null)
                {
                    var incomingNames=change.Incoming.Devices.Select(d=>d.Name).ToHashSet(StringComparer.Ordinal);
                    foreach(var removed in prior.Devices.Where(d=>!incomingNames.Contains(d.Name)))
                        peizhi.Devices.RemoveAll(d=>DeviceValue(d)==DeviceValue(removed));
                }
                foreach(var qijian in change.Incoming.Devices)
                {
                    var existingDevice=peizhi.Devices.FirstOrDefault(d=>d.Name==qijian.Name);
                    if(existingDevice is not null)peizhi.Devices.Remove(existingDevice);
                    peizhi.Devices.AddRange(CloneDevices([qijian]));
                }
                next.Peripherals.RemoveAll(p => p.Instance == shili);
                next.Peripherals.Add(peizhi);
            }
        }

        SchematicSnapshot kuaizhao = plan.Recognition.Snapshot;
        SchematicControllerCandidate? controller = plan.Recognition.SelectedController;
        SchematicSyncState zhuangtai = current.SchematicSync ?? new();
        List<SchematicProposal> baseline = [];
        HashSet<string> baselineIds = new(StringComparer.Ordinal);
        foreach (SchematicProposal latest in plan.Recognition.Proposals.Where(p => p.IsApplicable))
        {
            SchematicProposal? now = CurrentProposal(next, latest);
            if(now is not null&&(accepted.Contains(latest.Id)||SemanticEqual(now,latest))&&baselineIds.Add(latest.Id))baseline.Add(Clone(latest));
        }
        foreach (SchematicProposal old in zhuangtai.Baseline.Where(p => p.IsPin || p.IsPeripheral))
        {
            if (baselineIds.Contains(old.Id)) continue;
            bool pending=plan.Changes.Any(c=>c.Id==old.Id&&!accepted.Contains(c.Id));
            if (CurrentProposal(next, old) is null && !pending) continue;
            if (baselineIds.Add(old.Id)) baseline.Add(Clone(old));
        }
        next.SchematicSync = new SchematicSyncState
        {
            Connector = "ESP32CubeMX Connector",
            ProjectId = kuaizhao.ProjectId,
            ProjectName = string.IsNullOrWhiteSpace(kuaizhao.ProjectName) ? zhuangtai.ProjectName : kuaizhao.ProjectName,
            SchematicUuid = kuaizhao.SchematicUuid,
            ControllerRef = controller?.Reference ?? zhuangtai.ControllerRef,
            Target = controller?.Target ?? zhuangtai.Target,
            PackageId = next.PackageId,
            SnapshotHash = kuaizhao.Hash,
            LastSyncedAt = DateTimeOffset.UtcNow.ToString("O"),
            Baseline = baseline.OrderBy(p => p.Category == "pin" ? 0 : 1).ThenBy(p => p.Pin).ThenBy(p => p.Instance, StringComparer.Ordinal).ToList()
        };
        next.BoardDevices.RemoveAll(d=>d.AutoDiscovered);
        next.BoardDevices.AddRange(BoardSupport.Infer(next,kuaizhao).Where(d=>next.BoardDevices.All(old=>old.Name!=d.Name)));
        return next;
    }

    private static PinAssignment ClonePin(PinAssignment p) => new()
    {
        Pin = p.Pin, Function = p.Function, Label = p.Label, Locked = p.Locked, PullUp = p.PullUp, PullDown = p.PullDown,
        InitialHigh = p.InitialHigh, DriveStrength = p.DriveStrength, InterruptMode = p.InterruptMode, Hold = p.Hold
    };

    private static PeripheralConfig ClonePeripheral(PeripheralConfig p) => new()
    {
        Kind = p.Kind, Instance = p.Instance, ClockSource = p.ClockSource,
        Parameters = new Dictionary<string, string>(p.Parameters),
        Devices = CloneDevices(p.Devices)
    };

    private static SchematicProposal Clone(SchematicProposal p) => new()
    {
        Id = p.Id, Category = p.Category, Title = p.Title, Detail = p.Detail, Evidence = p.Evidence,
        Confidence = p.Confidence, Pin = p.Pin, Function = p.Function, PullUp = p.PullUp, PullDown = p.PullDown,
        InitialHigh = p.InitialHigh,Label=p.Label,Net=p.Net,Kind=p.Kind,Instance=p.Instance,DriveStrength=p.DriveStrength,InterruptMode=p.InterruptMode,Hold=p.Hold,
        Parameters = new Dictionary<string, string>(p.Parameters),ClockSource=p.ClockSource,Devices=CloneDevices(p.Devices),PackageId=p.PackageId,
        SuggestedDefault=p.SuggestedDefault,Origin=p.Origin,GroupId=p.GroupId
    };
}
