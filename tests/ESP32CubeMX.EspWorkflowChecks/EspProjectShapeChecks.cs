using ESP32CubeMX.Core;
internal static class EspProjectShapeChecks
{
    internal static void Run(Action<bool,string> check)
    {
        var dir=Path.Combine(Path.GetTempPath(),"secubemx-shape-"+Guid.NewGuid().ToString("N"));Directory.CreateDirectory(dir);
        var file=Path.Combine(dir,"input.espmx");
        ProjectConfig Read(string json){File.WriteAllText(file,json);return ProjectStore.Load(file);}
        foreach(var (input,path) in new[]{
            ("""{"pins":null}""","$.Pins"),("""{"Pins":[null]}""","$.Pins[0]"),
            ("""{"Pins":[{"Function":null}]}""","$.Pins[0].Function"),
            ("""{"Peripherals":[{"Parameters":null}]}""","$.Peripherals[0].Parameters"),
            ("""{"Peripherals":[{"Devices":[null]}]}""","$.Peripherals[0].Devices[0]"),
            ("""{"Kconfig":{"CONFIG_FREERTOS_HZ":null}}""","$.Kconfig"),
            ("""{"Power":null}""","$.Power"),("""{"Wireless":null}""","$.Wireless"),
            ("""{"Verification":{"HardwareTests":[null]}}""","$.Verification.HardwareTests[0]"),
            ("""{"Firmware":{"Jobs":[{"Steps":[{"Then":[null]}]}]}}""","$.Firmware.Jobs[0].Steps[0].Then[0]"),
            ("""{"SchematicSync":{"Baseline":[null]}}""","$.SchematicSync.Baseline[0]"),
            ("""{"Datasheets":[{"Facts":[{"Kind":"feature","Name":"name","Value":"1","Page":1}]}]}""","$.Datasheets[0].Facts[0].Evidence"),
            ("""{"Pins":[{"Pin":"four"}]}""","$.Pins[0].Pin")})
        {
            bool ok=false;try{Read(input);}catch(InvalidDataException e){ok=e.Message.Contains(path,StringComparison.OrdinalIgnoreCase);}catch{ }
            check(ok,"invalid project reports field "+path);
        }
        var legacy=Read("""{"Framework":null,"Firmware":null,"SchematicSync":null,"UnknownFutureField":{"items":[null]}}""");
        check(legacy.Framework==ProjectFrameworks.EspIdf&&legacy.Firmware is null&&legacy.SchematicSync is null&&legacy.Pins.Count==0,"legacy omissions and nullable optionals remain readable");
        check(Read("""{"CpuFrequencyMHz":123}""").CpuFrequencyMHz==123,"structurally valid editable configuration is not rejected on load");
        File.Delete(file);Directory.Delete(dir,false);
    }
}
