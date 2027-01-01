using ESP32CubeMX.Core;
namespace ESP32CubeMX.Desktop;

// The extension groups files for the picker; it never determines which engine parses them.
internal static class Stm32ProjectRouting
{
    public static Stm32ProjectFormat Detect(string path)
    {
        var format=Stm32ProjectFileFormat.Detect(path);
        if(format==Stm32ProjectFormat.Unknown||ProjectFileTypes.HasExtension(path,ProjectFileTypes.Hal2Legacy)&&format!=Stm32ProjectFormat.Hal2)
            throw new InvalidDataException("无法识别此 STM32 工程格式或版本，原文件未修改。");
        return format;
    }
    public static bool IsIoc(string path)=>ProjectFileTypes.HasExtension(path,ProjectFileTypes.Ioc);

    public static Stm32ProjectFormat Resolve(string path) =>
        IsIoc(path)?Stm32ProjectFormat.Official:Detect(path);

    // A legacy .ioc-named official JSON project was historically accepted. Retain
    // this behavior; a non-IOC file that is no longer valid JSON may not fall back to the IOC parser.
    public static (Stm32OfficialProject Project,bool IsOfficialJson) LoadOfficial(string path,Stm32OfficialDatabase database)
    {
        if(Stm32OfficialProjectStore.IsOfficialProject(path))
            return (Stm32OfficialProjectStore.Load(path),true);
        if(IsIoc(path))
            return (Stm32OfficialProjectStore.ImportIoc(path,database),false);
        throw new InvalidDataException("仅支持 .stmx（格式 2）或 .ioc 文件。");
    }
}
