using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using ESP32CubeMX.Core;

namespace ESP32CubeMX.Desktop;

internal sealed partial class Stm32OfficialWindow
{
    // Test seam for the transaction boundary; the production path always uses CubeMX.
    private Func<Stm32OfficialProject,string,string?,Action<string>?,CancellationToken,Task<Stm32PeripheralModeChange>>? _modeChangeOverride = null;
    private Stm32OfficialProject? _moshiTishiGongcheng;
    private string? _moshiTishiShili;
    private string _moshiTishi = "";

    private Stm32OfficialProject? _moshiShituGongcheng;
    private readonly Dictionary<string,IReadOnlyList<string>> _moshiShituHuancun=new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string,string[]> _sharedSignalCache=new(StringComparer.OrdinalIgnoreCase);
    private static string[] SharedSignals(IReadOnlyDictionary<string,string> values,string signal)
    {
        string jian="SH."+signal+".";
        if(!int.TryParse(values.GetValueOrDefault(jian+"ConfNb"),out int shuliang)||shuliang is <1 or >16)return [];
        return Enumerable.Range(0,shuliang).Select(i=>values.GetValueOrDefault(jian+i,"").Split(',')[0]).Where(s=>s.Length>0).Distinct().ToArray();
    }

    // Resource search and editor switches within one view should not reparse the same
    // IOC repeatedly. Every project replacement or workspace rebuild invalidates the cache.
    private void czmssthc()
    {
        _moshiShituGongcheng=project;_moshiShituHuancun.Clear();_sharedSignalCache.Clear();
        if(project is not null&&device is not null){
            var iocGongcheng=Stm32IocDocument.Parse(string.IsNullOrEmpty(project.VerifiedIoc)?project.InitialIoc:project.VerifiedIoc);
            foreach(var fenzu in iocGongcheng.Keys.Where(k=>k.StartsWith("SH.",StringComparison.Ordinal)&&k.EndsWith(".ConfNb",StringComparison.Ordinal)).Select(k=>k[3..^7]))
                _sharedSignalCache[fenzu]=SharedSignals(iocGongcheng,fenzu);
            foreach(var (shili,moshiJi) in Stm32OfficialPeripheralEditing.ActiveModeMap(project,device.Peripherals.Select(i=>i.Instance)))
                _moshiShituHuancun[shili]=moshiJi;
        }
    }
    private IReadOnlyList<string> ConfirmedModes(string instance)
    {
        if(project is null)return [];
        if(!ReferenceEquals(_moshiShituGongcheng,project))czmssthc();
        if(!_moshiShituHuancun.TryGetValue(instance,out var moshiJi))
            _moshiShituHuancun[instance]=moshiJi=Stm32OfficialPeripheralEditing.ActiveModes(project,instance);
        return moshiJi;
    }

    // CubeMX can encode peripheral pins as a shared signal S_TIMx_... rather than
    // TIMx_..., and it can add virtual VP_ entries. Only actual I/O pads count here.
    private bool sfwsxh(string instance,string signal,Stm32OfficialProject? snapshot=null)
    {
        if(signal.StartsWith(instance+"_",StringComparison.OrdinalIgnoreCase)||signal.StartsWith("S_"+instance+"_",StringComparison.OrdinalIgnoreCase))return true;
        if(!signal.StartsWith("ADCx_IN",StringComparison.Ordinal))return false;
        string[] fenzu;
        if(snapshot!=null&&!ReferenceEquals(snapshot,project)){
            var zhiJi=Stm32IocDocument.Parse(string.IsNullOrEmpty(snapshot.VerifiedIoc)?snapshot.InitialIoc:snapshot.VerifiedIoc);
            fenzu=SharedSignals(zhiJi,signal);
        }else{
            if(!ReferenceEquals(_moshiShituGongcheng,project))czmssthc();
            fenzu=_sharedSignalCache.GetValueOrDefault(signal)??[];
        }
        return fenzu.Any(x=>x.StartsWith(instance+"_",StringComparison.OrdinalIgnoreCase));
    }
    private string ViewSignal(string signal)
    {
        if(!signal.StartsWith("ADCx_IN",StringComparison.Ordinal))return signal;
        if(!ReferenceEquals(_moshiShituGongcheng,project))czmssthc();
        return _sharedSignalCache.TryGetValue(signal,out var shijiZhi)&&shijiZhi.Length>0?string.Join(" / ",shijiZhi):signal;
    }
    private bool IsPhysicalIo(string pin) => device?.Pins.Any(p=>p.IsIo&&!p.IsVirtual&&
        Stm32OfficialPinEditing.Same(p.Name,pin))==true;
    private int AssignedPeripheralPinCount(string instance,IReadOnlyDictionary<string,string> map) =>
        map.Count(p=>sfwsxh(instance,p.Value)&&IsPhysicalIo(p.Key));

