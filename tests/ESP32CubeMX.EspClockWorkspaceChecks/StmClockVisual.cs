using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using Avalonia.VisualTree;
using ESP32CubeMX.Core;
using ESP32CubeMX.Desktop;
using System.Globalization;
using System.Reflection;

internal static class StmClockVisual
{
    static void Pump(){Dispatcher.UIThread.RunJobs();AvaloniaHeadlessPlatform.ForceRenderTimerTick();Dispatcher.UIThread.RunJobs();}
    internal static int Run(string output,string? originalF103=null)
    {
        AppBuilder.Configure<App>().UseSkia().UseHeadless(new AvaloniaHeadlessPlatformOptions{UseHeadlessDrawing=false}).SetupWithoutStarting();
        Directory.CreateDirectory(output);
        var db=Stm32OfficialDatabase.Open(Stm32OfficialDatabase.DiscoverInstallation()??throw new Exception("Need locally installed CubeMX"));
        var t=typeof(App).Assembly.GetType("ESP32CubeMX.Desktop.Stm32OfficialWindow",true)!;
        const BindingFlags f=BindingFlags.NonPublic|BindingFlags.Instance;
        var h7=db.Entries.Where(x=>x.ReferenceName.StartsWith("STM32H74",StringComparison.Ordinal)).Select(db.LoadDevice).FirstOrDefault(x=>x.Peripherals.Any(ip=>ip.Name.StartsWith("HRTIM",StringComparison.OrdinalIgnoreCase))&&db.LoadClock(x).Nodes.Any(n=>n.Enable=="HRTIMEnable"))??throw new Exception("No positive HRTIM reference");
        Console.WriteLine("POSITIVE_HRTIM "+h7.Entry.ReferenceName+" keeps dedicated HRTIM controls");
        var g4=db.LoadDevice(db.Entries.First(x=>x.ReferenceName=="STM32G474RETx"));
        var gn=db.LoadClock(g4);
        if(gn.Nodes.Any(n=>n.Enable=="LCDEnable")||(gn.Labels??[]).Any(l=>l.Enable=="LCDEnable")||
            !gn.Nodes.Any(n=>n.Enable.Split(',').Contains("RTCEnable")&&n.Enable.Split(',').Contains("LCDEnable")))throw new Exception("G474 ghost LCD removed, shared RTC must stay");
        var lcdPositive=db.Entries.Where(x=>x.ReferenceName.StartsWith("STM32L4",StringComparison.Ordinal)).Select(db.LoadDevice).FirstOrDefault(x=>
            x.Peripherals.Any(ip=>ip.Name=="LCD"||ip.Instance=="LCD")&&db.LoadClock(x).Nodes.Any(n=>n.Enable=="LCDEnable"))??throw new Exception("No verified LCD-positive reference");
        Console.WriteLine("POSITIVE_LCD "+lcdPositive.Entry.ReferenceName+" retains dedicated LCD");
        Console.WriteLine("G474 descriptor lacks LCD: LCD-only removed; shared RTC remains.");
        int overlaps=0;
        foreach(var name in new[]{"STM32F103C8Tx","STM32F407VGTx","STM32H723VGTx"})
        {
            var e=db.Entries.First(x=>x.ReferenceName==name);var d=db.LoadDevice(e);
            var graph=db.LoadClock(d);
            foreach(var n in graph.Nodes.Where(n=>n.Id.Contains("HRTIM",StringComparison.OrdinalIgnoreCase)||n.Id.Contains("USB",StringComparison.OrdinalIgnoreCase)||n.Id.Contains("PLLI2S",StringComparison.OrdinalIgnoreCase)||n.Id.Contains("PLL",StringComparison.OrdinalIgnoreCase)&&name.Contains("103")))
                Console.WriteLine($"NODE {name} {n.Id} {n.Kind} {n.Parameter} X={n.X} Y={n.Y} Cond={n.Condition} Enable={n.Enable}");
            foreach(var l in graph.Labels??[])if(l.Text.StartsWith("DIV")||l.Text is "* N" or "/ R"||l.Text.Contains("HRTIM")||l.Text.Contains("USB"))
                Console.WriteLine($"LABEL {name} id={l.Id} '{l.Text}' X={l.X} Y={l.Y} Cond={l.Condition} Enable={l.Enable}");
            if(name=="STM32H723VGTx"&&(!graph.Nodes.Any(n=>n.Id=="USBoutput")||graph.Nodes.Any(n=>n.Enable=="HRTIMEnable")||(graph.Labels??[]).Any(l=>l.Enable=="HRTIMEnable")))throw new Exception("Unexpected H723 descriptor/clock topology");
            if(graph.BackgroundImagePath==null||!File.Exists(graph.BackgroundImagePath))throw new Exception("Missing vendor art "+name);
            var p=Stm32OfficialProjectStore.Create(e);p.InitialIoc=p.VerifiedIoc=Stm32NativeClock.ApplyDefaults(db,d,"Mcu.UserName="+name+"\n");p.ValidationSource="Native";p.VerifiedFingerprint=Stm32OfficialProjectStore.Fingerprint(p);
            var owner=(Window)Activator.CreateInstance(t,db,null)!;
            var shell=owner.Content;owner.Content=null;
            var w=new Window{Width=1600,Height=900,Content=shell};
            t.GetField("project",f)!.SetValue(owner,p);t.GetField("device",f)!.SetValue(owner,d);t.GetField("activePage",f)!.SetValue(owner,"clock");t.GetMethod("RefreshWorkspace",f)!.Invoke(owner,null);
            w.Show();Pump();
            var chart=w.GetVisualDescendants().OfType<Control>().Single(x=>x.GetType().Name=="Stm32OfficialClockView");
            var canvas=(Canvas)chart.GetType().GetField("canvas",f)!.GetValue(chart)!;
            using(var baseArt=new Bitmap(graph.BackgroundImagePath)){Console.WriteLine($"{name}: original art={baseArt.PixelSize} graph={graph.Name} nodes={graph.Nodes.Count}; displayed={canvas.Bounds.Size} labels={graph.Labels?.Count}");}
            foreach(double scale in new[]{1,1.5,2})
            {
                using var image=new RenderTargetBitmap(new PixelSize((int)Math.Ceiling(canvas.Width*scale),(int)Math.Ceiling(canvas.Height*scale)),new Vector(96*scale,96*scale));
                image.Render(canvas);image.Save(Path.Combine(output,$"{name}-{scale*100:0}pct.png"));
            }
            using(var frame=w.CaptureRenderedFrame()!)frame.Save(Path.Combine(output,name+"-actual-window.png"));
            var children=canvas.Children;
            var fields=children.OfType<Control>().Where(c=>c is TextBox or Button).Where(c=>c.Tag is string).ToArray();
            foreach(var a in fields)foreach(var b in fields.SkipWhile(x=>x!=a).Skip(1))
                if(a.Bounds.Intersect(b.Bounds) is {} i && i.Width>3&&i.Height>3){overlaps++;Console.WriteLine($"FIELD_OVERLAP {name} {a.Tag} vs {b.Tag} {i.Width}x{i.Height}");}
            foreach(var box in fields.OfType<TextBox>())
            {
                var measure=new FormattedText(box.Text??"",CultureInfo.InvariantCulture,FlowDirection.LeftToRight,new Typeface(box.FontFamily),box.FontSize,Brushes.Black);
                if(measure.Width>box.Bounds.Width-box.Padding.Left-box.Padding.Right-2+0.5)Console.WriteLine($"VALUE_OVERFLOW {name} {box.Tag} '{box.Text}' {measure.Width:0.0} > {box.Bounds.Width-4:0.0}");
            }
            foreach(var child in children.OfType<Border>().Where(x=>x.Child is TextBlock&&AutomationProperties.GetAutomationId(x) is null))
            {
                var label=(TextBlock)child.Child!;
                if(string.IsNullOrWhiteSpace(label.Text))continue;
                var measure=new FormattedText(label.Text,CultureInfo.InvariantCulture,FlowDirection.LeftToRight,new Typeface(label.FontFamily,weight:label.FontWeight),label.FontSize,label.Foreground??Brushes.Black);
                var pos=label.TranslatePoint(new Point(0,0),canvas);
                if(pos==null)continue;
                var text=new Rect(pos.Value.X,pos.Value.Y,measure.Width,measure.Height);
                foreach(var target in fields)
                    if(text.Intersect(target.Bounds) is {} intersect && intersect.Width>1.5 && intersect.Height>3)
                        {overlaps++;Console.WriteLine($"LABEL_OVERLAP {name} '{label.Text}' {target.Tag} {intersect.Width:0.0}x{intersect.Height:0.0}");}
            }
            w.Close();Pump();
        }
        if(originalF103!=null)
        {
            var bytes=File.ReadAllBytes(originalF103);var raw=File.ReadAllText(originalF103);
            var e=db.Entries.Single(x=>x.ReferenceName=="STM32F103C8Tx");var p=Stm32OfficialProjectStore.Create(e);
            p.InitialIoc=p.VerifiedIoc=raw;p.ValidationSource="Official";p.VerifiedFingerprint=Stm32OfficialProjectStore.Fingerprint(p);
            var owner=(Window)Activator.CreateInstance(t,db,null)!;var shell=owner.Content;owner.Content=null;
            var w=new Window{Width=1600,Height=900,Content=shell};
            t.GetField("project",f)!.SetValue(owner,p);t.GetField("device",f)!.SetValue(owner,db.LoadDevice(e));
            t.GetField("activePage",f)!.SetValue(owner,"clock");t.GetMethod("RefreshWorkspace",f)!.Invoke(owner,null);w.Show();Pump();
            foreach(var (id,expected) in new[]{("VCO2output","4"),("FLITFCLKoutput","8")})
            {
                var box=w.GetVisualDescendants().OfType<TextBox>().Single(x=>AutomationProperties.GetAutomationId(x)=="stm32-clock-"+id);
                Console.WriteLine($"F103 actual imported box {id}={box.Text}; readOnly={box.IsReadOnly}; help={AutomationProperties.GetHelpText(box)}");
                if(box.Text!=expected||!box.IsReadOnly||!(AutomationProperties.GetHelpText(box)??"").Contains("本地推导"))
                    throw new Exception("Wrong F103 local visual provenance "+id);
            }
            if(p.VerifiedIoc!=raw||p.InitialIoc!=raw||!File.ReadAllBytes(originalF103).SequenceEqual(bytes))throw new Exception("Visual calculation changed source");
            using(var frame=w.CaptureRenderedFrame()!)frame.Save(Path.Combine(output,"F103-import-local-derived.png"));w.Close();Pump();
            var gp=Stm32OfficialProjectStore.Create(g4.Entry);gp.InitialIoc=gp.VerifiedIoc=Stm32NativeClock.ApplyDefaults(db,g4,"Mcu.UserName="+g4.Entry.ReferenceName+"\n");gp.ValidationSource="Native";gp.VerifiedFingerprint=Stm32OfficialProjectStore.Fingerprint(gp);
            var go=(Window)Activator.CreateInstance(t,db,null)!;var gs=go.Content;go.Content=null;
            var gw=new Window{Width=1600,Height=900,Content=gs};
            t.GetField("project",f)!.SetValue(go,gp);t.GetField("device",f)!.SetValue(go,g4);t.GetField("activePage",f)!.SetValue(go,"clock");t.GetMethod("RefreshWorkspace",f)!.Invoke(go,null);gw.Show();Pump();
            if(gw.GetVisualDescendants().OfType<Control>().Any(x=>AutomationProperties.GetAutomationId(x)=="stm32-clock-LCDOutput")||
                !gw.GetVisualDescendants().OfType<Control>().Any(x=>AutomationProperties.GetAutomationId(x)=="stm32-clock-RTCClkSource"))
                throw new Exception("G474 visual ghost/RTC shared mux regression");
            using(var frame=gw.CaptureRenderedFrame()!)frame.Save(Path.Combine(output,"G474-no-ghost-LCD.png"));gw.Close();Pump();
            Console.WriteLine("Actual G474/LCD and imported F103 source preservation confirmed.");
        }
        Console.WriteLine("STM render overlaps: "+overlaps);return overlaps==0?0:1;
    }
}
