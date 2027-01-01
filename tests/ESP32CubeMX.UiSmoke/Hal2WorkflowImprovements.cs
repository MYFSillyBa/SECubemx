using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using ESP32CubeMX.Core;
using ESP32CubeMX.Desktop;

namespace ESP32CubeMX.UiSmoke;

internal static partial class Program
{
    private static void CheckHal2WorkflowImprovements(string output)
    {
        const string sku="STM32C531CBT6";
        var catalog=Stm32Hal2Catalog.Discover()??throw new Exception("HAL2 catalog unavailable");
        var entry=catalog.Entries.Single(e=>e.OrderCodes.Contains(sku));
        T Need<T>(Window w,string id) where T:Control=>Find(w,id) as T??throw new InvalidOperationException("Missing "+id+" on "+w.Title);
        var main=new MainWindow{Width=1480,Height=960};main.Show();currentWindow=main;Pump();
        ClickButton(main,"新建 STM32 工程");
        Wait(()=>main.OwnedWindows.Any(w=>Find(w,"Stm32CatalogSearch")!=null),"catalog ready",TimeSpan.FromSeconds(60));
        var chooser=main.OwnedWindows.Single();currentWindow=chooser;
        var search=Need<TextBox>(chooser,"Stm32CatalogSearch");
        var results=Need<ListBox>(chooser,"Stm32CatalogResults");
        var open=Need<Button>(chooser,"Stm32CatalogOpen");
        search.Text="  stm32c531cbt6tr  ";Pump();
        Check(results.SelectedItem is Stm32Hal2DeviceEntry selected&&selected.Id==entry.Id&&open.IsEnabled,"exact trimmed case-insensitive SKU automatically selects unique entry");
        search.Text="STM32C53";Pump();
        Check(results.Items.Count>1&&results.SelectedItem==null&&!open.IsEnabled,"broadening exact query clears automatic selection instead of guessing previous chip");
        search.Text="UNMATCHABLE-DEVICE";Pump();
        Check(results.Items.Count==0&&results.SelectedItem==null&&!open.IsEnabled,"zero match clears catalog selection and prevents stale opening");
        search.Text="STM32C53";Pump();
        Check(results.Items.Count>1&&results.SelectedItem==null&&!open.IsEnabled,"ambiguous partial search never guesses a chip");
        search.Focus();chooser.KeyPressQwerty(PhysicalKey.Enter,RawInputModifiers.None);chooser.KeyReleaseQwerty(PhysicalKey.Enter,RawInputModifiers.None);Pump();
        Check(results.SelectedItem==null&&!open.IsEnabled,"Enter cannot guess among multiple model results");
        search.Text="STM32C531CBT6T";Pump();
        Check(results.Items.Count==1&&results.SelectedItem==null,"unique partial query awaits explicit selection");
        search.Focus();chooser.KeyPressQwerty(PhysicalKey.Enter,RawInputModifiers.None);chooser.KeyReleaseQwerty(PhysicalKey.Enter,RawInputModifiers.None);Pump();
        Check(results.SelectedItem is Stm32Hal2DeviceEntry selected2&&selected2.Id==entry.Id&&open.IsFocused,"Enter selects unique partial and focuses the use-model action");
        search.Text=sku;Pump();
        Click(chooser,open);Wait(()=>chooser.OwnedWindows.Any(w=>Find(w,"Hal2PinList")!=null),"exact HAL2 editor");
        var view=chooser.OwnedWindows.Single();currentWindow=view;
        Check(Need<ComboBox>(view,"Hal2OrderCode").SelectedItem?.ToString()==sku,"actual exact SKU passed to HAL2 editor");
        Click(view,Need<Button>(view,"Hal2StartEdit"));
        var pinSearch=Need<TextBox>(view,"Hal2PinSearch");
        var pinList=Need<ListBox>(view,"Hal2PinList");
        void ChoosePin(Window w,string pad)
        {
            var txt=Need<TextBox>(w,"Hal2PinSearch");var lst=Need<ListBox>(w,"Hal2PinList");
            txt.Text=pad;Pump();lst.SelectedItem=lst.Items.OfType<Stm32Hal2Position>().Single(p=>p.Bonds.Any(b=>b.DiePad==pad));Pump();
        }
        void AssignGpio(Window w,string pad,bool high=false)
        {
            ChoosePin(w,pad);
            var options=Need<ComboBox>(w,"Hal2RouteOptions");
            if(Need<TextBlock>(w,"Hal2CurrentRoute").Text?.Contains("GPIO")!=true){options.SelectedItem=options.Items.OfType<Stm32Hal2Route>().Single(r=>r.Signal=="GPIO");Pump();Click(w,Need<Button>(w,"Hal2ApplyRoute"));}
            Need<ComboBox>(w,"Hal2GpioMode").SelectedIndex=1;Need<ComboBox>(w,"Hal2GpioPull").SelectedIndex=0;Need<ComboBox>(w,"Hal2GpioLevel").SelectedIndex=high?1:0;Pump();
            Click(w,Need<Button>(w,"Hal2ApplyGpio"));
        }
        ChoosePin(view,"PA0");
        Check(Find(view,"Hal2RouteOptions")!=null,"PA0 editor shown before search");
        pinSearch.Text="NO-SUCH-PAD";Pump();
        Check(pinList.Items.Count==0&&Find(view,"Hal2RouteOptions")==null&&Find(view,"Hal2CurrentRoute")==null,"empty pin search clears stale editable inspector");
        ChoosePin(view,"PA0");pinSearch.Text="PA";Pump();
        Check(pinList.SelectedItem is Stm32Hal2Position retained&&retained.Bonds.Any(b=>b.DiePad=="PA0")&&Find(view,"Hal2RouteOptions")!=null,"still-matching pad retains editor and selection");
        pinSearch.Text="PA1";Pump();
        Check(pinList.SelectedItem==null&&Find(view,"Hal2RouteOptions")==null,"different pin filter cannot edit previously selected PA0");
        var hiddenPin=Find(view,"stm32-pin-PA0");
        Check(hiddenPin is not null,"PA0 diagram remains clickable while list filtered");
        var pinPoint=Project(view,hiddenPin!);var viewport=Need<Control>(view,"stm32-pin-viewport");
        Console.WriteLine($"diagram point={pinPoint} viewport={viewport.Bounds} in-window={viewport.TranslatePoint(default,view)} pad={hiddenPin!.Bounds}");
        Click(view,hiddenPin!);
        Console.WriteLine($"post click: search={pinSearch.Text} selection={pinList.SelectedItem} editor={Find(view,"Hal2RouteOptions")!=null}");
        Check(string.IsNullOrEmpty(pinSearch.Text)&&pinList.SelectedItem is Stm32Hal2Position clicked&&clicked.Bonds.Any(b=>b.DiePad=="PA0")&&Find(view,"Hal2RouteOptions")!=null,
            "diagram click outside filtered list resets search and selects actual visible editor");
        var tabs=Need<TabControl>(view,"Hal2DeviceTabs");tabs.SelectedIndex=1;Pump();
        var peripheralList=Need<ListBox>(view,"Hal2PeripheralList");
        var peripheralSearch=Need<TextBox>(view,"Hal2PeripheralSearch");
        peripheralList.SelectedItem=peripheralList.Items.OfType<Stm32Hal2Peripheral>().First();Pump();
        Check(Need<ContentControl>(view,"Hal2PeripheralReadback").Content is ScrollViewer,"peripheral metadata readback shown");
        peripheralSearch.Text="NO-SUCH-IP";Pump();
        Check(peripheralList.Items.Count==0&&Need<ContentControl>(view,"Hal2PeripheralReadback").Content is TextBlock empty&&empty.Text!.Contains("没有"),"filter clears stale peripheral inspector");
        tabs.SelectedIndex=0;Pump();
        AssignGpio(view,"PA0");
        Check(view.Title!.EndsWith("*"),"new editor becomes dirty after explicit GPIO configuration");
        // Two true undo operations restore the initial empty configuration exactly.
        Click(view,Need<Button>(view,"Hal2Undo"));Click(view,Need<Button>(view,"Hal2Undo"));
        Check(!view.Title!.EndsWith("*"),"undo to initial baseline clears dirty marker");
        view.Close();Pump();Check(!view.IsVisible,"clean restored configuration closes without spurious discard warning");
        chooser.Close();Pump();

        // Open actual saved fixture, generate a sibling project, then save original.
        var cfg=Stm32Hal2PinConfiguration.Create(catalog,entry,sku,"NoTZ");
        var pinout=Stm32Hal2Metadata.LoadPinout(catalog.ResolveDescriptor(entry,"pinout")!);
        var pos=pinout.Positions.Single(p=>p.Bonds.Any(b=>b.DiePad=="PA0")).Position;
        cfg.Assign(cfg.Candidates(pos).Single(r=>r.Signal=="GPIO"));
        cfg.SetGpio(pos,new("OutputPushPull","None",false));
        string original=Path.Combine(output,"original.stmx");cfg.Save(original);
        var opening=main.OpenStm32Async(original);Wait(()=>main.OwnedWindows.Any(w=>Find(w,"Hal2PinList")!=null),"open saved HAL2");
        view=main.OwnedWindows.Single();currentWindow=view;
        AssignGpio(view,"PA0",true);Check(view.Title!.EndsWith("*"),"saved editor dirty on GPIO change");
        Click(view,Need<Button>(view,"Hal2Undo"));Check(!view.Title!.EndsWith("*"),"undo to saved GPIO baseline clears dirty marker");
        AssignGpio(view,"PA0",true);
        Click(view,Need<Button>(view,"Hal2Generate"));
        string generated=Path.Combine(output,"generated");
        Need<TextBox>(view,"Hal2GeneratePath").Text=generated;Pump();
        Click(view,Need<Button>(view,"Hal2GenerateSubmit"));
        Wait(()=>Need<TextBlock>(view,"Hal2EditorStatus").Text!.Contains("工程已生成"),"generate actual CMake project",TimeSpan.FromSeconds(40));
        string snapshot=Path.Combine(generated,sku+".stmx");
        Check(File.Exists(snapshot)&&Stm32Hal2PinConfiguration.Load(catalog,snapshot).GetGpio(pos)!.InitialHigh==true,"generated snapshot reflects current GPIO");
        Check(Stm32Hal2PinConfiguration.Load(catalog,original).GetGpio(pos)!.InitialHigh==false,"generation does not write original project");
        Click(view,Need<Button>(view,"Hal2Save"));
        Check(!view.Title!.EndsWith("*")&&Stm32Hal2PinConfiguration.Load(catalog,original).GetGpio(pos)!.InitialHigh==true,"normal save after generation still binds original file and succeeds");

        AssignGpio(view,"PA0",false);view.Close();Pump();
        Check(view.IsVisible&&Find(view,"Hal2SaveClose") is Button visible&&visible.IsEnabled,"dirty close offers save and close");
        Click(view,Need<Button>(view,"Hal2KeepEditing"));Check(view.IsVisible&&Find(view,"Hal2SaveClose")==null,"continue editing dismisses close decision");
        view.Close();Pump();Click(view,Need<Button>(view,"Hal2SaveClose"));
        Wait(()=>opening.IsCompleted,"save and close existing project");
        Check(!view.IsVisible&&Stm32Hal2PinConfiguration.Load(catalog,original).GetGpio(pos)!.InitialHigh==false,"save-and-close writes selected GPIO before closing");

        // Legacy file requires an explicit new filename. Cancel must not close.
        string old=Path.Combine(output,"legacy.stm2mx");File.Copy(original,old);
        opening=main.OpenStm32Async(old);Wait(()=>main.OwnedWindows.Any(w=>Find(w,"Hal2PinList")!=null),"old file");
        view=main.OwnedWindows.Single();currentWindow=view;
        AssignGpio(view,"PA0",true);view.Close();Pump();Click(view,Need<Button>(view,"Hal2SaveClose"));
        Wait(()=>view.OwnedWindows.Any(w=>Find(w,"Stm32SavePath")!=null),"save format prompt");
        var save=view.OwnedWindows.Single();
        view.Close();Pump();
        Check(view.IsVisible&&save.IsVisible,"active save operation prevents owner closing");
        ClickButton(save,"取消");Pump();
        Check(view.IsVisible&&view.Title!.EndsWith("*")&&Find(view,"Hal2SaveClose") is Button,"cancelled first save keeps dirty editor");
        Click(view,Need<Button>(view,"Hal2SaveClose"));Wait(()=>view.OwnedWindows.Any(w=>Find(w,"Stm32SavePath")!=null),"second save prompt");
        save=view.OwnedWindows.Single();string copy=Path.Combine(output,"converted.stmx");Need<TextBox>(save,"Stm32SavePath").Text=copy;Pump();Click(save,Need<Button>(save,"Stm32SaveSubmit"));
        Wait(()=>opening.IsCompleted,"saved converted project and closed");
        Check(File.Exists(copy)&&Stm32Hal2PinConfiguration.Load(catalog,copy).GetGpio(pos)!.InitialHigh==true&&Stm32Hal2PinConfiguration.Load(catalog,old).GetGpio(pos)!.InitialHigh==false,"save-and-close conversion writes new file and preserves old project");

        // A conflicting external modification cannot be overwritten by save-and-close.
        opening=main.OpenStm32Async(original);Wait(()=>main.OwnedWindows.Any(w=>Find(w,"Hal2PinList")!=null),"open for collision protection");
        view=main.OwnedWindows.Single();currentWindow=view;
        AssignGpio(view,"PA0",true);File.AppendAllText(original," ");
        byte[] external=File.ReadAllBytes(original);view.Close();Pump();Click(view,Need<Button>(view,"Hal2SaveClose"));Pump();
        Check(view.IsVisible&&view.Title!.EndsWith("*")&&Need<TextBlock>(view,"Hal2EditorStatus").Text!.Contains("保存失败")&&File.ReadAllBytes(original).SequenceEqual(external),"external collision save-and-close refuses overwrite and retains dirty editor");
        Click(view,Need<Button>(view,"Hal2DiscardClose"));Wait(()=>opening.IsCompleted,"discard after collision");
        main.Close();Pump();currentWindow=null;
        string recent=Path.Combine(output,"recent.json");
        Check(File.Exists(recent)&&File.ReadAllText(recent).Contains("original.stmx")&&File.ReadAllText(recent).Contains("converted.stmx")&&File.ReadAllText(recent).Contains(sku+".stmx"),"actual open/save/generation recorded only to isolated local recent file");
    }
}
