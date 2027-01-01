using System.Diagnostics;
using System.Reflection;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.VisualTree;
using ESP32CubeMX.Core;
namespace ESP32CubeMX.UiSmoke;
internal static partial class Program
{
    // Uses the production target/input handlers with the real static device metadata; no Java,
    // simulated click handlers or injected engine result. Window picker isn't opened.
    private static void CheckNativeClockUi(Stm32OfficialDatabase db,string output)
    {
        var e=db.Entries.First(x=>x.ReferenceName=="STM32H723VGTx");var d=db.LoadDevice(e);
        var p=Stm32OfficialProjectStore.Create(e);p.InitialIoc=p.VerifiedIoc=Stm32NativeClock.ApplyDefaults(db,d,"Mcu.UserName="+e.ReferenceName+"\nPA0.Signal=GPIO_Output\n");p.ValidationSource="Native";p.VerifiedFingerprint=Stm32OfficialProjectStore.Fingerprint(p);
        var t=typeof(ESP32CubeMX.Desktop.App).Assembly.GetType("ESP32CubeMX.Desktop.Stm32OfficialWindow",true)!;
        var owner=(Window)Activator.CreateInstance(t,db,null)!;var shell=owner.Content;owner.Content=null;
        var w=new Window{Width=1600,Height=900,Content=shell};const BindingFlags f=BindingFlags.Instance|BindingFlags.NonPublic;
        void Field(string name,object value)=>t.GetField(name,f)!.SetValue(owner,value);
        Field("project",p);Field("device",d);Field("activePage","clock");t.GetMethod("RefreshWorkspace",f)!.Invoke(owner,null);
        w.Show();currentWindow=w;Pump();
        Stm32OfficialProject Current()=>(Stm32OfficialProject)t.GetField("project",f)!.GetValue(owner)!;
        TextBox Box(string id)=>(TextBox)Find(w,"stm32-clock-"+id)!;
        void Submit(string node,string v){var box=Box(node);Click(w,box);w.KeyPressQwerty(PhysicalKey.A,RawInputModifiers.Control);w.KeyReleaseQwerty(PhysicalKey.A,RawInputModifiers.Control);w.KeyTextInput(v);w.KeyPressQwerty(PhysicalKey.Enter,RawInputModifiers.None);w.KeyReleaseQwerty(PhysicalKey.Enter,RawInputModifiers.None);Pump();}
        try{
            Check(Box("QSPIoutput").Text=="64"&&Box("QSPIoutput").IsReadOnly,"historically confirmed OSPI default is correctly computed (read-only output)");
            Check(Box("D1CPREOutput").Text=="64"&&!Box("D1CPREOutput").IsReadOnly,"H723 actual middle 550MHz rectangle is editable and initially 64 MHz");
            var sw=Stopwatch.StartNew();Submit("D1CPREOutput","400");
            Wait(()=>Box("D1CPREOutput").Text=="400"&&Box("AHBOutput").Text=="200","E2E 400 MHz intermediate inverse solve incl layout");
            Console.WriteLine($"H723 actual headless Enter-to-render {sw.ElapsedMilliseconds} ms (includes pointer/scroll/keyboard harness).");
            Check(Box("CpuClockOutput").Text=="400"&&Box("APB1Output").Text=="100","actual CPU/HCLK/APB clocks rebound");
            var before=Stm32OfficialProjectStore.Fingerprint(Current());Submit("D1CPREOutput","551");
            Check(before==Stm32OfficialProjectStore.Fingerprint(Current())&&Box("D1CPREOutput").Text=="400","unreachable target rejected atomically");
            var i=Current().VerifiedIoc;Check(Stm32ClockReadback.Raw(Stm32ClockReadback.Fields(i),"SYSCLKSource")=="RCC_SYSCLKSOURCE_PLLCLK"&&i.Contains("PA0.Signal=GPIO_Output"),"actual mux configured and nonclock GPIO preserved");
            int n=int.Parse(Box("DIVN1").Text!);string next=(n-2).ToString();sw.Restart();Submit("DIVN1",next);
            Wait(()=>Box("DIVN1").Text==next&&Box("CpuClockOutput").Text!="400","forward edit rebinds CPU and downstream");
            Console.WriteLine($"H723 actual PLL change-to-render {sw.ElapsedMilliseconds}ms (includes harness).");
            var saved=Path.Combine(output,"native-clock-test.stmx");Stm32OfficialProjectStore.Save(Current(),saved);var reopen=Stm32OfficialProjectStore.Load(saved);
            Check(reopen.ValidationSource=="Native"&&reopen.VerifiedFingerprint==Stm32OfficialProjectStore.Fingerprint(reopen),"saved/reopened native snapshot retains provenance and consistency");
        }finally{w.Close();Pump();}
        if(Environment.GetEnvironmentVariable("SECUBEMX_CLOCK_COMPARE_FIXTURES") is string fixtures) CheckClockComparison(db,output,fixtures);
    }

