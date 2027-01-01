using System.Reflection;
using System.Security.Cryptography;
using Avalonia.Controls;
using ESP32CubeMX.Core;

namespace ESP32CubeMX.UiSmoke;

internal static partial class Program
{
    private static void CheckNativeGenerationUi(Stm32OfficialDatabase db,string output)
    {
        Environment.SetEnvironmentVariable("SECUBEMX_RECENT_PROJECTS_FILE",Path.Combine(output,"recent-stm32-ui.json"));
        const BindingFlags f=BindingFlags.Instance|BindingFlags.NonPublic;
        var type=typeof(ESP32CubeMX.Desktop.App).Assembly.GetType("ESP32CubeMX.Desktop.Stm32OfficialWindow",true)!;
        if(type.GetField("engine",f)?.FieldType!=typeof(Stm32NativeEngine))throw new InvalidOperationException("Native engine required");
        var engine=new Stm32NativeEngine(db);
        var source=Stm32OfficialProjectStore.Create(db.Entries.First(x=>x.ReferenceName=="STM32F407VGTx"));
        source.Name="PreviewGenSafety";source.LibraryCopyMode="copy as reference";
        var accepted=engine.Confirm(source,[new(Stm32OfficialActionKind.Pin,"PB0","GPIO_Output")]);
        Check(accepted.Succeeded,"native source fixture confirmed");
        string original=Path.Combine(output,"original-editor.stmx");Stm32OfficialProjectStore.Save(accepted.Project!,original);
        string target=Path.Combine(output,"generated");Directory.CreateDirectory(target);
        string unrelated=Path.Combine(target,"AAA-user-unrelated.stmx");
        File.WriteAllText(unrelated,"Unmanaged user document; never modify.");
        string Hash(string path)=>Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path)));
        string otherHash=Hash(unrelated),originalHash=Hash(original);
        var window=(Window)Activator.CreateInstance(type,db,original)!;currentWindow=window;window.Show();
        try
        {
            Wait(()=>type.GetProperty("IsVerified",f)?.GetValue(window)is true,"native source opened");
            var generate=type.GetMethod("GenerateToDirectoryAsync",f)??throw new MissingMethodException();
            bool Generate()
            {
                var task=(Task<bool>)generate.Invoke(window,[target,false])!;
                Wait(()=>task.IsCompleted,"real generation transaction",TimeSpan.FromSeconds(45));
                return task.GetAwaiter().GetResult();
            }
            Check(Generate(),"actual toolbar execution path generates to populated folder");
            string own=Path.Combine(target,"PreviewGenSafety.stmx");
            Check(File.Exists(own)&&File.Exists(Path.Combine(target,".secubemx-native","manifest.json")),"generator owns exactly its planned snapshot and manifest");
            Check(Hash(unrelated)==otherHash,"unrelated user stmx byte-for-byte unchanged");
            Check(Hash(original)==originalHash&&Equals(type.GetField("projectFile",f)?.GetValue(window),original),"original source and editor save path remain separate");
            var lishi=RecentProjectStore.Default;
            Check(lishi.Read().Any(j=>j.Path==original)&&lishi.Read().First().Path==own,"successful open and generated snapshot recorded; output directory is not a history item");
            string generatedHash=Hash(own);
            Check(Generate(),"repeat generation accepted, manifest not spoiled by external Save");
            Check(Hash(unrelated)==otherHash&&Hash(original)==originalHash&&Hash(own)==generatedHash,"repeat generation preserves unrelated/original/managed bytes");
            ClickButton(window,"工程管理");
            TextBox Mingcheng()=>(TextBox)Find(window,"Stm32ManagementName")!;
            ComboBox Gongjulian()=>(ComboBox)Find(window,"Stm32ManagementToolchain")!;
            TextBlock Zhaiyao()=>(TextBlock)Find(window,"Stm32ManagementDraftSummary")!;
            Stm32OfficialProject Moxing()=>(Stm32OfficialProject)type.GetField("project",f)!.GetValue(window)!;
            Mingcheng().Text="DraftNotApplied";Gongjulian().SelectedItem="EWARM";Pump();
            Check(Zhaiyao().Text!.Contains("待应用 2 项")&&Zhaiyao().Text!.Contains("不会自动更改工具链")&&
                Find(window,"Stm32ManagementApplyGenerate") is Button {IsEnabled:false},"actual fields show two pending changes and unavailable toolchain before generation");
            var zuijin=File.ReadAllText(Path.Combine(output,"recent-stm32-ui.json"));
            ClickButton(window,"另存为…");
            Wait(()=>window.OwnedWindows.Any(x=>Find(x,"Stm32SavePath")!=null),"actual Save As opened with a pending draft");
            var lingcun=window.OwnedWindows.Single(x=>Find(x,"Stm32SavePath")!=null);
            ClickButton(lingcun,"取消");Pump();
            Check(Moxing().Name=="PreviewGenSafety"&&Mingcheng().Text=="DraftNotApplied"&&Hash(original)==originalHash&&
                zuijin==File.ReadAllText(Path.Combine(output,"recent-stm32-ui.json")),"cancelled Save As keeps edits only in draft and writes neither source nor history");
            string jujuemulu=Path.Combine(output,"unsupported-no-output");
            var jujue=(Task<bool>)generate.Invoke(window,[jujuemulu,false])!;
            Wait(()=>jujue.IsCompleted,"unsupported generation completed");
            Check(!jujue.Result&&!Directory.Exists(jujuemulu)&&Moxing().Name=="PreviewGenSafety"&&Moxing().Toolchain=="CMake"&&
                zuijin==File.ReadAllText(Path.Combine(output,"recent-stm32-ui.json")),"unsupported generation creates no output, no history and no half-applied settings");
            ClickButton(window,"工具");ClickButton(window,"工程管理");
            Check(Mingcheng().Text=="DraftNotApplied"&&Equals(Gongjulian().SelectedItem,"EWARM"),"pending fields preserved across navigation without model mutation");
            ClickButton(window,"撤回草稿");
            Check(Mingcheng().Text=="PreviewGenSafety"&&Equals(Gongjulian().SelectedItem,"CMake")&&Zhaiyao().Text!.Contains("没有待应用"),"discard restores the actual saved values");
            Mingcheng().Text="RealDraftProject";((CheckBox)Find(window,"Stm32ManagementSplit")!).IsChecked=true;Pump();
            Check(Zhaiyao().Text!.Contains("CMakeLists.txt")&&Zhaiyao().Text!.Contains("按文件拆分")&&Zhaiyao().Text!.Contains("引用本机固件包"),
                "preview predicts concrete generator entry, split layout and portability impact");
            ClickButton(window,"工具");
            string xiangmuMulu=Path.Combine(output,"draft-applied-to-generation");
            var shengcheng=(Task<bool>)generate.Invoke(window,[xiangmuMulu,false])!;
            Wait(()=>shengcheng.IsCompleted,"generate edits straight from another page",TimeSpan.FromSeconds(55));
            string kuaizhao=Path.Combine(xiangmuMulu,"RealDraftProject.stmx");
            Check(shengcheng.Result&&File.Exists(kuaizhao)&&!File.Exists(Path.Combine(xiangmuMulu,"PreviewGenSafety.stmx"))&&File.Exists(Path.Combine(xiangmuMulu,"Core/Src/gpio.c")),
                "actual generator consumes pending name and split setting without a separate Apply");
            var luopan=Stm32OfficialProjectStore.Load(kuaizhao);
            Check(luopan.Name=="RealDraftProject"&&luopan.SplitPeripheralFiles&&
                Stm32IocDocument.ActivePins(luopan.VerifiedIoc).Values.Contains("GPIO_Output")&&Hash(original)==originalHash,
                "new snapshot contains requested layout and original pin config; source not overwritten");
            Check(lishi.Read().First().Path==kuaizhao,"only fresh generated snapshot promoted to latest");
            ClickButton(window,"工程管理");
            Mingcheng().Text="SavedWithDraft";Gongjulian().SelectedItem="EWARM";Pump();
            var baocun=(Task<bool>)type.GetMethod("SaveProjectAsAsync",f)!.Invoke(window,[false,false])!;
            Wait(()=>baocun.IsCompleted,"save pending fields");
            var yicun=Stm32OfficialProjectStore.Load(original);
            Check(baocun.Result&&yicun.Toolchain=="EWARM"&&yicun.Name=="SavedWithDraft"&&lishi.Read().First().Path==original,
                "saving retains unsupported generation toolchain and draft name without substitution; history points to saved document");
            var opened=(Window)Activator.CreateInstance(type,db,own)!;currentWindow=opened;opened.Show();
            try
            {
                Wait(()=>type.GetProperty("IsVerified",f)?.GetValue(opened)is true,"generated snapshot opened");
                Check(type.GetField("projectFile",f)?.GetValue(opened)is null&&Equals(type.GetField("previewOriginalFile",f)?.GetValue(opened),own),"opened generated snapshot requires Save As, no manifest overwrite");
            }
            finally{type.GetField("dirty",f)?.SetValue(opened,false);opened.Close();Pump();}
        }
        finally{type.GetField("dirty",f)?.SetValue(window,false);window.Close();Pump();}
    }
}
