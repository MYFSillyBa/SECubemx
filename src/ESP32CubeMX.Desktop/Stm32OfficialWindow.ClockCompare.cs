using Avalonia.Controls;
using Avalonia.Platform.Storage;
using ESP32CubeMX.Core;

namespace ESP32CubeMX.Desktop;

internal sealed partial class Stm32OfficialWindow
{
    private Stm32ClockCompareWindow.Kuaizhao? shizhongFanganA;
    private bool kyszdB()=>IsVerified&&project is not null&&device is not null&&
        project.TrustZoneMode is null&&string.IsNullOrWhiteSpace(project.ContextProjectName)&&
        Stm32OfficialTrustZone.AvailableContexts(device).Count==0&&
        !Stm32LpbamClockSnapshot.Read(project.VerifiedIoc,device.Entry.ReferenceName).IsMultiConfiguration;

    private async Task ybxsSzdB()
    {
        if(busy||!kyszdB()||project is null||device is null)return;
        var laiyuan=project;
        var fanganB=Stm32ClockCompareWindow.Qy(database,device,project,project.VerifiedIoc,"当前已应用 · "+project.Name);
        var chuangkou=new Stm32ClockCompareWindow(fanganB,shizhongFanganA,lujing=>
        {
            var (gongcheng,shifouStmx)=Stm32ProjectRouting.LoadOfficial(lujing,database);
            if(!string.Equals(gongcheng.DeviceId,device.Entry.Id,StringComparison.OrdinalIgnoreCase)||
               !string.Equals(gongcheng.ReferenceName,device.Entry.ReferenceName,StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("只能比较相同具体型号与封装的工程。");
            if(shifouStmx&&(gongcheng.ValidationSource!="Native"||string.IsNullOrEmpty(gongcheng.VerifiedIoc)||
                gongcheng.Actions.Count!=0||gongcheng.VerifiedFingerprint!=Stm32OfficialProjectStore.Fingerprint(gongcheng)))
                throw new InvalidDataException("该 SECubemx 工程尚有未校验更改或为只读工程，无法作为已应用方案。");
            var ioc=shifouStmx?gongcheng.VerifiedIoc:gongcheng.InitialIoc;
            return Stm32ClockCompareWindow.Qy(database,device,gongcheng,ioc,"文件 · "+System.IO.Path.GetFileName(lujing));
        },guanliCaogao is not null);
        var jieguo=await chuangkou.ShowDialog<Stm32ClockCompareWindow.Kuaizhao?>(this);
        if(jieguo is not null&&ReferenceEquals(laiyuan,project))shizhongFanganA=jieguo;
    }
}
