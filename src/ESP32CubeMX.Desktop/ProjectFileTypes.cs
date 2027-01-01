using Avalonia.Platform.Storage;

namespace ESP32CubeMX.Desktop;

// Extensions describe the picker choices and serialization destinations. STM32 JSON
// files with the shared .stmx extension still route by their contents.
internal static class ProjectFileTypes
{
    internal const string Esp = ".espmx";
    internal const string Stm32 = ".stmx";
    internal const string Ioc = ".ioc";
    internal const string Hal2Legacy = ".stm2mx";
    private static readonly string[] Stm32Extensions = [Stm32,Ioc,Hal2Legacy];

    internal static bool HasExtension(string? path,string extension) =>
        string.Equals(Path.GetExtension(path),extension,StringComparison.OrdinalIgnoreCase);
    internal static bool IsStm32(string? path) =>
        Stm32Extensions.Any(extension=>HasExtension(path,extension));

    private static FilePickerFileType Filter(string name,params string[] extensions) =>
        new(name){Patterns=extensions.Select(extension=>"*"+extension).ToArray()};

    internal static FilePickerOpenOptions OpenEsp() => new()
    {
        Title="打开工程配置",FileTypeFilter=[Filter("SECubemx 工程",Esp)]
    };

    internal static FilePickerOpenOptions OpenStm32() => new()
    {
        Title="打开 STM32 工程",FileTypeFilter=[Filter("STM32 工程",Stm32Extensions)]
    };

    internal static FilePickerSaveOptions SaveEsp(string title,string name,bool includeFilter=true) => new()
    {
        Title=title,SuggestedFileName=name+Esp,DefaultExtension=Esp[1..],
        FileTypeChoices=includeFilter?[Filter("SECubemx 工程",Esp)]:null
    };

    internal static FilePickerSaveOptions SaveStm32(string name,string suffix) => new()
    {
        Title="选择工程保存位置",SuggestedFileName=name+suffix,DefaultExtension=suffix[1..],
        FileTypeChoices=[Filter(suffix==Ioc?"STM32CubeMX 配置":"SECubemx 工程",suffix)]
    };
}
