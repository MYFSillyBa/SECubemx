using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace ESP32CubeMX.Core;

public static partial class Stm32NativeProjectGenerator
{
    private static bool IsModern(Spec spec)=>spec.Family is "G0" or "G4" or "L4";

    // Independently gate modern targets before any general (legacy-family)
    // peripheral/DMA/IRQ renderer can run. This also remains necessary as
    // the other family renderers gain new capabilities.
    private static void CheckModernScope(Spec spec,Stm32OfficialProject project,IReadOnlyDictionary<string,string> ioc)
    {
        if(project.Toolchain!="CMake")
            throw Bad($"Modern {spec.Family} native generation is currently validated for CMake/GCC only.");
        if(project.Actions.Any(a=>a.Kind is Stm32OfficialActionKind.DmaAdd or Stm32OfficialActionKind.DmaDelete
            or Stm32OfficialActionKind.DmaFlow or Stm32OfficialActionKind.DmaParameter
            or Stm32OfficialActionKind.NvicEnable or Stm32OfficialActionKind.NvicDisable
            or Stm32OfficialActionKind.NvicPriorityGroup or Stm32OfficialActionKind.NvicPriority
            or Stm32OfficialActionKind.NvicSubpriority or Stm32OfficialActionKind.NvicHandler
            or Stm32OfficialActionKind.NvicFreeRtos))
            throw Bad($"Modern {spec.Family} native generation cannot emit customized DMA or NVIC actions.");
        var permitted=new HashSet<string>(["RCC","PWR","SYS","DEBUG","GPIO","NVIC","USART1","SPI1"],Eq);
        bool shifoujuyouSpiYinjiaojihe=ioc.Any(k=>k.Key.EndsWith(".Signal",StringComparison.Ordinal)&&k.Value.StartsWith("SPI1_",StringComparison.Ordinal));
        foreach(var moshi in project.ConfirmedPeripheralModes??new(Eq))
            if((moshi.Value?.Length??0)>0&&(!permitted.Contains(moshi.Key)||
                moshi.Key=="USART1"&&moshi.Value!.Any(x=>x!="Asynchronous") ||
                moshi.Key=="SPI1"&&moshi.Value!.Any(x=>x!="Full_Duplex_Master")))
                throw Bad($"Modern {spec.Family} native generation has not implemented {moshi.Key}: only basic GPIO, asynchronous USART1 and full-duplex SPI1 master are supported.");
        foreach(var (jian,zhi) in ioc)
        {
            if(Regex.IsMatch(jian,@"^Mcu\.IP[0-9]+$",RegexOptions.CultureInvariant)&&!permitted.Contains(zhi))
                throw Bad($"Modern {spec.Family} native generation cannot emit peripheral '{zhi}'.");
            if((jian.StartsWith("Dma.",StringComparison.OrdinalIgnoreCase)||
                jian.StartsWith("DMA.",StringComparison.OrdinalIgnoreCase))&&zhi is not ("" or "0"))
                throw Bad($"Modern {spec.Family} native generation cannot emit DMA.");
            if(jian.StartsWith("NVIC.",StringComparison.OrdinalIgnoreCase)&&jian.EndsWith("_IRQn",StringComparison.OrdinalIgnoreCase))
            {
                string zhongduanQingqiu=jian[5..^5];var zuchengBufen=zhi.Split(':');
                if(zhongduanQingqiu=="SysTick")continue;
                if(zhongduanQingqiu is not ("NonMaskableInt" or "HardFault" or "MemoryManagement" or "BusFault" or "UsageFault" or "SVCall" or "DebugMonitor" or "PendSV"))
                {
                    if(zuchengBufen[0].Equals("true",StringComparison.OrdinalIgnoreCase))
                        throw Bad($"Modern {spec.Family} native generation cannot emit IRQ {zhongduanQingqiu}.");
                    continue;
                }
                if(zuchengBufen.Length<3||!zuchengBufen[0].Equals("true",StringComparison.OrdinalIgnoreCase)||zuchengBufen[1]!="0"||zuchengBufen[2]!="0")
                    throw Bad($"Modern {spec.Family} native generation cannot emit custom core IRQ {zhongduanQingqiu}.");
            }
            if(spec.Family=="G0" && (jian is "SYS.Pin_Remapping_9_11" or "SYS.Pin_Remapping_10_12") &&
                zhi is not ("" or "__NULL"))
                throw Bad($"G071 reset-map pin profile cannot emit {jian}={zhi}.");
            if(jian.StartsWith("SPI1.",StringComparison.Ordinal)&&shifoujuyouSpiYinjiaojihe)continue; // field/mode checks in ReadSpi
            if(Regex.IsMatch(jian,@"^(ADC[0-9]*|SPI[0-9]+|I2C[0-9]+|TIM[0-9]+|FDCAN[0-9]+)\.",RegexOptions.CultureInvariant)&&!string.IsNullOrWhiteSpace(zhi))
                throw Bad($"Modern {spec.Family} native generation cannot emit '{jian}'.");
        }
    }
    // Reset kernel-clock topology from the corresponding official RCC device XML
    // and CMSIS/HAL. Explicit alternative kernel selections are not inferred from frequency.
    private static void CheckModernUartClock(Spec spec,IReadOnlyDictionary<string,string> v,string inst)
    {
        if(inst is not ("USART1" or "USART2" or "USART3" or "UART4" or "UART5"))
            throw Bad($"Modern-family {inst} has no verified UART clock profile.");
        var zongxian=spec.Family!="G0"&&inst=="USART1"?"PCLK2":"PCLK1";
        var shijiZhi=Read(v,"RCC."+inst+"CLockSelection");
        if(shijiZhi is not null && shijiZhi!=$"RCC_{inst}CLKSOURCE_{zongxian}")
            throw Bad($"Non-default {inst} kernel clock '{shijiZhi}' needs an additional renderer.");
    }

