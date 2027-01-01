using System.Diagnostics;
using System.Text.Json;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using ESP32CubeMX.Core;
using ESP32CubeMX.Desktop;

internal static class Program
{
    private static int checks;
    private static void Check(bool ok,string name)
    {
        if(!ok)throw new Exception("FAIL: "+name);
        checks++;Console.WriteLine("PASS: "+name);
    }
    private static string State(ProjectConfig p)=>JsonSerializer.Serialize(p);
    private static ProjectConfig Clone(ProjectConfig p)=>JsonSerializer.Deserialize<ProjectConfig>(State(p))!;
    private static ProjectConfig New(string target,string sdk)
    {
        var chip=ChipCatalog.Get(target);
        var package=PackageCatalog.ForTarget(target).First(p=>p.HasVerifiedPinout&&
            (target!="esp32"||new[]{2,14,15,27,34}.All(g=>p.Pins.Any(x=>x.IsExposedGpio&&x.Gpio==g))));
        return new(){Name="pin_planning",Target=target,PackageId=package.Id,FlashSizeMb=package.IntegratedFlashMb>0?package.IntegratedFlashMb:4,
            CpuFrequencyMHz=chip.CpuFrequenciesMHz.Max(),SdkPath=sdk};
    }
    private static PeripheralConfig Uart(ProjectConfig p)=>new(){Kind="UART",Instance=PeripheralCatalog.Names(p.Target,"UART")[1]};
    private static ProjectConfig SdCase(string sdk,int tx,int rx)
    {
        var p=New("esp32",sdk);
        var uart=Uart(p);p.Peripherals.Add(uart);
        p.Pins.Add(new(){Pin=tx,Function=uart.Instance+"_TX",Label="preserve_tx",PullUp=true,InitialHigh=true,DriveStrength=2,InterruptMode="Rising",Hold=true});
        p.Pins.Add(new(){Pin=rx,Function=uart.Instance+"_RX",Label="preserve_rx"});
        string sd=PeripheralCatalog.Names("esp32","SDMMC").First();
        p.Peripherals.Add(new(){Kind="SDMMC",Instance=sd});
        return p;
    }
    private static void BlockOutside(ProjectConfig p,HashSet<int> allowed)
    {
        var used=ConfigValidator.EffectivePeripherals(p).SelectMany(PeripheralCatalog.RequiredSignals).Distinct();
        var block=used.SelectMany(s=>PinAllocator.Candidates(p,s)).Distinct().Where(g=>!allowed.Contains(g)).ToArray();
        foreach(int pin in block)
        {
            string? generic=new[]{"GPIO_Input","GPIO_Output"}.FirstOrDefault(f=>PinAllocator.Candidates(p,f).Contains(pin));
            if(generic is null)throw new InvalidOperationException($"No generic blocking fixture on GPIO{pin}");
            p.Pins.Add(new(){Pin=pin,Function=generic,Label="existing_gpio",Locked=pin%2==0});
        }
    }
    private static PinReassignmentPlan Plan(ProjectConfig p)
    {
        if(!PinAllocator.TryPlanReassignment(p,out var plan,out string error))throw new Exception(error);
        return plan;
    }
    // Independent exhaustive optimum over the actual chip/package candidate relation,
    // used only on tiny constrained tests. No reliance on the production solver.
    private static int? Oracle(ProjectConfig p)
    {
        var fixedPins=p.Pins.Where(x=>x.Locked||x.Function.StartsWith("GPIO_")).ToArray();
        var occupied=fixedPins.Select(x=>x.Pin).ToHashSet();
        var old=p.Pins.Except(fixedPins).ToDictionary(x=>x.Function);
        var fixedSignals=fixedPins.Select(x=>x.Function).ToHashSet();
        var signals=old.Keys.Concat(ConfigValidator.EffectivePeripherals(p).SelectMany(PeripheralCatalog.RequiredSignals)).Distinct().Where(s=>!fixedSignals.Contains(s)).ToArray();
        var graph=signals.ToDictionary(s=>s,s=>PinAllocator.Candidates(p,s).Where(g=>!occupied.Contains(g)&&
            (!old.TryGetValue(s,out var a)||!(a.PullUp||a.PullDown)||ChipCatalog.Get(p.Target).Pins.Any(x=>x.Number==g&&x.HasPull))).ToArray());
        signals=signals.OrderBy(s=>graph[s].Length).ToArray();
        int best=int.MaxValue;
        void Search(int depth,int moved)
        {
            if(moved>=best)return;
            if(depth==signals.Length){best=moved;return;}
            string signal=signals[depth];
            foreach(int gpio in graph[signal])
            {
                if(!occupied.Add(gpio))continue;
                Search(depth+1,moved+(old.TryGetValue(signal,out var pin)&&pin.Pin!=gpio?1:0));
                occupied.Remove(gpio);
            }
        }
        Search(0,0);
        return best==int.MaxValue?null:best;
    }
    private static void Core(string sdk)
    {
        var s3=New("esp32s3",sdk);var uart=Uart(s3);s3.Peripherals.Add(uart);
        string txSignal=uart.Instance+"_TX",rxSignal=uart.Instance+"_RX";
        int tx=PinAllocator.Candidates(s3,txSignal).Last();
        int rx=PinAllocator.Candidates(s3,rxSignal).Last(p=>p!=tx);
        int fixedGpio=PinAllocator.Candidates(s3,"GPIO_Input").First(g=>g!=tx&&g!=rx);
        s3.Pins.AddRange([new(){Pin=tx,Function=txSignal,Label="nonpreferred"},new(){Pin=rx,Function=rxSignal},
            new(){Pin=fixedGpio,Function="GPIO_Input",Label="fixed"}]);
        string original=State(s3);var list=s3.Pins;
        // Reproduce v1.6.6's old strategy using its unchanged TryAssign: discard
        // every movable placement, then reallocate them without preservation costs.
        var legacy=Clone(s3);
        var oldMovable=legacy.Pins.Where(p=>!p.Locked&&!p.Function.StartsWith("GPIO_")).ToArray();
        var legacyRequested=oldMovable.Select(p=>p.Function)
            .Concat(ConfigValidator.EffectivePeripherals(legacy).SelectMany(PeripheralCatalog.RequiredSignals)).Distinct().ToArray();
        legacy.Pins.RemoveAll(p=>oldMovable.Contains(p));
        Check(PinAllocator.TryAssign(legacy,legacyRequested,out _),"previous discard-and-rematch strategy reproduced on actual legal wiring");
        int legacyMoved=oldMovable.Count(p=>legacy.Pins.Single(x=>x.Function==p.Function).Pin!=p.Pin);
        Check(legacyMoved>0,$"previous strategy needlessly moved {legacyMoved} legal UART signals");
        var zero=Plan(s3);
        Check(zero.MovedCount==0&&zero.AddedCount==0&&zero.PreservedCount==3&&zero.FixedCount==1,"fully feasible nonpreferred wiring has zero moves");
        Check(State(s3)==original,"planning no-op never mutates source");
        Check(PinAllocator.TryApplyReassignment(s3,zero,out _)&&ReferenceEquals(list,s3.Pins),"no-op apply preserves actual list identity");
        s3.Peripherals.Add(new(){Kind="LEDC",Instance=PeripheralCatalog.Names(s3.Target,"LEDC").First()});
        var added=Plan(s3);
        Check(added.MovedCount==0&&added.AddedCount==1,"new PWM signal can be allocated without moving old UART");
        Check(added.Changes.All(c=>c.FromGpio is null&&c.ToPad.HasValue),"new signal preview exposes unassigned source and physical pad");

        var one=SdCase(sdk,14,27);
        Check(PinAllocator.Candidates(one,"UART1_TX").Contains(14),"real ESP32 UART1 can occupy SDMMC clock pin");
        var fixedPin=PinAllocator.Candidates(one,"GPIO_Input").First(g=>g is not (14 or 15 or 2 or 27));
        one.Pins.Add(new(){Function="GPIO_Input",Pin=fixedPin,Locked=true,Label="fixed_gpio"});
        var before=State(one);var retained=one.Pins.Last();
        var plan=Plan(one);
        Check(plan.MovedCount==1&&plan.AddedCount==3&&Oracle(one)==1,"fixed SDMMC clock forces exactly one UART relocation");
        Check(State(one)==before&&plan.Changes.Single(c=>c.FromGpio.HasValue).FromGpio==14,"nonmutating plan identifies actual old GPIO");
        Check(plan.Changes.All(c=>c.ToPad.HasValue)&&plan.Changes.Single(c=>c.FromGpio.HasValue).FromPad.HasValue,"difference list has package pad mapping");
        var stale=Clone(one);stale.Pins[0].Label="later edit";string staleBefore=State(stale);
        Check(!PinAllocator.TryApplyReassignment(stale,plan,out _)&&State(stale)==staleBefore,"stale preview cannot overwrite newer edits");
        Check(PinAllocator.TryApplyReassignment(one,plan,out _),"confirmed feasible plan applies");
        Check(ReferenceEquals(one.Pins.Last(p=>p.Function=="GPIO_Input"),retained)&&retained.Pin==fixedPin,"locked GPIO and its object remain unchanged");
        var moved=one.Pins.Single(p=>p.Function=="UART1_TX");
        Check(moved.Pin!=14&&moved.Label=="preserve_tx"&&moved.PullUp&&moved.InitialHigh&&moved.DriveStrength==2&&moved.InterruptMode=="Rising"&&moved.Hold,
            "signal retains label and all electrical configuration across relocation");
        Check(one.Pins.Single(p=>p.Function=="UART1_RX").Pin==27&&one.Pins.Select(p=>p.Pin).Distinct().Count()==one.Pins.Count,"unnecessary RX movement avoided, no duplicate physical pins");

        var chain=SdCase(sdk,14,27);
        BlockOutside(chain,new(){14,15,2,27,34});
        int? optimum=Oracle(chain);
        var chainPlan=Plan(chain);
        Check(optimum==2&&chainPlan.MovedCount==2&&chainPlan.Changes.Single(c=>c.Signal=="UART1_TX").ToGpio==27&&
            chainPlan.Changes.Single(c=>c.Signal=="UART1_RX").ToGpio==34,"global augmenting chain displaces two signals only when unavoidable");
        Check(PinAllocator.TryReassign(chain,out _)&&chain.Pins.Single(p=>p.Function=="UART1_RX").Pin==34,"legacy TryReassign delegates to exact plan");
        var locked=SdCase(sdk,14,27);locked.Pins[0].Locked=true;string lockedOriginal=State(locked);
        Check(!PinAllocator.TryPlanReassignment(locked,out _,out _)&&State(locked)==lockedOriginal,"locked conflicting SDMMC clock refused atomically");
        Check(!PinAllocator.TryReassign(locked,out _)&&State(locked)==lockedOriginal,"legacy failure preserves original project");
        var dup=SdCase(sdk,14,27);dup.Pins.Add(new(){Pin=14,Function="GPIO_Input"});string duplicate=State(dup);
        Check(!PinAllocator.TryPlanReassignment(dup,out _,out _)&&!PinAllocator.TryAssign(dup,["I2C0_SDA"],out _)&&State(dup)==duplicate,"duplicate physical pin rejected in both allocation paths");
        dup=SdCase(sdk,14,27);dup.Pins.Add(new(){Pin=25,Function="UART1_TX"});duplicate=State(dup);
        Check(!PinAllocator.TryReassign(dup,out _)&&State(dup)==duplicate,"duplicate non-GPIO signal rejected atomically");

        var octal=New("esp32s3",sdk);
        octal.PackageId="esp32s3-qfn56";octal.OctalMemory=false;
        var ou=Uart(octal);octal.Peripherals.Add(ou);
        octal.Pins.Add(new(){Pin=35,Function=ou.Instance+"_TX"});octal.Pins.Add(new(){Pin=4,Function=ou.Instance+"_RX"});
        octal.OctalMemory=true;
        var memory=Plan(octal);
        Check(memory.MovedCount>=1&&memory.Changes.All(c=>c.ToGpio is <33 or >37),"newly reserved octal-memory pins never selected");
        Check(PinAllocator.TryApplyReassignment(octal,memory,out _)&&octal.Pins.All(p=>!ConfigValidator.IsMemoryReserved(octal,p.Pin)),"confirmed map obeys actual reserved-memory constraints");

        var random=new Random(20270101);
        int feasible=0,blocked=0;
        for(int i=0;i<45;i++)
        {
            var sample=SdCase(sdk,14,27);
            var choices=PinAllocator.Candidates(sample,"UART1_RX").Where(g=>g is not (14 or 27 or 15 or 2)).OrderBy(_=>random.Next()).Take(i%4).ToArray();
            var available=new HashSet<int>(new[]{14,27,15,2}.Concat(choices));
            BlockOutside(sample,available);
            if(i%5==0)sample.Pins[0].Locked=true;
            var optimumSample=Oracle(sample);string bytes=State(sample);
            bool ok=PinAllocator.TryPlanReassignment(sample,out var candidate,out _);
            if(ok)feasible++;else blocked++;
            Check(ok==optimumSample.HasValue&&(!ok||candidate!.MovedCount==optimumSample)&&State(sample)==bytes,
                $"independent exhaustive optimum #{i}: "+(ok?candidate!.MovedCount.ToString():"infeasible"));
        }
        Check(feasible>0&&blocked>0,$"oracle exercised both feasible ({feasible}) and infeasible ({blocked}) cases");
    }

