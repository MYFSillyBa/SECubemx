using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using ESP32CubeMX.Core;

namespace ESP32CubeMX.Desktop;

internal sealed partial class Stm32OfficialWindow
{
    // The queue is a UI-only draft, never part of the .stmx action log or confirmed pinout.
    private bool _piliangMoshiYiqiyong;
    private readonly Dictionary<string,Stm32PeripheralModeRequest> _daichuliMoshijihe=new(StringComparer.OrdinalIgnoreCase);
    private const int MaxQueuedModes=32;
    private string _piliangTishi="";
    private TextBlock? _piliangTishiWenben;
    private Action? _shuaxinPiliangPaiduiShitu;
    private Func<Stm32OfficialProject,IReadOnlyList<Stm32PeripheralModeRequest>,Action<string>?,CancellationToken,Task<Stm32PeripheralModeChange>>? _batchModeChangeOverride=null;

    private static bool CanQueueMode(Stm32OfficialIp ip) =>
        Stm32ActionRules.CanBatchMode(ip)&&!sfxtip(ip)&&ResourceCategory(ip).Order!=5&&!Stm32OfficialPinEditing.Same(ip.Name,GpioIpName);
    private bool Queueing(Stm32OfficialIp ip)=>_piliangMoshiYiqiyong&&CanQueueMode(ip);
    private string? PendingMode(string instance)=>_daichuliMoshijihe.TryGetValue(instance,out var xiangmuXiang)?xiangmuXiang.Mode:null;
    private bool HasPendingModes=>_daichuliMoshijihe.Count>0;
    private string BatchTitleSuffix=>HasPendingModes?$" · {_daichuliMoshijihe.Count} 项待处理":"";

    private void czplmszt()
    {
        _piliangMoshiYiqiyong=false;_daichuliMoshijihe.Clear();_piliangTishi="";
        _piliangTishiWenben=null;_shuaxinPiliangPaiduiShitu=null;
    }
    private void BatchNotice(string message)
    {
        _piliangTishi=message;
        if(_piliangTishiWenben is {} wenben)wenben.Text=message;
        szzt(message);
    }
    private bool bhdclmsjh(string operationName)
    {
        if(!HasPendingModes)return false;
        BatchNotice($"仍有 {_daichuliMoshijihe.Count} 项批量模式待处理；请先应用或清空队列，再{operationName}。");
        return true;
    }
    private void sxpldl()
    {
        if(project is null)return;
        Title=$"SECubemx — {project.Name}{(dirty?" *":"")}"+BatchTitleSuffix;
        if(activePage=="pins"&&_shuaxinPiliangPaiduiShitu is {} refresh)refresh();
        else RefreshWorkspace();
    }

    private void pdwsms(Stm32OfficialIp ip,string mode,IReadOnlyList<string> active)
    {
        if(busy||project is null||device is null||!Queueing(ip))return;
        if(!Stm32OfficialPeripheralEditing.Modes(database,ip).Contains(mode,StringComparer.OrdinalIgnoreCase))return;
        if(active.Contains(mode,StringComparer.OrdinalIgnoreCase))
        {
            if(_daichuliMoshijihe.Remove(ip.Instance))
            {
                BatchNotice($"{ip.Instance} 已恢复当前活动模式，移除了待处理项。");
                sxpldl();
            }
            return;
        }
        if(!_daichuliMoshijihe.ContainsKey(ip.Instance)&&_daichuliMoshijihe.Count>=MaxQueuedModes)
        {
            BatchNotice($"最多同时登记 {MaxQueuedModes} 项，请先应用或移除部分队列。");
            sxpldl();return;
        }
        _daichuliMoshijihe[ip.Instance]=new(ip.Instance,mode);
        BatchNotice($"{ip.Instance} → {mode} 已加入待处理队列，尚未分配或校验引脚。");
        sxpldl();
    }

