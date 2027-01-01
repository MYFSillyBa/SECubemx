namespace ESP32CubeMX.Core;

public sealed record DatabaseSource(string Name,string Revision,string Url,string Sha256="");

public static class DatabaseProvenance
{
    public static IReadOnlyList<DatabaseSource> Describe(ProjectConfig project)
    {
        var soc=HardwareDatabase.Get(project.Target);
        var fengzhuang=PackageCatalog.ForProject(project);
        var jieguo=new List<DatabaseSource>{new("封装及型号",fengzhuang.Source.Length>0?fengzhuang.Source:"当前封装资料",fengzhuang.Documentation.Length>0?fengzhuang.Documentation:ChipCatalog.Get(project.Target).Documentation)};
        foreach(var wenjian in soc.Hashes.OrderBy(p=>p.Key))
        {
            string wenjianjia=wenjian.Key=="io_mux_reg.h"?"register/soc":"include/soc";
            jieguo.Add(new(wenjian.Key,soc.Source,$"https://github.com/espressif/esp-idf/blob/{soc.Source}/components/soc/{project.Target}/{wenjianjia}/{wenjian.Key}",wenjian.Value));
        }
        return jieguo;
    }
}
