using Avalonia.Controls;
using Avalonia.Threading;
using ESP32CubeMX.Core;

namespace ESP32CubeMX.Desktop;

internal sealed partial class Stm32OfficialWindow
{
    // Tests exercise the real controls and inject a deterministic official-snapshot transaction.
    // Production uses only the C# RCC evaluator; never starts the vendor executable.
    private Func<Stm32OfficialProject,Stm32OfficialAction,Action<string>?,CancellationToken,Task<Stm32ClockChange>>? _clockChangeOverride = null;
    private Stm32OfficialProject? _shizhongTishiGongcheng;
    private string _shizhongTishi="";
    private string? _clockRestoreFocusId;
    private TextBlock? _shizhongShuoming;
    private Stm32OfficialClockView? _shizhongShitu;
    private Button? _shizhongJiaoyanAnniu,_shizhongJiexiAnniu;

    private void PauseClockEditors()
    {
        if(activePage!="clock")return;
        _shizhongShitu?.SetEditingEnabled(false);
        if(_shizhongJiaoyanAnniu is not null)_shizhongJiaoyanAnniu.IsEnabled=false;
        if(_shizhongJiexiAnniu is not null)_shizhongJiexiAnniu.IsEnabled=false;
    }

    private string ClockNoteText()
    {
        string zhuangtai=IsVerified
            ?"本地 C# 时钟树。修改输入或在可调输出中输入目标频率，按回车后自动计算；— 表示当前未算出，只读。"
            :"有待校验修改；现在显示上次保存的快照，未求得的频率不推测。";
        return ReferenceEquals(_shizhongTishiGongcheng,project)&&_shizhongTishi.Length>0?_shizhongTishi+"\n"+zhuangtai:zhuangtai;
    }

    private void ClockStatus(string message)
    {
        _shizhongTishiGongcheng=project;_shizhongTishi=message;
        if(activePage=="clock"&&_shizhongShuoming is not null)_shizhongShuoming.Text=ClockNoteText();
        szzt(message);
    }

    private static Stm32ClockChange NativeClockResult(Stm32OfficialProject snapshot,string ioc)
    {
        snapshot.ValidationSource="Native";snapshot.InitialIoc=snapshot.VerifiedIoc=ioc;snapshot.VerifiedFingerprint=Stm32OfficialProjectStore.Fingerprint(snapshot);
        return new(true,snapshot,"SECubemx 本地 C# RCC 计算。",[]);
    }
    private Task<Stm32ClockChange> ybyxszbg(Stm32OfficialProject snapshot,Stm32OfficialAction action,Action<string>? progress,CancellationToken token)
    {
        if(_clockChangeOverride is {} run)return run(snapshot,action,progress,token);
        // One transaction engine validates pin/system routing, pending actions, RCC edits
        // and security context; do not let a direct clock call bypass project checks.
        return Task.Run(()=>engine.ChangeClockAsync(snapshot,action,progress,token),token);
    }
    private bool ClockSourceUnchanged(Stm32OfficialProject source,string fingerprint,IReadOnlyList<string> locks) =>
        ReferenceEquals(project,source)&&Stm32OfficialProjectStore.Fingerprint(source)==fingerprint&&
        (source.PinEditLocks??[]).SequenceEqual(locks,StringComparer.OrdinalIgnoreCase);

    private bool cnszjg(Stm32OfficialProject source,Stm32ClockChange result, out string error)
    {
        lastLog=result.Log;lastErrors=result.Errors;
        if(!result.Succeeded||result.Project is not {} verified)
        {
            error=result.Errors.Count>0?string.Join("；",result.Errors):"本地时钟引擎未接受此设置。";
            return false;
        }
        if(string.IsNullOrWhiteSpace(verified.VerifiedIoc)||verified.VerifiedFingerprint!=Stm32OfficialProjectStore.Fingerprint(verified))
        {
            error="未收到完整的本地时钟快照。";
            return false;
        }
        if(!string.Equals(verified.DeviceId,source.DeviceId,StringComparison.OrdinalIgnoreCase))
        {error="时钟计算返回的器件不一致。";return false;}
        undo.Push(Stm32OfficialProjectStore.Clone(source));redo.Clear();
        project=verified;dirty=true;
        error="";
        return true;
    }

    // Shared by diagram inputs, mux/enum/checkbox controls, clock resolve, and RCC system configuration.
    private async Task ybyyszbg(Stm32OfficialAction action,string? focusId=null)
    {
        if(project is null||device is null||busy||HoldForTrustZoneChoice())return;
        if(action.Kind==Stm32OfficialActionKind.Mode && action.Target=="RCC"){
            var ip=device.Peripherals.FirstOrDefault(p=>p.Instance=="RCC");
            if(ip!=null)await ybyywsms(ip,action.Name);
            return;
        }
        var laiyuan=project;
        var kuaizhao=Stm32OfficialProjectStore.Clone(laiyuan);
        var zhiqianZhi=Stm32OfficialProjectStore.Fingerprint(laiyuan);
        var locks=(laiyuan.PinEditLocks??[]).ToArray();
        using var quxiaoLingpaiYuan=new CancellationTokenSource();operation=quxiaoLingpaiYuan;
        string biaoqian=action.Kind==Stm32OfficialActionKind.ClockResolve?"解析时钟":
            action.Name.Length>0?action.Name:action.Target;
        string xiaoxi="";
        selectedClock=action.Target;
        SetBusy(true,true);
        PauseClockEditors();
        ClockStatus($"正在本地计算 {biaoqian} 及关联时钟，请等待；当前仍显示上一次计算结果。");
        try
        {
            Action<string> jindu=line=>szzt(Trim(line));
            var jieguo=await ybyxszbg(kuaizhao,action,jindu,quxiaoLingpaiYuan.Token);
            quxiaoLingpaiYuan.Token.ThrowIfCancellationRequested();
            if(!ClockSourceUnchanged(laiyuan,zhiqianZhi,locks))
                xiaoxi="工程已变化，未应用先前的时钟结果。";
            else if(!cnszjg(laiyuan,jieguo,out var cuowu))
                xiaoxi="时钟配置未更改："+cuowu;
            else
                xiaoxi=$"{biaoqian} 已通过本地校验，关联时钟全部重新绑定。";
        }
        catch(OperationCanceledException){xiaoxi="已取消时钟计算，工程未更改。";}
        catch(Exception yichang){lastErrors=[yichang.Message];lastLog=yichang.ToString();xiaoxi="时钟计算失败，工程未更改："+yichang.Message;}
        finally
        {
            operation=null;SetBusy(false);
            _shizhongTishiGongcheng=project;_shizhongTishi=xiaoxi;_clockRestoreFocusId=focusId;
            RefreshWorkspace();
            ClockStatus(xiaoxi);
        }
    }
}