    private Control gjplmsmb()
    {
        var mianban=new StackPanel{Spacing=5};
        var qiehuanXiang=PinId(new CheckBox{Content="批量配置外设",IsChecked=_piliangMoshiYiqiyong,FontSize=12,
            IsEnabled=!busy},"Stm32BatchModeToggle");
        ToolTip.SetTip(qiehuanXiang,"连续选择多个普通外设模式，然后一次执行原生引脚分配。默认单项即时校验。");
        qiehuanXiang.Click+=(_,_) =>
        {
            if(busy)return;
            if(qiehuanXiang.IsChecked!=true&&bhdclmsjh("关闭批量模式")){qiehuanXiang.IsChecked=true;return;}
            _piliangMoshiYiqiyong=qiehuanXiang.IsChecked==true;
            BatchNotice(_piliangMoshiYiqiyong?"批量开启：依次选择多个普通外设模式，最后统一应用。":"普通模式：选择一项立即本地校验。");
            sxpldl();
        };
        mianban.Children.Add(qiehuanXiang);
        if(!_piliangMoshiYiqiyong&&!HasPendingModes)return mianban;

        mianban.Children.Add(PinId(Text($"待处理 {_daichuliMoshijihe.Count} / {MaxQueuedModes}（未生效）"),"Stm32BatchModeCount"));
        if(HasPendingModes)
        {
            var liebiao=new StackPanel{Spacing=3};
            foreach(var tiaomu in _daichuliMoshijihe.Values)
            {
                var hang=new Grid{ColumnDefinitions=new("*,Auto"),ColumnSpacing=5};
                var shuomingWenzi=new TextBlock{Text=tiaomu.Instance+" · "+tiaomu.Mode,FontSize=12,TextWrapping=TextWrapping.Wrap,VerticalAlignment=VerticalAlignment.Center};
                hang.Children.Add(shuomingWenzi);
                var remove=PinId(cjan("移除",()=>
                {
                    if(!busy&&_daichuliMoshijihe.Remove(tiaomu.Instance))
                    {BatchNotice($"已移除 {tiaomu.Instance} 待处理项。");sxpldl();}
                    return Task.CompletedTask;
                }),"Stm32BatchRemove-"+tiaomu.Instance);
                remove.Padding=new Thickness(5,3);remove.FontSize=12;remove.IsEnabled=!busy;
                Grid.SetColumn(remove,1);hang.Children.Add(remove);liebiao.Children.Add(hang);
            }
            var gundongRongqi=Scroll(liebiao);gundongRongqi.MaxHeight=125;mianban.Children.Add(gundongRongqi);
        }
        else mianban.Children.Add(Text("选模式只登记待处理，不会立即启动引擎。"));

        var caozuoJi=new Grid{ColumnDefinitions=new("*,Auto"),ColumnSpacing=4};
        var apply=PinId(cjan("统一应用",ybyyplwsmsjh,true),"Stm32BatchModeApply");
        apply.HorizontalAlignment=HorizontalAlignment.Stretch;apply.HorizontalContentAlignment=HorizontalAlignment.Center;
        apply.IsEnabled=HasPendingModes&&!busy;apply.Padding=new Thickness(5,5);
        caozuoJi.Children.Add(apply);
        var clear=PinId(cjan("清空",()=>
        {
            if(!busy&&HasPendingModes)
            {_daichuliMoshijihe.Clear();BatchNotice("已清空待处理队列，现有工程未更改。");sxpldl();}
            return Task.CompletedTask;
        }),"Stm32BatchModeClear");
        clear.IsEnabled=HasPendingModes&&!busy;clear.Padding=new Thickness(7,5);Grid.SetColumn(clear,1);caozuoJi.Children.Add(clear);
        mianban.Children.Add(caozuoJi);
        _piliangTishiWenben=PinId(new TextBlock{Text=_piliangTishi,FontSize=11.5,Foreground=Ui.Muted,TextWrapping=TextWrapping.Wrap},"Stm32BatchModeNotice");
        var noticeScroll=Scroll(_piliangTishiWenben);noticeScroll.MaxHeight=74;mianban.Children.Add(noticeScroll);
        return new Border{Background=Ui.Subtle,BorderBrush=Ui.Edge,BorderThickness=new Thickness(1),CornerRadius=new CornerRadius(5),
            Padding=new Thickness(7),Child=mianban};
    }