    private string ModeSummary(Stm32OfficialIp ip, IReadOnlyList<string> modes)
    {
        int yifenpeiXiang=AssignedPeripheralPinCount(ip.Instance,PinAssignments);
        string zhuangtai=modes.Count>0?string.Join(" / ",modes.Select(m=>Stm32ChineseUi.WithToken(Stm32ChineseUi.Mode(m),m))):yifenpeiXiang>0?"有引脚，模式待确认":"未启用";
        return zhuangtai + $" · {yifenpeiXiang} 个引脚"+(PendingMode(ip.Instance) is {} daichuliXiang?$"\n待处理：{daichuliXiang}（未生效）":"");
    }

    private ComboBox cjmsxzq(Stm32OfficialIp ip,IReadOnlyList<string> choices,
        IReadOnlyList<string> active,string id)
    {
        var queued=PendingMode(ip.Instance);
        var zuhekuang=PinId(new ComboBox
        {
            ItemsSource=choices, PlaceholderText="选择工作模式",
            HorizontalAlignment=HorizontalAlignment.Stretch,
            IsEnabled=choices.Count>0&&!busy,
            SelectedItem=queued is not null?choices.FirstOrDefault(m=>Stm32OfficialPinEditing.Same(m,queued)):active.Count==1?choices.FirstOrDefault(m=>Stm32OfficialPinEditing.Same(m,active[0])):null
        },id);
        ToolTip.SetTip(zuhekuang,Queueing(ip)?"批量模式：选择只登记待处理，统一应用前不会分配引脚。":"选择模式后即由本地器件规则分配并校验引脚；冲突不会覆盖现有设置。");
        zuhekuang.SelectionChanged+=async (_,_) =>
        {
            if(busy||zuhekuang.SelectedItem is not string yixuanzeXiang)return;
            if(Queueing(ip))pdwsms(ip,yixuanzeXiang,active);
            else if(!active.Contains(yixuanzeXiang,StringComparer.OrdinalIgnoreCase))await ybyywsms(ip,yixuanzeXiang);
        };
        return zuhekuang;
    }

    private Button cjmsjyx(Stm32OfficialIp ip,IReadOnlyList<string> active,string id)
    {
        var anniu=PinId(cjan("禁用此实例",()=>ybyywsms(ip,null)),id);
        anniu.IsEnabled=!busy&&!Stm32OfficialPinEditing.Same(ip.Name,GpioIpName)&&(active.Count>0||AssignedPeripheralPinCount(ip.Instance,PinAssignments)>0);
        anniu.HorizontalAlignment=HorizontalAlignment.Stretch;anniu.HorizontalContentAlignment=HorizontalAlignment.Center;
        ToolTip.SetTip(anniu,"仅在本地校验确认能够安全移除此实例时提交；已锁定或手动配置的引脚优先保留。");
        return anniu;
    }

    private void xsmsts(StackPanel stack,Stm32OfficialIp ip)
    {
        if(ReferenceEquals(project,_moshiTishiGongcheng)&&Stm32OfficialPinEditing.Same(ip.Instance,_moshiTishiShili)&&_moshiTishi.Length>0)
            stack.Children.Add(PinId(new TextBlock{Text=_moshiTishi,Foreground=Ui.Ink,TextWrapping=TextWrapping.Wrap,
                Margin=new Thickness(0,3,0,3)},"Stm32PeripheralModeNotice"));
    }

