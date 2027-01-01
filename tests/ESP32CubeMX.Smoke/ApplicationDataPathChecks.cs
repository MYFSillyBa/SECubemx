using System.Reflection;
using System.Text.Json;
using ESP32CubeMX.Core;
using ESP32CubeMX.Updater;

internal static class ApplicationDataPathChecks
{
    public static int Run(string output)
    {
        int checks=0;
        void Check(bool ok,string label)
        {
            if(!ok)throw new InvalidOperationException("FAIL: "+label);
            Console.WriteLine("PASS: "+label);
            checks++;
        }
        static string StaticPath(Type type,string property) =>
            (string)type.GetProperty(property,BindingFlags.NonPublic|BindingFlags.Static)!.GetValue(null)!;

        // Do not read or write the live settings or credentials. Only compare paths.
        string local=Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        string legacy=Path.Combine(local,"ESP32CubeMX");
        Check(ProductIdentity.DataDirectoryName=="ESP32CubeMX"&&ProductIdentity.DataHome==legacy,
            "legacy application data root remains compatible");
        Check(StaticPath(typeof(AppSettings),"FilePath")==Path.Combine(legacy,"settings.json"),
            "remembered SDK settings retain previous location");
        Check(StaticPath(typeof(AiSettingsStore),"SettingsPath")==Path.Combine(legacy,"ai-settings.json"),
            "encrypted AI credential store retains previous location");
        Check(StaticPath(typeof(DatasheetLibrary),"DefaultCache")==Path.Combine(legacy,"datasheets"),
            "datasheet cache retains previous location");
        Check(EspIdfInstaller.EimCliCachePath==Path.Combine(legacy,"tools",$"eim-cli-{EspIdfInstaller.EimVersion}.exe"),
            "installer tool cache retains previous versioned path");
        Check(ProductIdentity.UpdatesHome==Path.Combine(legacy,"Updates")&&
              StaticPath(typeof(UpdateManager),"DefaultDataDirectory")==ProductIdentity.UpdatesHome,
            "desktop and standalone updater share identical legacy cache root");

        string isolated=Path.Combine(output,"app-data-paths");
        Directory.CreateDirectory(isolated);
        string customCache=Path.Combine(isolated,"datasheet-override");
        var cacheFile=(string)typeof(DatasheetLibrary).GetMethod("CacheFile",BindingFlags.NonPublic|BindingFlags.Static)!
            .Invoke(null,new object[]{new string('a',64),customCache})!;
        Check(cacheFile==Path.Combine(customCache,new string('a',64)+".json"),"explicit datasheet cache still takes priority");

        string updateOverride=Path.Combine(isolated,"update-override");
        Directory.CreateDirectory(updateOverride);
        string state=Path.Combine(updateOverride,"state.json");
        File.WriteAllText(state,"{\"StartupCheckEnabled\":false}");
        using(var manager=new UpdateManager(new Version(1,6,4),updateOverride))
        {
            Check(!manager.StartupCheckEnabled,"standalone updater reads old state from explicit cache");
            manager.StartupCheckEnabled=true;
        }
        using(var json=JsonDocument.Parse(File.ReadAllText(state)))
            Check(json.RootElement.GetProperty("StartupCheckEnabled").GetBoolean(),
                "standalone updater writes state only in explicit cache");

        // Environment override is process-local, restored immediately. Package constructors
        // only resolve these paths; they do not enumerate or alter the live repository.
        static string Root(Stm32SupportPackageManager manager) =>
            (string)typeof(Stm32SupportPackageManager).GetField("root",BindingFlags.NonPublic|BindingFlags.Instance)!
                .GetValue(manager)!;
        const string variable="SECUBEMX_SUPPORT_PACKAGES_PATH";
        string? previous=Environment.GetEnvironmentVariable(variable);
        string envRoot=Path.Combine(isolated,"env-support");
        string explicitRoot=Path.Combine(isolated,"explicit-support");
        try
        {
            Environment.SetEnvironmentVariable(variable,null);
            Check(Root(new Stm32SupportPackageManager())==Path.GetFullPath(Path.Combine(local,"SECubemx","SupportPackages")),
                "managed STM32 packages keep separate historical root");
            Environment.SetEnvironmentVariable(variable,envRoot);
            Check(Root(new Stm32SupportPackageManager())==Path.GetFullPath(envRoot),"existing support-package environment override retained");
            Check(Root(new Stm32SupportPackageManager(explicitRoot))==Path.GetFullPath(explicitRoot),
                "explicit support-package root wins over environment");
        }
        finally{Environment.SetEnvironmentVariable(variable,previous);}
        return checks;
    }
}