    private async Task ybyyplwsmsjh()
    {
        if(busy||project is null||device is null||!HasPendingModes||HoldForTrustZoneChoice())return;
        var laiyuan=project;
        var requests=_daichuliMoshijihe.Values.ToArray();
        var kuaizhao=Stm32OfficialProjectStore.Clone(laiyuan);
        var zhiwen=Stm32OfficialProjectStore.Fingerprint(laiyuan);
        var locks=(laiyuan.PinEditLocks??[]).ToArray();
        using var quxiaoLingpaiYuan=new CancellationTokenSource();operation=quxiaoLingpaiYuan;
        string tishi="",phase="准备本地配置";
        var yiyongShijian=System.Diagnostics.Stopwatch.StartNew();
        SetBusy(true,true);
        void Progress()=>BatchNotice($"正在统一验证 {requests.Length} 项 · {phase}（{(int)yiyongShijian.Elapsed.TotalSeconds}秒）。确认前只显示现有引脚。");
        var dingshiqi=new DispatcherTimer{Interval=TimeSpan.FromSeconds(1)};
        dingshiqi.Tick+=(_,_)=>Progress();Progress();dingshiqi.Start();
        try
        {
            Action<string> jindu=line=>Dispatcher.UIThread.Post(()=>
            {
                if(line.StartsWith("config load",StringComparison.OrdinalIgnoreCase)||line.StartsWith("load ",StringComparison.OrdinalIgnoreCase))phase="加载工程";
                else if(line.StartsWith("set mode",StringComparison.OrdinalIgnoreCase))phase="逐项配置模式";
                else if(line.StartsWith("get mode active",StringComparison.OrdinalIgnoreCase))phase="核对活动模式";
                else if(line.StartsWith("config saveext",StringComparison.OrdinalIgnoreCase))phase="回读全部配置";
                if(busy&&operation==quxiaoLingpaiYuan)Progress();
            });
            var biangeng=_batchModeChangeOverride is {} run ? await run(kuaizhao,requests,jindu,quxiaoLingpaiYuan.Token)
                : await engine.ChangePeripheralModesAsync(kuaizhao,requests,jindu,quxiaoLingpaiYuan.Token);
            lastLog=biangeng.Log;lastErrors=biangeng.Errors;
            quxiaoLingpaiYuan.Token.ThrowIfCancellationRequested();
            if(!ReferenceEquals(project,laiyuan)||zhiwen!=Stm32OfficialProjectStore.Fingerprint(laiyuan)||
               !(laiyuan.PinEditLocks??[]).SequenceEqual(locks,StringComparer.OrdinalIgnoreCase))
                tishi="工程在运行期间已变化；整批结果未应用，队列保留。";
            else if(!biangeng.Succeeded||biangeng.Project is not {} verified)
                tishi="统一应用失败，工程未更改；队列保留："+(biangeng.Errors.Count>0?string.Join("；",biangeng.Errors):"本地配置不支持此模式或引脚冲突。");
            else if(!Stm32OfficialPinEditing.Same(verified.DeviceId,laiyuan.DeviceId)||string.IsNullOrWhiteSpace(verified.VerifiedIoc)||
                    verified.VerifiedFingerprint!=Stm32OfficialProjectStore.Fingerprint(verified)||
                    requests.Any(r=>!Stm32OfficialPeripheralEditing.ActiveModes(verified,r.Instance).Contains(r.Mode,StringComparer.OrdinalIgnoreCase)))
                tishi="统一应用未得到完整原生结果，工程未更改；队列保留。";
            else
            {
                undo.Push(Stm32OfficialProjectStore.Clone(laiyuan));redo.Clear();
                project=verified;dirty=true;
                _daichuliMoshijihe.Clear();
                tishi=$"已统一校验 {requests.Length} 项外设，显示实际引脚和活动模式；可继续登记下一批。";
            }
        }
        catch(OperationCanceledException){tishi="已取消统一应用；原工程未更改，待处理队列保留。";}
        catch(Exception yichang){lastErrors=[yichang.Message];lastLog=yichang.ToString();tishi="统一应用失败，队列保留："+yichang.Message;}
        finally
        {
            dingshiqi.Stop();operation=null;SetBusy(false);
            _piliangTishi=tishi;RefreshWorkspace();BatchNotice(tishi);
        }
    }
}
