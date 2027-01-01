using System.Reflection;
using Avalonia.Controls;
using ESP32CubeMX.Core;

namespace ESP32CubeMX.UiSmoke;

internal static partial class Program
{
    private const BindingFlags TzFlags=BindingFlags.Instance|BindingFlags.NonPublic;
    private static Stm32OfficialProject TzProject(Window w)=>(Stm32OfficialProject)w.GetType().GetField("project",TzFlags)!.GetValue(w)!;
    private static bool TzReadOnly(Window w)=>TzProject(w).ValidationSource=="NativeReadOnly"
        && w.GetType().GetProperty("IsVerified",TzFlags)!.GetValue(w) is false
        && Button(w,"时钟配置") is {IsEffectivelyEnabled:true};
    private static Window OpenContextWindow(Stm32OfficialDatabase db,string path)
    {
        var wt=typeof(ESP32CubeMX.Desktop.App).Assembly.GetType("ESP32CubeMX.Desktop.Stm32OfficialWindow",true)!;
        var w=(Window)Activator.CreateInstance(wt,db,path)!;currentWindow=w;w.Width=1400;w.Height=800;w.Show();return w;
    }
    private static void VerifyContextProtection(Stm32OfficialDatabase db,Window w,string path,string output,string context,byte[] original)
    {
        // Never claim validation or generation for contexts where the native editor has no
        // complete rule model. Check actual UI save/format flow and persisted identity.
        Wait(()=>TzReadOnly(w),context+" initial read-only state",TimeSpan.FromSeconds(30));
        var ro=TzProject(w);
        Check(Stm32OfficialTrustZone.ReadContext(ro.VerifiedIoc)==context,context+": readback keeps explicitly selected context");
        Check(Fields(w).OfType<TextBlock>().Any(t=>t.Text?.Contains("保留只读")==true),context+": UI reports read-only, not validated");
        ClickButton(w,"导出 IOC");
        Wait(()=>w.OwnedWindows.Any(x=>x.Title=="无法导出"),context+" blocks IOC export");
        ClickButton(w.OwnedWindows.Single(x=>x.Title=="无法导出"),"确定");
        ClickButton(w,"保存");Wait(()=>w.OwnedWindows.Any(x=>Find(x,"Stm32SavePath")!=null),context+" Save As dialog");
        var fmt=w.OwnedWindows.Single(x=>Find(x,"Stm32SavePath")!=null);
        Check(Find(fmt,"Stm32SaveIoc") is RadioButton {IsEnabled:false},context+": IOC save format explicitly disabled");
        var copy=Path.Combine(output,Path.GetFileNameWithoutExtension(path)+"-copy.stmx");
        ((TextBox)Find(fmt,"Stm32SavePath")!).Text=copy;Pump();Click(fmt,Find(fmt,"Stm32SaveSubmit")!);
        Wait(()=>File.Exists(copy),context+" saves preview copy");
        var saved=Stm32OfficialProjectStore.Load(copy);
        Check(File.ReadAllBytes(path).SequenceEqual(original),context+": original bytes unchanged");
        Check(saved.ValidationSource=="NativeReadOnly"&&Stm32OfficialTrustZone.ReadContext(saved.VerifiedIoc)==context
          &&saved.TrustZoneMode==ro.TrustZoneMode&&saved.ContextProjectName==ro.ContextProjectName,context+": copy keeps explicit selected context and only read-only provenance");
        var engine=new Stm32NativeEngine(db);
        var failed=engine.Confirm(saved,[new(Stm32OfficialActionKind.ClearPinout)]);
        Check(!failed.Succeeded,context+": editing not authorized by read-only validation");
        var gen=Path.Combine(output,Path.GetFileNameWithoutExtension(path)+"-no-generated");
        var rejected=engine.GenerateAsync(saved,gen).GetAwaiter().GetResult();
        Check(!rejected.Succeeded&&!Directory.Exists(gen),context+": generation denied without creating files");
        w.Close();Pump();
        var reopened=OpenContextWindow(db,copy);
        Wait(()=>TzReadOnly(reopened)&&Fields(reopened).OfType<TextBlock>().Any(t=>t.Text?.Contains("保留只读")==true),context+" reopens copy in read-only state");
        Check(Find(reopened,"Stm32TrustZoneChoice")==null&&Find(reopened,"Stm32ProjectContextChoice")==null
          &&Stm32OfficialTrustZone.ReadContext(TzProject(reopened).VerifiedIoc)==context&&reopened.OwnedWindows.Count==0,context+": reopens exact context without prompting again");
        Check(reopened.GetType().GetField("dirty",TzFlags)!.GetValue(reopened) is false,context+": opening unchanged copy does not mark dirty");
        Check(File.ReadAllBytes(path).SequenceEqual(original),context+": original remains unchanged after reopening");
        reopened.Close();Pump();currentWindow=null;
    }
    private static void CheckTrustZoneWindows(Stm32OfficialDatabase db,string output)
    {
        foreach(var (family,mode) in new[]{("STM32L552",Stm32TrustZoneProjectMode.WithTrustZone),("STM32U535",Stm32TrustZoneProjectMode.WithoutTrustZone)})
        {
            var entry=db.Entries.First(e=>e.ReferenceName.StartsWith(family,StringComparison.Ordinal)&&Stm32OfficialTrustZone.RequiresChoice(db.LoadDevice(e)));
            var p=Stm32OfficialProjectStore.Create(entry);p.Name="SecurityChoiceUi_"+entry.ReferenceName;
            var path=Path.Combine(output,entry.ReferenceName+"-security.stmx");
            Stm32OfficialProjectStore.Save(p,path);
            byte[] original=File.ReadAllBytes(path);
            var w=OpenContextWindow(db,path);
            Wait(()=>Find(w,"Stm32TrustZoneChoice")!=null,entry.ReferenceName+" displays the choice inline");
            Check(w.OwnedWindows.Count==0 && Stm32OfficialProjectStore.Load(path).TrustZoneMode==null,entry.ReferenceName+": neither a default TrustZone mode nor extra dialog is forced");
            ClickButton(w,"校验");
            Check(Find(w,"Stm32TrustZoneChoice")!=null&&w.OwnedWindows.Count==0,entry.ReferenceName+": validation without a choice stays in workspace");
            Shot(w,Path.Combine(output,entry.ReferenceName+"-security-choice.png"));
            Click(w,Find(w,mode==Stm32TrustZoneProjectMode.WithTrustZone?"Stm32TrustZoneWith":"Stm32TrustZoneWithout")!);
            VerifyContextProtection(db,w,path,output,Stm32OfficialTrustZone.ContextFor(mode),original);
        }
    }
    private static void CheckNonBinaryContext(Stm32OfficialDatabase db,string output)
    {
        var entry=db.Entries.First(e=>e.ReferenceName=="STM32N657Z0HxQ");var device=db.LoadDevice(entry);
        var p=Stm32OfficialProjectStore.Create(entry);p.Name="ContextUi_N6";
        Check(Stm32OfficialTrustZone.AvailableContexts(device).Contains("FullSecure")&&!Stm32OfficialTrustZone.RequiresChoice(device),"N6 exposes two distinct secure configurations, not an enable/disable switch");
        var path=Path.Combine(output,entry.ReferenceName+"-context.stmx");
        Stm32OfficialProjectStore.Save(p,path);byte[] original=File.ReadAllBytes(path);
        var w=OpenContextWindow(db,path);
        Wait(()=>Find(w,"Stm32ProjectContextChoice")!=null,"N6 inline context selection");
        Check(Find(w,"Stm32TrustZoneWithout")==null&&Find(w,"Stm32ProjectContext-SecureNSecure")!=null,"N6 presents actual ST contexts without a fake disable option");
        Shot(w,Path.Combine(output,entry.ReferenceName+"-context-choice.png"));
        Click(w,Find(w,"Stm32ProjectContext-FullSecure")!);
        VerifyContextProtection(db,w,path,output,"FullSecure",original);
    }
}
