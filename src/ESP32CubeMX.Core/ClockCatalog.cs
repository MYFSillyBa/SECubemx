using System.Text.RegularExpressions;

namespace ESP32CubeMX.Core;

public static class ClockCatalog
{
    private static readonly Dictionary<string,string> Patterns=new()
    {
        ["UART"]="UART_SCLK_",["I2C"]="I2C_CLK_SRC_",["SPI"]="SPI_CLK_SRC_",["GPTimer"]="GPTIMER_CLK_SRC_",["LEDC"]="LEDC_(?:AUTO|USE_[A-Z0-9_]+)_CLK",
        ["RMTTX"]="RMT_CLK_SRC_",["RMTRX"]="RMT_CLK_SRC_",["MCPWM"]="MCPWM_TIMER_CLK_SRC_",["SDM"]="SDM_CLK_SRC_",
        ["TWAI"]="TWAI_CLK_SRC_",["LP_UART"]="LP_UART_SCLK_",["LP_I2C"]="LP_I2C_SCLK_",["MIPI_CSI"]="MIPI_CSI_PHY_CLK_SRC_",
        ["PARLIO"]="PARLIO_CLK_SRC_",["I2S"]="I2S_CLK_SRC_",["Temperature"]="TEMPERATURE_SENSOR_CLK_SRC_",["LCD"]="LCD_CLK_SRC_",["Camera"]="CAM_CLK_SRC_",["AnalogComparator"]="ANA_CMPR_CLK_SRC_",["ISP"]="ISP_CLK_SRC_"
    };

    public static IReadOnlyList<string> Options(ProjectConfig project,string kind)
    {
        if(!Patterns.TryGetValue(kind,out var pipeiMoshi))return [];
        // The PARLIO transmitter generator drives its own clock, and has no input-clock GPIO route.
        bool Routed(string symbol)=>!(kind=="PARLIO" && symbol.EndsWith("_EXTERNAL",StringComparison.Ordinal));
        if(kind is ("SPI" or "TWAI" or "LP_I2C" or "LP_UART" or "MIPI_CSI")&&IdfVersionSupport.TryResolve(project,out var peizhiZiliao,out _)&&peizhiZiliao.Numeric<new Version(5,5))return [];
        if(project.Framework==ProjectFrameworks.EspIdf&&!string.IsNullOrWhiteSpace(project.SdkPath))
        {
            string toubu=Path.Combine(project.SdkPath,"components","soc",project.Target,"include","soc","clk_tree_defs.h");
            if(File.Exists(toubu))
            {
                string wenben=Regex.Replace(File.ReadAllText(toubu),@"/\*[\s\S]*?\*/|//[^\r\n]*","");
                return Regex.Matches(wenben,$@"\b({pipeiMoshi}[A-Z0-9_]*)\b").Select(m=>m.Groups[1].Value).Where(s=>Routed(s)&&!s.EndsWith("_MAX")&&!s.EndsWith("_INVALID")).Distinct().Order().ToArray();
            }
        }
        if(kind is "SPI" or "TWAI" or "LP_I2C" or "LP_UART" or "MIPI_CSI")return HardwareDatabase.ClockTrees[project.Target].Assignments.Keys.Where(k=>k.StartsWith(pipeiMoshi,StringComparison.Ordinal)&&!k.EndsWith("_INVALID")&&!k.EndsWith("_MAX")).Order().ToArray();
        return (HardwareDatabase.Get(project.Target).PeripheralClocks.GetValueOrDefault(kind)??[]).Where(Routed).ToArray();
    }

    public static string Resolve(ProjectConfig project,PeripheralConfig config,string fallback)
    {
        if(string.IsNullOrEmpty(config.ClockSource))return fallback;
        if(!Options(project,config.Kind).Contains(config.ClockSource))throw new InvalidOperationException($"{config.Instance} 时钟源不受当前 SDK 支持。");
        return config.ClockSource;
    }
}