    private async Task ybyywsms(Stm32OfficialIp ip,string? mode,string? group=null,string? resetOnlyMode=null)
    {
        if(busy||project is null||device is null||HoldForTrustZoneChoice())return;
        if(bhdclmsjh("单项配置或禁用外设")){sxpldl();return;}
        var laiyuan=project;
        var huodongXiang=ConfirmedModes(ip.Instance);
        if(mode is not null&&huodongXiang.Contains(mode,StringComparer.OrdinalIgnoreCase))return;
        if(mode is not null&&!Stm32OfficialPeripheralEditing.Modes(database,ip).Contains(mode,StringComparer.OrdinalIgnoreCase))
        {szzt("此模式不在当前设备的公开官方模式中。");return;}
        var kuaizhao=Stm32OfficialProjectStore.Clone(laiyuan);
        string zhiwen=Stm32OfficialProjectStore.Fingerprint(laiyuan);
        var zhiqianZhi=Stm32OfficialPinEditing.Assignments(laiyuan);
        var quxiaoLingpaiYuan=new CancellationTokenSource(); operation=quxiaoLingpaiYuan;
        string verb=mode is null?"禁用":mode;
        string tishi="";
        selectedIp=ip.Instance;_inspectorIndex=1;
        SetBusy(true,true);
        var yiyongShijian=System.Diagnostics.Stopwatch.StartNew();
        string phase="准备本地配置";
        void gxjd()=>statusText.Text=$"{ip.Instance} · {verb} · {phase}（{(int)yiyongShijian.Elapsed.TotalSeconds}秒，可查看/缩放图或取消）";
        var dingshiqi=new DispatcherTimer{Interval=TimeSpan.FromSeconds(1)};
        dingshiqi.Tick+=(_,_)=>gxjd();gxjd();dingshiqi.Start();
        try
        {
            Action<string> jindu=line=>Dispatcher.UIThread.Post(()=>
            {
                if(line.StartsWith("config load",StringComparison.OrdinalIgnoreCase)||line.StartsWith("load ",StringComparison.OrdinalIgnoreCase))phase="加载工程";
                else if(line.StartsWith("set mode",StringComparison.OrdinalIgnoreCase)||line.StartsWith("reset mode",StringComparison.OrdinalIgnoreCase))phase="配置模式与引脚";
                else if(line.StartsWith("get mode active",StringComparison.OrdinalIgnoreCase))phase="核对实际活动模式";
                else if(line.StartsWith("config saveext",StringComparison.OrdinalIgnoreCase))phase="读取本地配置结果";
                if(busy)gxjd();
            });
            Stm32PeripheralModeChange biangeng;
            if(group is not null)
                biangeng=_systemModeChangeOverride is {} mock ? await mock(kuaizhao,ip.Instance,group,mode,resetOnlyMode,jindu,quxiaoLingpaiYuan.Token):
                    resetOnlyMode is not null?await engine.ResetPeripheralGroupOptionAsync(kuaizhao,ip.Instance,group,resetOnlyMode,jindu,quxiaoLingpaiYuan.Token):
                    await engine.ChangePeripheralGroupAsync(kuaizhao,ip.Instance,group,mode,jindu,quxiaoLingpaiYuan.Token);
            else biangeng=_modeChangeOverride is {} run ? await run(kuaizhao,ip.Instance,mode,jindu,quxiaoLingpaiYuan.Token)
                : await engine.ChangePeripheralModeAsync(kuaizhao,ip.Instance,mode,jindu,quxiaoLingpaiYuan.Token);
            lastLog=biangeng.Log;lastErrors=biangeng.Errors;
            quxiaoLingpaiYuan.Token.ThrowIfCancellationRequested();
            if(!ReferenceEquals(project,laiyuan)||zhiwen!=Stm32OfficialProjectStore.Fingerprint(laiyuan)||
               !(laiyuan.PinEditLocks??[]).SequenceEqual(kuaizhao.PinEditLocks??[],StringComparer.OrdinalIgnoreCase))
                tishi="工程在运行期间已变更，本地结果未应用。";
            else if(!biangeng.Succeeded||biangeng.Project is not {} verified)
                tishi="未更改工程："+(biangeng.Errors.Count>0?string.Join("；",biangeng.Errors.Select(e=>e.Trim().Equals("KO",StringComparison.OrdinalIgnoreCase)?"本地引擎未接受此模式，可能缺少可用引脚或存在模式冲突（KO）":e)):"本地引擎无法完成此配置，请检查冲突或已锁定引脚。");
            else if(string.IsNullOrWhiteSpace(verified.VerifiedIoc)||verified.VerifiedFingerprint!=Stm32OfficialProjectStore.Fingerprint(verified))
                tishi="未返回当前配置的有效校验结果，工程未更改。";
            else
            {
                undo.Push(Stm32OfficialProjectStore.Clone(laiyuan));redo.Clear();
                project=verified;dirty=true;
                var zhihouZhi=Stm32OfficialPinEditing.Assignments(verified);
                var xinjianYinjiaojihe=zhihouZhi.Where(x=>sfwsxh(ip.Instance,x.Value)&&IsPhysicalIo(x.Key)&&
                    (!zhiqianZhi.TryGetValue(x.Key,out var jiuXiang)||!Stm32OfficialPinEditing.Same(jiuXiang,x.Value))).Select(x=>x.Key).ToArray();
                var removed=zhiqianZhi.Where(x=>sfwsxh(ip.Instance,x.Value,laiyuan)&&IsPhysicalIo(x.Key)&&
                    (!zhihouZhi.TryGetValue(x.Key,out var dangqianZhi)||!Stm32OfficialPinEditing.Same(dangqianZhi,x.Value))).Select(x=>x.Key).ToArray();
                var dangqianMoshijihe=ConfirmedModes(ip.Instance);
                tishi=$"{ip.Instance} 已通过本地校验："+(dangqianMoshijihe.Count==0?"当前无已确认模式":string.Join(" / ",dangqianMoshijihe));
                if(xinjianYinjiaojihe.Length>0)tishi+="；自动分配 "+string.Join("、",xinjianYinjiaojihe);
                if(removed.Length>0)tishi+="；移除 "+string.Join("、",removed);
                tishi+="。";
            }
        }
        catch(OperationCanceledException){tishi="已取消，工程未更改。";}
        catch(Exception yichang){lastErrors=[yichang.Message];lastLog=yichang.ToString();tishi="未更改工程："+yichang.Message;}
        finally
        {
            dingshiqi.Stop();operation=null;quxiaoLingpaiYuan.Dispose();SetBusy(false);
            _moshiTishiGongcheng=project;_moshiTishiShili=ip.Instance;_moshiTishi=tishi;
            // Rebuild from the confirmed snapshot after both success and refusal. The existing
            // package camera and the selected pad are retained; the mode picker restores actual state.
            RefreshWorkspace();
            szzt(tishi);
        }
    }
}