    // First independent modern-family clock profile: nominal reset HSI/MSI and
    // confirmed bus dividers. More PLL, external oscillators and auxiliary clock
    // outputs require validated family-specific generation, not a generic guess.
    private static ClockPlan ReadModernClock(Spec spec,IReadOnlyDictionary<string,string> v)
    {
        bool g0=spec.Family=="G0",l4=spec.Family=="L4";
        string? field(params string[] keys)=>Read(v,keys.Select(k=>"RCC."+k).ToArray());
        string nominal=l4?"RCC_SYSCLKSOURCE_MSI":"RCC_SYSCLKSOURCE_HSI";
        string laiyuan=field("SYSCLKSource")??nominal;
        if(laiyuan!=nominal)
            throw Bad($"Native {spec.Family} clock rendering currently supports {nominal}, not '{laiyuan}'.");
        void yqmr(string key,params string[] accepted)
        {
            var zhi=field(key);
            if(zhi is not null&&!accepted.Contains(zhi,StringComparer.Ordinal))
                throw Bad($"Modern clock option RCC.{key}={zhi} is not implemented.");
        }
        yqmr("PWR_Regulator_Voltage_Scale","PWR_REGULATOR_VOLTAGE_SCALE1");
        yqmr("HSEState","RCC_HSE_OFF");
        yqmr("LSEState","RCC_LSE_OFF");
        yqmr("LSIState","RCC_LSI_OFF");
        yqmr("HSI48State","RCC_HSI48_OFF");
        yqmr("PLLState","RCC_PLL_OFF","RCC_PLL_NONE");
        yqmr("HSIState",l4?"RCC_HSI_OFF":"RCC_HSI_ON");
        if(l4)yqmr("MSIState","RCC_MSI_ON");
        foreach(var key in new[]{"PLLUsed","PLL2Used","PLL3Used","PLLSAI1Used","PLLSAI2Used","MCO1Enable","MCO2Enable",
            "EnableLSERTC","EnableHSERTCDevisor","EnableExtClockForI2S","I2SEnable"})
            yqmr(key,"false","False","0","DISABLE","Disabled");
        yqmr("Cortex_Div","SYSTICK_CLKSOURCE_HCLK");
        foreach(var key in new[]{"PWR.VoltageScale","PWR.VOS","PWR.VoltageScaling","PWR.RegulatorVoltageScale"})
            if(Read(v,key) is string suofang && suofang is not ("PWR_REGULATOR_VOLTAGE_SCALE1" or "1" or "VOS1"))
                throw Bad($"Unsupported modern-family voltage scaling '{suofang}'.");
        if(Read(v,"PWR.IPParameters") is string pwr &&
            pwr.Split(',',StringSplitOptions.RemoveEmptyEntries|StringSplitOptions.TrimEntries)
            .Any(k=>k is not ("VoltageScale" or "VOS" or "VoltageScaling" or "RegulatorVoltageScale")))
            throw Bad("Modern-family PWR parameter needs an additional renderer.");
        if(v.ContainsKey("RCC.RTCClockSelection")&&field("RTCClockSelection") is not (null or "RCC_RTCCLKSOURCE_NO_CLK"))
            throw Bad("Explicit RTC clock is not implemented by modern-family generation.");
        if(Read(v,"RCC.HSI_VALUE") is string hsi && hsi!="16000000")
            throw Bad("Modern-family HSI nominal frequency must be 16 MHz.");
        int vddMv=3300;
        if(Read(v,"PCC.Vdd") is string supply)
        {
            if(!double.TryParse(supply,NumberStyles.Float,CultureInfo.InvariantCulture,out var voltage)||voltage<2.7||voltage>3.6)
                throw Bad("Modern profile supports only 2.7 to 3.6 V supply.");
            vddMv=(int)Math.Round(voltage*1000);
        }
        int Div(string key,int fallback,params int[] allowed)
        {
            string? s=field(key);if(s is null)return fallback;
            var m=Regex.Match(s,@"^(?:[A-Z0-9_]*DIV)?([0-9]+)$",RegexOptions.CultureInvariant);
            if(!m.Success||!int.TryParse(m.Groups[1].Value,NumberStyles.None,CultureInfo.InvariantCulture,out int n)||!allowed.Contains(n))
                throw Bad($"Unsupported RCC.{key}={s}.");
            return n;
        }
        int hsiDiv=g0?Div("HSISYSCLKDivider",1,1,2,4,8,16,32,64,128):1;
        if(!g0)yqmr("HSISYSCLKDivider","RCC_HSI_DIV1","1");
        if(l4)yqmr("MSIClockRange","RCC_MSIRANGE_6","6");
        var ahb=Div("AHBCLKDivider",1,1,2,4,8,16,64,128,256,512);
        var apb1=Div("APB1CLKDivider",1,1,2,4,8,16);
        var apb2=g0?apb1:Div("APB2CLKDivider",1,1,2,4,8,16);
        if(g0)yqmr("APB2CLKDivider","RCC_HCLK_DIV1","1");
        long sys=l4?4_000_000:16_000_000/hsiDiv,hclk=sys/ahb,p1=hclk/apb1,p2=hclk/apb2;
        void Match(long actual,params string[] keys)
        {
            var yuanshiZhi=field(keys);
            if(yuanshiZhi is null||!double.TryParse(yuanshiZhi,NumberStyles.Float,CultureInfo.InvariantCulture,out double n)||!double.IsFinite(n)||Math.Abs(n-actual)>1)
                throw Bad($"Missing/mismatched modern clock readback {keys[0]}={yuanshiZhi}, rendered {actual} Hz.");
        }
        Match(sys,"SYSCLKFreq_VALUE","SYSCLKFreq_Value");
        Match(hclk,"HCLKFreq_Value","AHBFreq_Value");
        Match(p1,g0?"APBFreq_Value":"APB1Freq_Value");
        if(!g0)Match(p2,"APB2Freq_Value");
        yqmr("FLatency","FLASH_LATENCY_0","0");
        int tick=g0?3:15;
        if(g0&&Read(v,"NVIC.PriorityGroup") is not null)
            throw Bad("Cortex-M0+ has no NVIC priority grouping.");
        if(Read(v,"NVIC.SysTick_IRQn") is string zhongduanQingqiu)
        {
            var zuchengBufen=zhongduanQingqiu.Split(':');
            if(zuchengBufen.Length<3||!Eq.Equals(zuchengBufen[0],"true")||!int.TryParse(zuchengBufen[1],out int youxianji)||youxianji<0||youxianji>tick||zuchengBufen[2]!="0")
                throw Bad("Unsupported modern SysTick priority.");
            tick=youxianji;
        }
        var sb=new StringBuilder();
        sb.AppendLine("void SystemClock_Config(void)\n{\n  RCC_OscInitTypeDef osc = {0};\n  RCC_ClkInitTypeDef clk = {0};");
        sb.AppendLine("  __HAL_RCC_PWR_CLK_ENABLE();\n  if (HAL_PWREx_ControlVoltageScaling(PWR_REGULATOR_VOLTAGE_SCALE1) != HAL_OK) Error_Handler();");
        if(l4)
        {
            yqmr("MSICalibrationValue","RCC_MSICALIBRATION_DEFAULT","0");
            sb.AppendLine("  osc.OscillatorType = RCC_OSCILLATORTYPE_MSI;\n  osc.MSIState = RCC_MSI_ON;\n  osc.MSIClockRange = RCC_MSIRANGE_6;\n  osc.MSICalibrationValue = RCC_MSICALIBRATION_DEFAULT;");
        }
        else
        {
            yqmr("HSICalibrationValue","RCC_HSICALIBRATION_DEFAULT","64");
            sb.AppendLine("  osc.OscillatorType = RCC_OSCILLATORTYPE_HSI;\n  osc.HSIState = RCC_HSI_ON;\n  osc.HSICalibrationValue = RCC_HSICALIBRATION_DEFAULT;");
            if(g0)sb.AppendLine($"  osc.HSIDiv = RCC_HSI_DIV{hsiDiv};");
        }
        sb.AppendLine("  osc.PLL.PLLState = RCC_PLL_NONE;\n  if (HAL_RCC_OscConfig(&osc) != HAL_OK) Error_Handler();");
        sb.AppendLine("  clk.ClockType = RCC_CLOCKTYPE_SYSCLK | RCC_CLOCKTYPE_HCLK | RCC_CLOCKTYPE_PCLK1"+(g0?";":" | RCC_CLOCKTYPE_PCLK2;"));
        sb.AppendLine($"  clk.AHBCLKDivider = RCC_SYSCLK_DIV{ahb};\n  clk.APB1CLKDivider = RCC_HCLK_DIV{apb1};");
        if(!g0)sb.AppendLine($"  clk.APB2CLKDivider = RCC_HCLK_DIV{apb2};");
        sb.AppendLine($"  clk.SYSCLKSource = {laiyuan};\n  if (HAL_RCC_ClockConfig(&clk, FLASH_LATENCY_0) != HAL_OK) Error_Handler();");
        sb.AppendLine("  /* USER CODE BEGIN SystemClock */\n  /* USER CODE END SystemClock */\n}");
        long hse=dqzs(v,1_000_000,50_000_000,8_000_000,"RCC.HSE_VALUE");
        long lse=dqzs(v,1,1_000_000,32768,"RCC.LSE_VALUE");
        long lsi=dqzs(v,1,100_000,32000,"RCC.LSI_VALUE");
        int hseTimeout=dqzs(v,1,60000,100,"RCC.HSE_Timout","RCC.HSETimeout");
        int lseTimeout=dqzs(v,1,120000,5000,"RCC.LSE_Timout","RCC.LSETimeout");
        return new(sb.ToString(),hse,lse,sys,hclk,p1,p2,tick,lsi,hseTimeout,lseTimeout,vddMv,p1,0);
    }
}