    private static void CheckClockComparison(Stm32OfficialDatabase db,string output,string fixtures)
    {
        var type=typeof(ESP32CubeMX.Desktop.App).Assembly.GetType("ESP32CubeMX.Desktop.Stm32OfficialWindow",true)!;
        const BindingFlags f=BindingFlags.Instance|BindingFlags.NonPublic;
        string first=Path.Combine(fixtures,"F103Nondefault","official-readback.ioc");
        string cross=Path.Combine(fixtures,"STM32F407VGTx","STM32F407VGTx.ioc");
        byte[] firstBytes=File.ReadAllBytes(first),crossBytes=File.ReadAllBytes(cross);
        Environment.SetEnvironmentVariable("SECUBEMX_RECENT_PROJECTS_FILE",Path.Combine(output,"comparison-recent.json"));
        var source=Stm32OfficialProjectStore.Create(db.Entries.First(x=>x.ReferenceName=="STM32F103C8Tx"));
        var accepted=new Stm32NativeEngine(db).Confirm(source);
        Check(accepted.Succeeded,"fresh normal F103 native model");
        string active=Path.Combine(output,"native-active.stmx");Stm32OfficialProjectStore.Save(accepted.Project!,active);
        byte[] activeBytes=File.ReadAllBytes(active);
        var w=(Window)Activator.CreateInstance(type,db,active)!;w.Width=1450;w.Height=900;currentWindow=w;w.Show();
        Wait(()=>type.GetProperty("IsVerified",f)!.GetValue(w)is true,"fresh F103 fixture verified");
        Stm32OfficialProject Model()=>(Stm32OfficialProject)type.GetField("project",f)!.GetValue(w)!;
        Window Launch(){Click(w,Find(w,"Stm32ClockCompare")!);Wait(()=>w.OwnedWindows.Any(x=>Find(x,"Stm32ClockCompareIdentity")!=null),"A/B dialog");return w.OwnedWindows.Single(x=>Find(x,"Stm32ClockCompareIdentity")!=null);}
        TextBlock Identity(Window d)=>(TextBlock)Find(d,"Stm32ClockCompareIdentity")!;
        string Fingerprint()=>Stm32OfficialProjectStore.Fingerprint(Model());
        try
        {
            ClickButton(w,"时钟配置");
            var before=Fingerprint();var d=Launch();
            Check(Identity(d).Text!.Contains("尚未捕获"),"no invented baseline");
            ClickButton(d,"以当前 B 捕获 A");ClickButton(d,"取消");Pump();
            d=Launch();Check(Identity(d).Text!.Contains("尚未捕获")&&Fingerprint()==before,"cancelled capture discarded, no project mutation");
            ClickButton(d,"以当前 B 捕获 A");ClickButton(d,"保留 A 并关闭");Pump();
            var box=(TextBox)Find(w,"stm32-clock-AHBOutput")!;
            Check(box.Text=="8","native F103 HCLK 8 MHz in actual diagram");
            Click(w,box);w.KeyPressQwerty(PhysicalKey.A,RawInputModifiers.Control);w.KeyReleaseQwerty(PhysicalKey.A,RawInputModifiers.Control);
            w.KeyTextInput("4");w.KeyPressQwerty(PhysicalKey.Enter,RawInputModifiers.None);w.KeyReleaseQwerty(PhysicalKey.Enter,RawInputModifiers.None);Pump();
            Wait(()=>Find(w,"stm32-clock-AHBOutput") is TextBox {Text:"4"},"real F103 inverse frequency edit");
            var after=Fingerprint();
            ClickButton(w,"工程管理");((TextBox)Find(w,"Stm32ManagementName")!).Text="PendingNameDoNotApply";Pump();
            ClickButton(w,"时钟配置");d=Launch();
            Check(((TextBlock)Find(d,"Stm32ClockCompareNote")!).Text!.Contains("另有未应用工程管理草稿")&&Fingerprint()==after,
                "pending project-management draft explicitly excluded from readonly comparison");
            string joined=string.Join("\n",d.GetVisualDescendants().OfType<TextBlock>().Select(x=>x.Text));
            Check(joined.Contains("8000000 Hz")&&joined.Contains("4000000 Hz")&&joined.Contains("-4000000 Hz")&&after!=before,
                "A/B exact 8-to-4 MHz frequency difference from actual engine");
            string history=Path.Combine(output,"comparison-recent.json");byte[] historyBefore=File.ReadAllBytes(history);
            ((TextBox)Find(d,"Stm32ClockComparePath")!).Text=active;ClickButton(d,"读取为 A");
            Check(Identity(d).Text!.Contains("native-active.stmx"),"saved verified same-model STMX accepted as detached baseline");
            string id=Identity(d).Text!;
            ((TextBox)Find(d,"Stm32ClockComparePath")!).Text=cross;ClickButton(d,"读取为 A");
            Check(Identity(d).Text==id&&((TextBlock)Find(d,"Stm32ClockCompareStatus")!).Text!.Contains("未更改 A"),"different chip cannot replace saved A");
            ((TextBox)Find(d,"Stm32ClockComparePath")!).Text=first;ClickButton(d,"读取为 A");
            Check(Identity(d).Text!.Contains("official-readback.ioc"),"same-chip original IOC loaded as detached A");
            joined=string.Join("\n",d.GetVisualDescendants().OfType<TextBlock>().Select(x=>x.Text));
            Check(joined.Contains("-44000000 Hz")&&joined.Contains("RCC."),"same original file frequency and raw configuration differences visible");
            string unproven=Path.Combine(output,"unknown-rcc.ioc");
            File.WriteAllText(unproven,File.ReadAllText(first)+"\nRCC.UNKNOWN_PROVENANCEFreq_Value=7777777\n");
            ((TextBox)Find(d,"Stm32ClockComparePath")!).Text=unproven;ClickButton(d,"读取为 A");
            joined=string.Join("\n",d.GetVisualDescendants().OfType<TextBlock>().Select(x=>x.Text));
            Check(joined.Contains("UNKNOWN_PROVENANCEFreq_Value")&&joined.Contains("仅原始记录")&&!joined.Contains("7777777 Hz"),"uncomputed historical number never presented as proven Hz");
            ClickButton(d,"取消");Pump();
            Check(File.ReadAllBytes(history).SequenceEqual(historyBefore),"reference comparison never records opened project history");
            ClickButton(w,"工程管理");
            Check(((TextBox)Find(w,"Stm32ManagementName")!).Text=="PendingNameDoNotApply","pending management draft remains available after comparison");
            ClickButton(w,"撤回草稿");
            Check(Fingerprint()==after&&File.ReadAllBytes(active).SequenceEqual(activeBytes)&&File.ReadAllBytes(first).SequenceEqual(firstBytes)&&File.ReadAllBytes(cross).SequenceEqual(crossBytes),
                "readonly plan comparisons never alter active project or input files");
        }
        finally{type.GetField("dirty",f)!.SetValue(w,false);w.Close();Pump();currentWindow=null;}
    }
}
