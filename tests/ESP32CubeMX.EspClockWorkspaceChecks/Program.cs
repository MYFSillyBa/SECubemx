using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Media.Imaging;
using System.Reflection;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using ESP32CubeMX.Core;
using ESP32CubeMX.Desktop;

internal static class Program
{
    static int count;
    static void Pump(){Dispatcher.UIThread.RunJobs();AvaloniaHeadlessPlatform.ForceRenderTimerTick();Dispatcher.UIThread.RunJobs();}
    static void WaitPreview(){using var stop=new CancellationTokenSource(650);Dispatcher.UIThread.MainLoop(stop.Token);Pump();}
    static void Check(bool condition,string label){if(!condition)throw new Exception(label);Console.WriteLine("PASS "+(++count)+": "+label);}
    static T Find<T>(Window w,string id) where T:Control=>w.GetVisualDescendants().OfType<T>().Single(x=>x.IsEffectivelyVisible&&AutomationProperties.GetAutomationId(x)==id);
    static void Click(Window w,Control c)
    {
        c.BringIntoView();Pump();
        var pos=c.TranslatePoint(new Point(c.Bounds.Width/2,c.Bounds.Height/2),w)??throw new InvalidOperationException("Control detached");
        w.MouseMove(pos);w.MouseDown(pos,MouseButton.Left);w.MouseUp(pos,MouseButton.Left);Pump();
    }
    static void Type(Window w,string id,string text){var box=Find<TextBox>(w,id);Click(w,box);box.SelectAll();w.KeyTextInput(text);Pump();}
    static Button Named(Window w,string title)=>w.GetVisualDescendants().OfType<Button>().First(x=>x.IsEffectivelyVisible&&(x.Content as string==title||AutomationProperties.GetName(x)==title));
    [STAThread] static int Main(string[] args)
    {
        try
        {
            if(args.Length>0&&args[0]=="--clock-comparison")return EspClockComparisonChecks.Run(args[1],args.Length>2?args[2]:"");
            if(args.Length>0&&args[0]=="--project-routing")return ProjectRoutingChecks.Run(args[1]);
            if(args.Length>0&&args[0]=="--workspace-dialogs")return WorkspaceDialogChecks.Run(args[1]);
            if(args.Length>0&&args[0]=="--update-dialog")return UpdateDialogChecks.Run(args[1]);
            if(args.Length>0&&args[0]=="--stm-visual")return StmClockVisual.Run(args[1],args.Length>2?args[2]:null);
            var dir=args.Length>0?args[0]:Path.Combine(Path.GetTempPath(),"espclock-tree-ui-"+Guid.NewGuid().ToString("N"));Directory.CreateDirectory(dir);
            AppBuilder.Configure<App>().UseSkia().UseHeadless(new AvaloniaHeadlessPlatformOptions{UseHeadlessDrawing=false}).SetupWithoutStarting();
            string path=Path.Combine(dir,"clock-workspace.espmx");
            var p=new ProjectConfig{Name="ClockLab",Target="esp32s3",CpuFrequencyMHz=240,PackageId=PackageCatalog.ForTarget("esp32s3")[0].Id,
                SdkPath=args.Length>1?args[1]:"",Power=new(){DynamicFrequency=true,MinimumMHz=160},
                Peripherals=[new(){Kind="GPTimer",Instance=PeripheralCatalog.Names("esp32s3","GPTimer").First(),ClockSource="GPTIMER_CLK_SRC_APB"}]};
            var timer=p.Peripherals[0].Instance;
            var audioId=PeripheralCatalog.Names("esp32s3","I2S").First();
            p.Peripherals.Add(new(){Kind="I2S",Instance=audioId,Parameters={{"SampleRate","48000"},{"Bits","16"}}});
            p.EnablePsram=true;
            ProjectStore.Save(p,path);
            var w=new MainWindow{Width=1440,Height=900};w.Show();Pump();w.OpenProject(path);Pump();Click(w,Named(w,"时钟配置"));
            var tree=Find<ScrollViewer>(w,"EspClockTreeViewport");
            string Details()=>Find<TextBlock>(w,"EspClockTreeDetails").Text??"";
            var picker=Find<ComboBox>(w,"EspClockTreeNode");
            Check(Details().Contains("CPU")&&Details().Contains("240 MHz"),"boot path and derived frequency in inspector");
            picker.SelectedItem="XTAL";Pump();
            Check(Details().Contains("只读")&&!Find<Button>(w,"EspClockTreeEdit").IsEnabled,"fixed S3 oscillator is not an editable register");
            foreach(var (node,target) in new[]{("FlashCLK","EspClockSdk"+EspClockSdkCatalog.Flash),("PSRAMCLK","EspClockSdk"+EspClockSdkCatalog.Ram),
                (audioId+".MCLK","EspClockExtra"+audioId+".MclkTargetHz"),(audioId+".BCLK","EspClockExtra"+audioId+".Bits"),(audioId+".WS","EspClock"+audioId+"Rate")})
            {
                picker.SelectedItem=node;Pump();Check(Details().Contains(node)&&Find<Button>(w,"EspClockTreeEdit").IsEnabled,"editable target node "+node);
                Click(w,Find<Button>(w,"EspClockTreeEdit"));Check(Find<TextBox>(w,target).IsFocused,"node focuses mapped manual input "+target);
            }
            var drawing=w.GetVisualDescendants().OfType<Control>().Single(x=>x.GetType().Name=="ClockDiagram");
            var targetBoxes=(Dictionary<string,Rect>)drawing.GetType().GetField("editTargets",BindingFlags.NonPublic|BindingFlags.Instance)!.GetValue(drawing)!;
            var cpuTarget=targetBoxes["CPU"];drawing.BringIntoView(cpuTarget);Pump();
            var cpuPoint=drawing.TranslatePoint(cpuTarget.Center,w)!.Value;w.MouseMove(cpuPoint);w.MouseDown(cpuPoint,MouseButton.Left);w.MouseUp(cpuPoint,MouseButton.Left);Pump();
            var cpuBox=Find<TextBox>(w,"EspClockNodeValue");var place=cpuBox.TranslatePoint(new Point(2,2),w);
            Check(cpuBox.IsFocused&&place.HasValue&&place.Value.Y>=0&&place.Value.Y<w.Bounds.Height,"clicking diagram CPU opens a visible numeric input inside its box");
            cpuBox.SelectAll();w.KeyTextInput("160 MHz");Pump();WaitPreview();
            Console.WriteLine($"CPU preview: focused={cpuBox.IsFocused} graph={Details()} inline={cpuBox.Text} form={Find<TextBox>(w,"EspClockCpuMHz").Text} feedback={Find<TextBlock>(w,"EspClockFeedback").Text}, file={ProjectStore.Load(path).CpuFrequencyMHz}");
            Check(cpuBox.IsFocused&&Details().Contains("160 MHz")&&Details().Contains("÷ 3")&&ProjectStore.Load(path).CpuFrequencyMHz==240,"inline CPU recomputes 480/160 divider without Enter, disk untouched and focus retained");
            Snapshot("esp-live-cpu-before-apply-1440x900");
            w.KeyPressQwerty(PhysicalKey.Escape,RawInputModifiers.None);Pump();WaitPreview();
            Check(Details().Contains("240 MHz")&&Details().Contains("÷ 2"),"Escape restores previous chart and divider live");
            picker.SelectedItem=timer;Pump();
            Check(Details().Contains(timer)&&Details().Contains("APB")&&Find<Button>(w,"EspClockTreeEdit").IsEnabled,"peripheral branch can be followed to its selected source");
            Click(w,Find<Button>(w,"EspClockTreeEdit"));
            Check(Find<TextBox>(w,"EspClock"+timer+"Rate").IsFocused,"jump to a branch's actual editor using the inspector");
            picker.SelectedItem="CPU";Pump();
            Click(w,Find<Button>(w,"EspClockTreeZoomIn"));
            Check(Find<Button>(w,"EspClockTreeZoomReset").Content as string=="120%","zoom-in changes chart magnification");
            Click(w,Find<Button>(w,"EspClockTreeZoomReset"));
            Check(Find<Button>(w,"EspClockTreeZoomReset").Content as string=="100%","reset magnification");
            Click(w,Find<CheckBox>(w,"EspClockTreeAll"));
            Check(Find<CheckBox>(w,"EspClockTreeAll").IsChecked==true,"show unused hardware clock sources");
            void Snapshot(string name){using var frame=w.CaptureRenderedFrame()??throw new Exception("No rendered frame");frame.Save(Path.Combine(dir,name+".png"));}
            tree.BringIntoView();Pump();Snapshot("esp-clock-all-1440x900");
            var visual=w.GetVisualDescendants().OfType<Control>().Single(c=>c.GetType().Name=="ClockDiagram");
            foreach(var scale in new[]{1d,1.5d,2d}){
                using var chart=new RenderTargetBitmap(new PixelSize((int)Math.Ceiling(visual.Bounds.Width*scale),(int)Math.Ceiling(visual.Bounds.Height*scale)),new Vector(96*scale,96*scale));
                chart.Render(visual);chart.Save(Path.Combine(dir,$"esp-complete-graph-{(int)(100*scale)}pct.png"));
                var boxes=(Dictionary<string,Rect>)visual.GetType().GetField("editTargets",BindingFlags.NonPublic|BindingFlags.Instance)!.GetValue(visual)!;
                Check(boxes.Count>=12&&boxes.Values.All(x=>x.Width>=100&&x.Height>=60&&x.X>=0&&x.Y>=0&&x.Right<=visual.Bounds.Width+.1&&x.Bottom<=visual.Bounds.Height+.1),
                    $"all {boxes.Count} nodes fit logical drawing surface at {scale:P0} render");
                Check(!boxes.Values.SelectMany((a,i)=>boxes.Values.Skip(i+1).Select(b=>(a,b))).Any(x=>x.a.Intersects(x.b)),"no intersecting clock boxes at "+scale.ToString("P0"));
            }
            Click(w,Find<CheckBox>(w,"EspClockTreeAll"));
            w.Width=1080;w.Height=700;Pump();tree.BringIntoView();Pump();Snapshot("esp-clock-active-1080x700");
            Check(Find<ScrollViewer>(w,"EspClockTreeViewport").Viewport.Width>230,"narrow screen has a pannable clock chart");
            w.Width=1440;w.Height=900;Pump();
            foreach(var f in EspClockSdkCatalog.Fields(p))Check(Find<TextBox>(w,"EspClockSdk"+f.Id).Text==f.Value,"SDK input bound to "+f.Id);
            picker.SelectedItem=audioId+".MCLK";Pump();
            string mclkInput="EspClockExtra"+audioId+".MclkTargetHz";
            Type(w,mclkInput,"18.432 MHz");WaitPreview();
            Check(Details().Contains("18.432 MHz")&&Details().Contains("384")&&Find<TextBox>(w,mclkInput).IsFocused,"type 18.432 MHz: solver previews ×384 at 48 kHz without Enter");
            Type(w,mclkInput,"12.288 MHz");WaitPreview();Check(Details().Contains("12.288 MHz")&&Details().Contains("256"),"type 12.288 MHz: solver changes to ×256 live");
            Type(w,mclkInput,"13.123 MHz");WaitPreview();
            Check(Details().Contains("12.288 MHz")&&(Find<TextBlock>(w,"EspClockFeedback").Text??"").Contains("未采用")&&!ProjectStore.Load(path).Peripherals.Single(c=>c.Kind=="I2S").Parameters.ContainsKey("MclkTargetHz"),"impossible target retains last valid preview and cannot alter stored project");
            Type(w,mclkInput,"18.432 MHz");Type(w,"EspClockSdk"+EspClockSdkCatalog.Flash,"40 MHz");Click(w,Find<Button>(w,"EspClockApply"));
            var picker2=Find<ComboBox>(w,"EspClockTreeNode");picker2.SelectedItem="FlashCLK";Pump();
            Check(Details().Contains("40 MHz")&&!Details().Contains("PLL → FlashCLK"),"explicit Flash target, no fabricated source link");
            picker2.SelectedItem=audioId+".MCLK";Pump();
            Check(Details().Contains("18.432 MHz"),"48 kHz × 384 MCLK updates in the real tree");
            picker2.SelectedItem=audioId+".BCLK";Pump();Check(Details().Contains("1.536 MHz")&&Details().Contains(audioId+".MCLK"),"BCLK uses two 16-bit slots and follows MCLK");
            Type(w,"EspClockCpuMHz","８０ MHz");Type(w,"EspClockExtraDfsMinMHz","40 MHz");Click(w,Find<Button>(w,"EspClockApply"));
            Check(Find<TextBox>(w,"EspClockCpuMHz").Text=="80"&&Find<TextBox>(w,"EspClockExtraDfsMinMHz").Text=="40","atomic decrease of boot clock and runtime DFS floor");
            Type(w,"EspClockCpuMHz","160 MHz");Type(w,"EspClock"+timer+"Rate","3 MHz");Type(w,"EspClockExtra"+timer+".Prescaler","4");
            Click(w,Find<Button>(w,"EspClockApply"));Check(Find<TextBlock>(w,"EspClockFeedback").Text?.Contains("两种输入")==true,"conflicting prescaler and rate are rejected");
            Click(w,Find<Button>(w,"EspClockRevert"));Check(Find<TextBox>(w,"EspClockCpuMHz").Text=="80","rejected multi-field update leaves other fields unchanged");
            Type(w,"EspClock"+timer+"Rate","3 MHz");Click(w,Find<Button>(w,"EspClockApply"));
            string actual=Find<TextBlock>(w,"EspClock"+timer+"Result").Text??"";
            Check(actual.Contains("3076923")&&actual.Contains("26"),"3 MHz target is displayed separately from 3,076,923 Hz divider readback");
            Click(w,Named(w,"保存"));var saved=ProjectStore.Load(path);Check(saved.CpuFrequencyMHz==80&&saved.Power.MinimumMHz==40,"new engineering fields persist to the real project");
            w.OpenProject(path);Pump();Click(w,Named(w,"时钟配置"));
            Check(Find<TextBox>(w,"EspClockExtraDfsMinMHz").Text=="40"&&(Find<TextBlock>(w,"EspClock"+timer+"Result").Text??"").Contains("3076923"),"reopen reproduces derived clock tree");
            // Simulate opening an older project with an explicit tuning value that's no longer applicable.
            var obsolete=ProjectStore.Load(path);obsolete.Kconfig[EspClockSdkCatalog.Retry]="9";
            string oldPath=Path.Combine(dir,"obsolete-override.espmx");ProjectStore.Save(obsolete,oldPath);w.OpenProject(oldPath);Pump();Click(w,Named(w,"时钟配置"));
            var resetBox=Find<TextBox>(w,"EspClockSdk"+EspClockSdkCatalog.Retry);Click(w,resetBox);resetBox.SelectAll();
            w.KeyPressQwerty(PhysicalKey.Backspace,RawInputModifiers.None);w.KeyReleaseQwerty(PhysicalKey.Backspace,RawInputModifiers.None);Pump();
            Click(w,Find<Button>(w,"EspClockApply"));Click(w,Named(w,"保存"));
            Check(!ProjectStore.Load(oldPath).Kconfig.ContainsKey(EspClockSdkCatalog.Retry),"user can clear a stale conditional clock override without touching other project fields");
            w.Close();Pump();Console.WriteLine(count+" checks passed; "+dir);return 0;
        }
        catch(Exception ex){Console.Error.WriteLine(ex);return 1;}
    }
}
