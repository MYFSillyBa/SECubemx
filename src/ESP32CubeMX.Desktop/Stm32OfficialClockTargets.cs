
using ESP32CubeMX.Core;

namespace ESP32CubeMX.Desktop;

internal sealed partial class Stm32OfficialWindow
{
    private async Task ybjxszmb(Stm32OfficialClockGraph graph,IReadOnlyList<Stm32OfficialParameter> parameters,
        Stm32OfficialClockNode output,string parameter,double hz,string? focusId)
    {
        if(project is null||device is null||busy||HoldForTrustZoneChoice()||!double.IsFinite(hz)||hz<=0||hz>1e12)return;
        var laiyuan=project;var d=device;var zhiqianZhi=Stm32OfficialProjectStore.Fingerprint(laiyuan);var locks=laiyuan.PinEditLocks.ToArray();
        using var cancel=new CancellationTokenSource();operation=cancel;SetBusy(true,true);PauseClockEditors();
        string xiaoxi="";
        try
        {
            ClockStatus($"本地计算 {output.Id} 的目标频率 {hz/1e6:0.######} MHz…");
            var kuaizhao=Stm32OfficialProjectStore.Clone(laiyuan);
            var biangeng=await Task.Run(()=>engine.ResolveClockTarget(kuaizhao,output.Id,parameter,(decimal)hz,cancel.Token),cancel.Token);
            cancel.Token.ThrowIfCancellationRequested();
            if(!biangeng.Succeeded){xiaoxi="时钟配置未更改："+string.Join("；",biangeng.Errors);return;}
            if(biangeng.Project?.VerifiedIoc==laiyuan.VerifiedIoc){xiaoxi="当前设置已达到此频率。";return;}
            if(!ClockSourceUnchanged(laiyuan,zhiqianZhi,locks)){xiaoxi="工程已变化，旧结果未应用。";return;}
            xiaoxi=cnszjg(laiyuan,biangeng,out var cuowu)
                ?$"本地已求得精确目标 {hz/1e6:0.######} MHz；时钟源、分频和关联输出已重新绑定。":cuowu;
        }
        catch(OperationCanceledException){xiaoxi="已取消计算，配置未改变。";}
        catch(Exception yichang){lastErrors=[yichang.Message];xiaoxi=yichang.Message;}
        finally{operation=null;SetBusy(false);_clockRestoreFocusId=focusId;_shizhongTishiGongcheng=project;_shizhongTishi=xiaoxi;RefreshWorkspace();ClockStatus(xiaoxi);}
    }
}