    private static void Pump(){Dispatcher.UIThread.RunJobs();AvaloniaHeadlessPlatform.ForceRenderTimerTick();Dispatcher.UIThread.RunJobs();}
    private static void Wait(Func<bool> condition)
    {
        var sw=Stopwatch.StartNew();
        while(!condition()&&sw.Elapsed.TotalSeconds<15){Pump();Thread.Sleep(10);}
        if(!condition())throw new TimeoutException("UI operation timed out");
        Pump();
    }
    private static IEnumerable<T> Visible<T>(Window w) where T:Control=>w.GetVisualDescendants().OfType<T>().Where(x=>x.IsEffectivelyVisible);
    private static Button Button(Window w,string label)=>Visible<Button>(w).Single(b=>b.Content as string==label);
    private static Button Named(Window w,string label)=>Visible<Button>(w).First(b=>b.Content as string==label||AutomationProperties.GetName(b)==label);
    private static Button ById(Window w,string id)=>Visible<Button>(w).Single(b=>AutomationProperties.GetAutomationId(b)==id);
    private static void Press(Window w,Control control)
    {
        control.BringIntoView();Pump();
        var pos=control.TranslatePoint(new Point(control.Bounds.Width/2,control.Bounds.Height/2),w)??throw new Exception("Detached control");
        w.MouseMove(pos);w.MouseDown(pos,MouseButton.Left);w.MouseUp(pos,MouseButton.Left);Pump();
    }
    private static Window Preview(MainWindow main)
    {
        Press(main,Button(main,"自动分配全部外设"));
        Wait(()=>main.OwnedWindows.Any(w=>w.IsVisible&&w.Title=="引脚自动分配预览"));
        return main.OwnedWindows.Single(w=>w.IsVisible&&w.Title=="引脚自动分配预览");
    }
    private static void Ui(string root,string sdk)
    {
        AppBuilder.Configure<App>().UseSkia().UseHeadless(new AvaloniaHeadlessPlatformOptions{UseHeadlessDrawing=false}).SetupWithoutStarting();
        var fixture=SdCase(sdk,14,27);
        string file=Path.Combine(root,"fixture.espmx");ProjectStore.Save(fixture,file);
        var w=new MainWindow{Width=1600,Height=900};w.Show();Pump();w.OpenProject(file);Pump();
        string original=State(fixture);
        void Save(){Press(w,Button(w,"保存"));Pump();}
        var dialog=Preview(w);
        var summary=Visible<TextBlock>(dialog).Single(t=>AutomationProperties.GetAutomationId(t)=="PinPlanningSummary");
        Check(summary.Text!.Contains("移动 1 个")&&summary.Text.Contains("新增 3 个"),"GUI preview displays exact move/add counts");
        var row=Visible<Grid>(dialog).Single(t=>AutomationProperties.GetAutomationId(t)=="PinChange_UART1_TX");
        Check(row.GetVisualDescendants().OfType<TextBlock>().Any(t=>t.Text!.Contains("GPIO14"))&&row.GetVisualDescendants().OfType<TextBlock>().Any(t=>t.Text!.Contains("封装脚")),"GUI preview displays before/after physical pin information");
        Press(dialog,ById(dialog,"PinPlanningCancel"));Wait(()=>!w.OwnedWindows.Any(d=>d.IsVisible));Save();
        Check(State(ProjectStore.Load(file))==original&&!Button(w,"撤销").IsEnabled,"cancel plan leaves disk and undo history unchanged");
        dialog=Preview(w);dialog.Close();Wait(()=>!w.OwnedWindows.Any(d=>d.IsVisible));Save();
        Check(State(ProjectStore.Load(file))==original,"closing preview via X also leaves project unchanged");
        dialog=Preview(w);Press(dialog,ById(dialog,"PinPlanningConfirm"));Wait(()=>!w.OwnedWindows.Any(d=>d.IsVisible));Save();
        var applied=ProjectStore.Load(file);
        Check(applied.Pins.Count==fixture.Pins.Count+3&&applied.Pins.Single(p=>p.Function=="UART1_TX").Pin!=14,"confirm applies exact plan");
        Check(Button(w,"撤销").IsEnabled,"confirmed plan produces undo step");
        dialog=Preview(w);
        Check(!ById(dialog,"PinPlanningConfirm").IsEnabled,"already optimal wiring shows no-change plan");
        Press(dialog,ById(dialog,"PinPlanningCancel"));Wait(()=>!w.OwnedWindows.Any(d=>d.IsVisible));
        Press(w,Button(w,"撤销"));Pump();Save();
        Check(State(ProjectStore.Load(file))==original&&!Button(w,"撤销").IsEnabled,"one undo restores complete original wiring and settings");
        Press(w,Named(w,"时钟配置"));
        var cpu=Visible<TextBox>(w).Single(t=>AutomationProperties.GetAutomationId(t)=="EspClockCpuMHz");
        Press(w,cpu);cpu.SelectAll();w.KeyTextInput("123 MHz");Pump();
        Press(w,Named(w,"引脚与配置"));Press(w,Button(w,"自动分配全部外设"));Pump();
        var shownDraft=Visible<TextBox>(w).Single(t=>AutomationProperties.GetAutomationId(t)=="EspClockCpuMHz");
        var feedback=Visible<TextBlock>(w).Single(t=>AutomationProperties.GetAutomationId(t)=="EspClockFeedback");
        Check(!w.OwnedWindows.Any(d=>d.IsVisible)&&shownDraft.Text=="123 MHz"&&feedback.Text!.Contains("未应用")&&
            State(ProjectStore.Load(file))==original,"pending unsaved clock draft refuses pin plan and remains visible unchanged");
        Press(w,ById(w,"EspClockRevert"));Pump();
        Press(w,Named(w,"引脚与配置"));
        dialog=Preview(w);Press(dialog,ById(dialog,"PinPlanningCancel"));Wait(()=>!w.OwnedWindows.Any(d=>d.IsVisible));
        Check(!Button(w,"撤销").IsEnabled,"discarded clock draft restores access to pin planning without undo history mutation");
        w.Close();
    }
    [STAThread]
    private static int Main(string[] args)
    {
        if(args.Length!=2||!File.Exists(Path.Combine(args[1],"tools","idf.py")))throw new ArgumentException("Provide isolated root and installed ESP-IDF.");
        string root=Path.Combine(Path.GetFullPath(args[0]),"plan-"+Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        Environment.SetEnvironmentVariable("SECUBEMX_RECENT_PROJECTS_FILE",Path.Combine(root,"history.json"));
        Core(args[1]);Ui(root,args[1]);
        Console.WriteLine($"{checks}/{checks} pin planning checks passed; {root}");
        return 0;
    }
}
