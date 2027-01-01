using ESP32CubeMX.Core;

internal static class EspConfigurationRulesChecks
{
    public static void Run(Action<bool,string> check)
    {
        ProjectConfig New()=>new(){Target="esp32s3",Framework=ProjectFrameworks.PlatformIO,Name="object_test"};
        var p=New();
        bool Valid(RtosObjectConfig item)
        {
            var errors=new List<string>();
            SystemConfiguration.ValidateRtosObject(p,item,errors.Add);
            return errors.Count==0;
        }
        var item=new RtosObjectConfig{Name="config",Length=0,ItemSize=0,InitialCount=-1};
        foreach(string kind in new[]{"Mutex","RecursiveMutex","EventGroup","Timer"})
        {
            item.Kind=kind;
            check(Valid(item),kind+" ignores inactive queue/semaphore parameters");
        }
        item.Kind="BinarySemaphore";item.InitialCount=1;
        check(Valid(item),"binary semaphore consumes only valid initial count");
        item.InitialCount=2;check(!Valid(item),"binary semaphore rejects initial count >1");
        item.Kind="CountingSemaphore";item.Length=5;item.InitialCount=5;
        check(Valid(item),"counting semaphore accepts maximum initial count, ignores item size");
        item.InitialCount=6;check(!Valid(item),"counting semaphore rejects initial count above maximum");
        item.Kind="Queue";item.Length=2;item.ItemSize=4;item.InitialCount=-1;
        check(Valid(item),"queue ignores inactive semaphore count");
        item.ItemSize=0;check(!Valid(item),"queue rejects zero item size");
        item.Kind="Timer";item.PeriodMs=10;p.Kconfig["CONFIG_FREERTOS_HZ"]="10";
        check(!Valid(item),"timer below one tick refused");
        item.PeriodMs=100;check(Valid(item),"one tick timer accepted");
        p.Kconfig["CONFIG_FREERTOS_HZ"]="1001";check(!Valid(item),"SDK tick range respected");
        p.Kconfig["CONFIG_FREERTOS_HZ"]="1000";item.PeriodMs=100000000;p.RtosObjects.Add(item);
        check(!ConfigValidator.Validate(p).Any(d=>d.Severity=="\u9519\u8bef"),"long valid timer passes full project validation");
        string generated=ProjectGenerator.Render(p)["components/esp32mx_config/esp32mx.c"];
        check(generated.Contains("((uint64_t)100000000 * configTICK_RATE_HZ) / 1000ULL")&&!generated.Contains("pdMS_TO_TICKS(100000000)"),
            "timer uses wide intermediate; 100000000 ms at 1000 Hz would overflow a uint32 multiply");
        p.RtosObjects.Add(new(){Name="event_check",Kind="EventGroup"});
        var files=ProjectGenerator.Render(p);
        foreach(string filename in new[]{"components/esp32mx_config/include/esp32mx.h","components/esp32mx_config/esp32mx.c"})
        {
            string code=files[filename];
            int foundation=code.IndexOf("#include \"freertos/FreeRTOS.h\"",StringComparison.Ordinal);
            int group=code.IndexOf("#include \"freertos/event_groups.h\"",StringComparison.Ordinal);
            int timer=code.IndexOf("#include \"freertos/timers.h\"",StringComparison.Ordinal);
            check(foundation>=0&&group>foundation&&timer>foundation,"FreeRTOS foundation header precedes dependent headers in "+filename);
        }
        check(SystemConfiguration.IsValidComponentDependency("espressif/mqtt",">=1.0, <2.0"),"existing legal range expression retained");
        check(SystemConfiguration.IsValidComponentDependency("espressif/mqtt","*"),"wildcard retained");
        foreach(var (name,version) in new (string?,string?)[]{("espressif/mqtt\n","*"),("espressif/mqtt","*\n"),("espressif/mqtt"," "),("espressif/mqtt",""),("badname","*"),("espressif/mqtt","bad@version"),(null,"*"),("espressif/mqtt",null)})
            check(!SystemConfiguration.IsValidComponentDependency(name,version),"component rejects malformed name/version input");
    }
}
