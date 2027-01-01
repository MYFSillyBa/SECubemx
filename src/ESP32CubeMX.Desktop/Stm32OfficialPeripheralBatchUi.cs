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
    private bool _batchModeEnabled;
    private readonly Dictionary<string,Stm32PeripheralModeRequest> _pendingModes=new(StringComparer.OrdinalIgnoreCase);
    private const int MaxQueuedModes=32;
    private string _batchNotice="";
    private TextBlock? _batchNoticeText;
    private Action? _refreshBatchQueueView;
    private Func<Stm32OfficialProject,IReadOnlyList<Stm32PeripheralModeRequest>,Action<string>?,CancellationToken,Task<Stm32PeripheralModeChange>>? _batchModeChangeOverride=null;

    private static bool CanQueueMode(Stm32OfficialIp ip) =>
        Stm32ActionRules.CanBatchMode(ip)&&!IsSystemIp(ip)&&ResourceCategory(ip).Order!=5&&!Stm32OfficialPinEditing.Same(ip.Name,GpioIpName);
    private bool Queueing(Stm32OfficialIp ip)=>_batchModeEnabled&&CanQueueMode(ip);
    private string? PendingMode(string instance)=>_pendingModes.TryGetValue(instance,out var xiangmuXiang)?xiangmuXiang.Mode:null;
    private bool HasPendingModes=>_pendingModes.Count>0;
    private string BatchTitleSuffix=>HasPendingModes?$" · {_pendingModes.Count} 项待处理":"";

    private void czplmszt()
    {
        _batchModeEnabled=false;_pendingModes.Clear();_batchNotice="";
        _batchNoticeText=null;_refreshBatchQueueView=null;
    }
    private void BatchNotice(string message)
    {
        _batchNotice=message;
        if(_batchNoticeText is {} wenben)wenben.Text=message;
        SetStatus(message);
    }
    private bool GuardPendingModes(string operationName)
    {
        if(!HasPendingModes)return false;
        BatchNotice($"仍有 {_pendingModes.Count} 项批量模式待处理；请先应用或清空队列，再{operationName}。");
        return true;
    }
    private void sxpldl()
    {
        if(project is null)return;
        Title=$"SECubemx — {project.Name}{(dirty?" *":"")}"+BatchTitleSuffix;
        if(activePage=="pins"&&_refreshBatchQueueView is {} refresh)refresh();
        else RefreshWorkspace();
    }

    private void pdwsms(Stm32OfficialIp ip,string mode,IReadOnlyList<string> active)
    {
        if(busy||project is null||device is null||!Queueing(ip))return;
        if(!Stm32OfficialPeripheralEditing.Modes(database,ip).Contains(mode,StringComparer.OrdinalIgnoreCase))return;
        if(active.Contains(mode,StringComparer.OrdinalIgnoreCase))
        {
            if(_pendingModes.Remove(ip.Instance))
            {
                BatchNotice($"{ip.Instance} 已恢复当前活动模式，移除了待处理项。");
                sxpldl();
            }
            return;
        }
        if(!_pendingModes.ContainsKey(ip.Instance)&&_pendingModes.Count>=MaxQueuedModes)
        {
            BatchNotice($"最多同时登记 {MaxQueuedModes} 项，请先应用或移除部分队列。");
            sxpldl();return;
        }
        _pendingModes[ip.Instance]=new(ip.Instance,mode);
        BatchNotice($"{ip.Instance} → {mode} 已加入待处理队列，尚未分配或校验引脚。");
        sxpldl();
    }

    private Control BuildBatchModePanel()
    {
        var mianban=new StackPanel{Spacing=5};
        var toggle=PinId(new CheckBox{Content="批量配置外设",IsChecked=_batchModeEnabled,FontSize=12,
            IsEnabled=!busy},"Stm32BatchModeToggle");
        ToolTip.SetTip(toggle,"连续选择多个普通外设模式，然后一次执行原生引脚分配。默认单项即时校验。");
        toggle.Click+=(_,_) =>
        {
            if(busy)return;
            if(toggle.IsChecked!=true&&GuardPendingModes("关闭批量模式")){toggle.IsChecked=true;return;}
            _batchModeEnabled=toggle.IsChecked==true;
            BatchNotice(_batchModeEnabled?"批量开启：依次选择多个普通外设模式，最后统一应用。":"普通模式：选择一项立即本地校验。");
            sxpldl();
        };
        mianban.Children.Add(toggle);
        if(!_batchModeEnabled&&!HasPendingModes)return mianban;

        mianban.Children.Add(PinId(Text($"待处理 {_pendingModes.Count} / {MaxQueuedModes}（未生效）"),"Stm32BatchModeCount"));
        if(HasPendingModes)
        {
            var liebiao=new StackPanel{Spacing=3};
            foreach(var tiaomu in _pendingModes.Values)
            {
                var hang=new Grid{ColumnDefinitions=new("*,Auto"),ColumnSpacing=5};
                var shuomingWenzi=new TextBlock{Text=tiaomu.Instance+" · "+tiaomu.Mode,FontSize=12,TextWrapping=TextWrapping.Wrap,VerticalAlignment=VerticalAlignment.Center};
                hang.Children.Add(shuomingWenzi);
                var remove=PinId(MakeButton("移除",()=>
                {
                    if(!busy&&_pendingModes.Remove(tiaomu.Instance))
                    {BatchNotice($"已移除 {tiaomu.Instance} 待处理项。");sxpldl();}
                    return Task.CompletedTask;
                }),"Stm32BatchRemove-"+tiaomu.Instance);
                remove.Padding=new Thickness(5,3);remove.FontSize=12;remove.IsEnabled=!busy;
                Grid.SetColumn(remove,1);hang.Children.Add(remove);liebiao.Children.Add(hang);
            }
            var scroll=Scroll(liebiao);scroll.MaxHeight=125;mianban.Children.Add(scroll);
        }
        else mianban.Children.Add(Text("选模式只登记待处理，不会立即启动引擎。"));

        var caozuoJi=new Grid{ColumnDefinitions=new("*,Auto"),ColumnSpacing=4};
        var apply=PinId(MakeButton("统一应用",ApplyBatchPeripheralModesAsync,true),"Stm32BatchModeApply");
        apply.HorizontalAlignment=HorizontalAlignment.Stretch;apply.HorizontalContentAlignment=HorizontalAlignment.Center;
        apply.IsEnabled=HasPendingModes&&!busy;apply.Padding=new Thickness(5,5);
        caozuoJi.Children.Add(apply);
        var clear=PinId(MakeButton("清空",()=>
        {
            if(!busy&&HasPendingModes)
            {_pendingModes.Clear();BatchNotice("已清空待处理队列，现有工程未更改。");sxpldl();}
            return Task.CompletedTask;
        }),"Stm32BatchModeClear");
        clear.IsEnabled=HasPendingModes&&!busy;clear.Padding=new Thickness(7,5);Grid.SetColumn(clear,1);caozuoJi.Children.Add(clear);
        mianban.Children.Add(caozuoJi);
        _batchNoticeText=PinId(new TextBlock{Text=_batchNotice,FontSize=11.5,Foreground=Ui.Muted,TextWrapping=TextWrapping.Wrap},"Stm32BatchModeNotice");
        var noticeScroll=Scroll(_batchNoticeText);noticeScroll.MaxHeight=74;mianban.Children.Add(noticeScroll);
        return new Border{Background=Ui.Subtle,BorderBrush=Ui.Edge,BorderThickness=new Thickness(1),CornerRadius=new CornerRadius(5),
            Padding=new Thickness(7),Child=mianban};
    }

    private async Task ApplyBatchPeripheralModesAsync()
    {
        if(busy||project is null||device is null||!HasPendingModes||HoldForTrustZoneChoice())return;
        var laiyuan=project;
        var requests=_pendingModes.Values.ToArray();
        var kuaizhao=Stm32OfficialProjectStore.Clone(laiyuan);
        var fingerprint=Stm32OfficialProjectStore.Fingerprint(laiyuan);
        var locks=(laiyuan.PinEditLocks??[]).ToArray();
        using var cts=new CancellationTokenSource();operation=cts;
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
                if(busy&&operation==cts)Progress();
            });
            var change=_batchModeChangeOverride is {} run ? await run(kuaizhao,requests,jindu,cts.Token)
                : await engine.ChangePeripheralModesAsync(kuaizhao,requests,jindu,cts.Token);
            lastLog=change.Log;lastErrors=change.Errors;
            cts.Token.ThrowIfCancellationRequested();
            if(!ReferenceEquals(project,laiyuan)||fingerprint!=Stm32OfficialProjectStore.Fingerprint(laiyuan)||
               !(laiyuan.PinEditLocks??[]).SequenceEqual(locks,StringComparer.OrdinalIgnoreCase))
                tishi="工程在运行期间已变化；整批结果未应用，队列保留。";
            else if(!change.Succeeded||change.Project is not {} verified)
                tishi="统一应用失败，工程未更改；队列保留："+(change.Errors.Count>0?string.Join("；",change.Errors):"本地配置不支持此模式或引脚冲突。");
            else if(!Stm32OfficialPinEditing.Same(verified.DeviceId,laiyuan.DeviceId)||string.IsNullOrWhiteSpace(verified.VerifiedIoc)||
                    verified.VerifiedFingerprint!=Stm32OfficialProjectStore.Fingerprint(verified)||
                    requests.Any(r=>!Stm32OfficialPeripheralEditing.ActiveModes(verified,r.Instance).Contains(r.Mode,StringComparer.OrdinalIgnoreCase)))
                tishi="统一应用未得到完整原生结果，工程未更改；队列保留。";
            else
            {
                undo.Push(Stm32OfficialProjectStore.Clone(laiyuan));redo.Clear();
                project=verified;dirty=true;
                _pendingModes.Clear();
                tishi=$"已统一校验 {requests.Length} 项外设，显示实际引脚和活动模式；可继续登记下一批。";
            }
        }
        catch(OperationCanceledException){tishi="已取消统一应用；原工程未更改，待处理队列保留。";}
        catch(Exception ex){lastErrors=[ex.Message];lastLog=ex.ToString();tishi="统一应用失败，队列保留："+ex.Message;}
        finally
        {
            dingshiqi.Stop();operation=null;SetBusy(false);
            _batchNotice=tishi;RefreshWorkspace();BatchNotice(tishi);
        }
    }
}
