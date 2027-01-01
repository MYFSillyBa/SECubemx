using System.Reflection;
using Avalonia.Controls;
using ESP32CubeMX.Core;

namespace ESP32CubeMX.UiSmoke;

internal static partial class Program
{
    private static void CheckProjectManagementImport(Stm32OfficialDatabase db,string output,string source)
    {
        var type=typeof(ESP32CubeMX.Desktop.App).Assembly.GetType("ESP32CubeMX.Desktop.Stm32OfficialWindow",true)!;
        const BindingFlags f=BindingFlags.Instance|BindingFlags.NonPublic;
        byte[] original=File.ReadAllBytes(source);
        var input=Stm32OfficialProjectStore.ImportIoc(source,db);
        var expected=Stm32IocDocument.Parse(File.ReadAllText(source));
        var w=(Window)Activator.CreateInstance(type,db,source)!;currentWindow=w;w.Width=1400;w.Height=850;w.Show();
        bool Ready(Window window)=>type.GetProperty("IsVerified",f)!.GetValue(window) is true;
        Stm32OfficialProject Model(Window window)=>(Stm32OfficialProject)type.GetField("project",f)!.GetValue(window)!;
        void ConfirmFields(Window window,string name,string mode,bool split)
        {
            Check(Find(window,"Stm32ManagementName") is TextBox{Text:var n}&&n==name,"actual manager project name "+name);
            Check(Find(window,"Stm32ManagementToolchain") is ComboBox {SelectedItem:"CMake"}&&Find(window,"Stm32ManagementCompiler") is ComboBox {SelectedItem:"GCC"},"actual selected toolchain/compiler");
            Check(Find(window,"Stm32ManagementCopy") is ComboBox{SelectedItem:var copy}&&Equals(copy,mode)&&Find(window,"Stm32ManagementSplit") is CheckBox {IsChecked:var s}&&s==split,"actual library and file-layout settings");
        }
        Wait(()=>Ready(w),"real official IOC import validated");
        ClickButton(w,"工程管理");
        ConfirmFields(w,expected["ProjectManager.ProjectName"],"copy all",false);
        ((TextBox)Find(w,"Stm32ManagementName")!).Text="F103UiManaged";
        ((ComboBox)Find(w,"Stm32ManagementCopy")!).SelectedItem="copy as reference";
        ((CheckBox)Find(w,"Stm32ManagementSplit")!).IsChecked=true;
        Pump();ClickButton(w,"应用");Wait(()=>Ready(w)&&Model(w).Name=="F103UiManaged","manager change applied");
        ConfirmFields(w,"F103UiManaged","copy as reference",true);
        Check(Stm32IocDocument.Parse(Model(w).VerifiedIoc)["USART1.BaudRate"]=="57600"
          &&Stm32IocDocument.ActivePins(Model(w).VerifiedIoc).Values.Contains("USART1_RX"),"manager edit preserved real official hardware configuration");
        Shot(w,Path.Combine(output,"F103-management-edited.png"));
        ClickButton(w,"导出 IOC");Wait(()=>w.OwnedWindows.Any(x=>Find(x,"Stm32SaveIoc")!=null),"actual export dialog opened");
        var fmt=w.OwnedWindows.Single(x=>Find(x,"Stm32SaveIoc")!=null);
        Check(Find(fmt,"Stm32SaveIoc")is RadioButton{IsChecked:true,IsEnabled:true},"real IOC export selected");
        string export=Path.Combine(output,"F103UiManaged.ioc");
        ((TextBox)Find(fmt,"Stm32SavePath")!).Text=export;Pump();Click(fmt,Find(fmt,"Stm32SaveSubmit")!);
        Wait(()=>File.Exists(export),"edited IOC exported");
        Check(File.ReadAllBytes(source).SequenceEqual(original),"official original unchanged by UI export");
        var m=Stm32IocDocument.Parse(File.ReadAllText(export));
        Check(m["ProjectManager.ProjectName"]=="F103UiManaged"&&m["ProjectManager.LibraryCopy"]=="2"&&m["ProjectManager.CoupleFile"]=="true","exported IOC management fields are updated");
        var w2=(Window)Activator.CreateInstance(type,db,export)!;currentWindow=w2;w2.Width=1400;w2.Height=850;w2.Show();
        Wait(()=>Ready(w2),"actual exported IOC reimported");ClickButton(w2,"工程管理");ConfirmFields(w2,"F103UiManaged","copy as reference",true);
        // Close using the normal discard action for unsaved imported previews.
        foreach(var window in new[]{w2,w}){
            window.Close();Pump();var dlg=window.OwnedWindows.FirstOrDefault(x=>Button(x,"不保存")!=null);
            if(dlg!=null){ClickButton(dlg,"不保存");Pump();}
        }
        currentWindow=null;
    }
}
