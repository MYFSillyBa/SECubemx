using System.Text;
using System.Text.Json;

namespace ESP32CubeMX.Core;

public sealed record Stm32PinMap(int SourceGpio,string TargetPin,string Function,int Alternate,string Label,bool PullUp,bool PullDown,bool InitialHigh,string InterruptMode="Both");
public sealed record Stm32BusMap(string Source,string Target,string Kind,IReadOnlyDictionary<string,string> Pins,Dictionary<string,string> Parameters);
public sealed record Stm32MigrationResult(string Name,IReadOnlyList<Stm32PinMap> Pins,IReadOnlyList<Stm32BusMap> Buses,IReadOnlyList<MigrationMapping> Mappings)
{
    public IReadOnlyList<Stm32DmaRoute> DmaRoutes {get;init;}=[];
    public IReadOnlyList<Stm32TaskMigration> Tasks {get;init;}=[];
    public bool Complete=>Mappings.All(m=>m.State!="待处理");
}

public static class Stm32Migration
{
    public const string Target="STM32F407VG";
    public const string Datasheet="https://www.st.com/resource/en/datasheet/stm32f405vg.pdf";
    private sealed record BusOption(string Name,int Alternate,string[] Signals,string[] Pins);
    private static readonly BusOption[] Uarts=[new("USART1",7,["TX","RX"],["PA9","PA10"]),new("USART2",7,["TX","RX"],["PA2","PA3"]),new("USART3",7,["TX","RX"],["PB10","PB11"])];
    private static readonly BusOption[] I2cs=[new("I2C1",4,["SCL","SDA"],["PB6","PB7"]),new("I2C1",4,["SCL","SDA"],["PB8","PB9"]),new("I2C2",4,["SCL","SDA"],["PB10","PB11"])];
    private static readonly BusOption[] Spis=[new("SPI1",5,["SCLK","MISO","MOSI"],["PA5","PA6","PA7"]),new("SPI2",5,["SCLK","MISO","MOSI"],["PB13","PB14","PB15"]),new("SPI3",6,["SCLK","MISO","MOSI"],["PC10","PC11","PC12"])];
    private static readonly BusOption[] Pwms=[new("TIM2",1,["PWM"],["PA0"]),new("TIM3",2,["PWM"],["PC6"]),new("TIM4",2,["PWM"],["PD12"])];
    private static readonly string[] AdcPins=["PA0","PA1","PA2","PA3","PA4","PA5","PA6","PA7","PB0","PB1","PC0","PC1","PC2","PC3","PC4","PC5"];
    private static readonly string[] Gpios=Enumerable.Range(0,16).Select(i=>"PD"+i).Concat(Enumerable.Range(0,16).Select(i=>"PE"+i))
        .Concat(Enumerable.Range(0,13).Select(i=>"PC"+i)).Concat(Enumerable.Range(0,13).Select(i=>"PA"+i)).Concat(Enumerable.Range(0,16).Where(i=>i is not (3 or 4)).Select(i=>"PB"+i)).ToArray();

    public static Stm32MigrationResult Plan(ProjectConfig project)
    {
        var yinjiaoJi=new List<Stm32PinMap>();var buses=new List<Stm32BusMap>();var mappings=new List<MigrationMapping>();
        var usedPins=new HashSet<string>();var usedBuses=new HashSet<string>();
        void Note(string item,string before,string after,string state,string detail)=>mappings.Add(new(item,before,after,state,detail));
        void Add(PinAssignment source,string pin,string function,int af)
        {
            usedPins.Add(pin);yinjiaoJi.Add(new(source.Pin,pin,function,af,source.Label,source.PullUp,source.PullDown,source.InitialHigh,source.InterruptMode));
            Note("GPIO"+source.Pin,source.Function,pin+" / "+function,"重新布线","STM32F407VG 复用引脚。");
            if(source.Locked)Note("锁定引脚",source.Pin.ToString(),pin,"待处理","跨封装必须重新确认接线。");
        }
        Note("CPU",project.Target+" "+project.CpuFrequencyMHz+" MHz",Target+" 84 MHz","重新配置","内部 HSI 经 PLL 生成 CPU 84 MHz；APB1 42 MHz / APB2 84 MHz。");
        foreach(var waishe in ConfigValidator.EffectivePeripherals(project).Where(p=>p.Kind!="ADC"))
        {
            var xinhaoJi=project.Pins.Where(p=>p.Function.StartsWith(waishe.Instance+"_")).ToArray();
            BusOption[] xuanxiang=waishe.Kind switch{"UART"=>Uarts,"I2C"=>I2cs,"SPI"=>Spis,"LEDC"=>Pwms,_=>[]};
            int N(string key,int fallback)=>ConfigValidator.Number(waishe,key,fallback);
            if(xuanxiang.Length==0||(waishe.Kind is "I2C" or "SPI")&&N("Role",0)!=0||waishe.Kind=="LEDC"&&(N("FrequencyHz",1000)<16||N("FrequencyHz",1000)>1000000))
            {Note("外设",waishe.Instance,"无","待处理","当前 STM32 导出适配不支持该模式。");continue;}
            var yiXuanxiang=xuanxiang.FirstOrDefault(o=>!usedBuses.Contains(o.Name)&&o.Pins.All(p=>!usedPins.Contains(p)));
            if(yiXuanxiang is null){Note("外设",waishe.Instance,"无","待处理","没有空闲兼容的复用组合。");continue;}
            var mapped=new Dictionary<string,string>();
            foreach(var source in xinhaoJi)
            {
                string juese=source.Function[(waishe.Instance.Length+1)..];
                int suoyin=Array.IndexOf(yiXuanxiang.Signals,juese);
                if(suoyin>=0){Add(source,yiXuanxiang.Pins[suoyin],yiXuanxiang.Name+"_"+juese,yiXuanxiang.Alternate);mapped[juese]=yiXuanxiang.Pins[suoyin];}
                else if(waishe.Kind=="SPI"&&juese.StartsWith("CS"))
                {
                    string? gpio=Gpios.FirstOrDefault(p=>!usedPins.Contains(p)&&!yiXuanxiang.Pins.Contains(p));
                    if(gpio is not null){Add(source,gpio,"GPIO_Output",0);mapped[juese]=gpio;continue;}
                    Note("信号",source.Function,"无","待处理","没有可用片选 GPIO。");
                }
                else Note("信号",source.Function,"无","待处理","额外信号需重新适配。");
            }
            if(mapped.Count==0){Note("外设",waishe.Instance,"无","待处理","没有可迁移的实际信号。");continue;}
            usedBuses.Add(yiXuanxiang.Name);buses.Add(new(waishe.Instance,yiXuanxiang.Name,waishe.Kind,mapped,new(waishe.Parameters)));
            Note("外设",waishe.Instance,yiXuanxiang.Name,"已迁移","使用 STM32 HAL 基础驱动。");
            if(N("Rs485",0)>0)Note("RS485",waishe.Instance,yiXuanxiang.Name,"待处理","STM32F407 需要独立方向控制 GPIO。");
            if(waishe.Kind=="SPI")
            {
                int shizhong=yiXuanxiang.Name=="SPI1"?84000000:42000000;
                int chushu=new[]{2,4,8,16,32,64,128,256}.FirstOrDefault(x=>shizhong/x<=N("ClockHz",1000000),256);
                Note("SPI 时钟",N("ClockHz",1000000)+" Hz",shizhong/chushu+" Hz","重新配置","按 APB 来源和合法预分频器重新计算。");
            }
            if(waishe.Kind=="I2C"&&waishe.Devices.Count>0)
            {
                int hezi=Math.Min(N("SpeedHz",100000),waishe.Devices.Min(d=>d.SpeedHz));
                buses[^1].Parameters["SpeedHz"]=hezi.ToString();
                Note("I²C 时钟",N("SpeedHz",100000)+" Hz",hezi+" Hz","重新配置","STM32 总线采用共同支持的最低速率。");
                if(waishe.Devices.Any(d=>d.TenBitAddress))Note("I²C 设备地址","10 位","需适配","待处理","当前跨平台寄存器接口使用 7 位地址。");
            }
            if(N("InterruptPriority",0)>0)Note("中断 "+waishe.Instance,"ESP Level "+N("InterruptPriority",0),"NVIC "+Stm32Resources.IrqPriority(N("InterruptPriority",0)),"重新配置","按 Cortex-M 优先级方向与 RTOS 安全范围适配。");
            if(waishe.Kind=="UART"&&N("DataBits",8)<8)Note("UART 位宽",waishe.Instance,yiXuanxiang.Name,"待处理","F407 不支持所有原 UART 数据位宽。");
        }
        foreach(var source in project.Pins.Where(p=>p.Function.StartsWith("ADC")))
        {
            string? zhaodaoXiang=AdcPins.FirstOrDefault(p=>!usedPins.Contains(p));
            if(zhaodaoXiang is null){Note("ADC",source.Function,"无","待处理","目标 ADC 引脚不足。");continue;}
            Add(source,zhaodaoXiang,"ADC1_IN"+Array.IndexOf(AdcPins,zhaodaoXiang),0);
        }
        foreach(var moshuZhuanhuan in ConfigValidator.EffectivePeripherals(project).Where(p=>p.Kind=="ADC"&&ConfigValidator.Number(p,"Continuous",0)==1))
            Note("ADC 连续 DMA",moshuZhuanhuan.Instance,"ADC1 单次采样","待处理","连续采样率、触发源和 DMA 数据池需要独立适配；当前目标驱动只提供单次读取。");
        if(yinjiaoJi.Any(p=>p.Function.StartsWith("ADC1_IN")))buses.Add(new("ADC","ADC1","ADC",new Dictionary<string,string>(),new()));
        var extiHangjihe=new HashSet<int>();
        foreach(var source in project.Pins.Where(p=>p.Function.StartsWith("GPIO_")).OrderByDescending(p=>p.Function=="GPIO_Interrupt"))
        {
            if(source.Function.StartsWith("GPIO_RTC_")||source.Function=="GPIO_InputOutput"){Note("GPIO"+source.Pin,source.Function,"无","待处理","唤醒或双向 GPIO 需重新适配。");continue;}
            string? gpio=Gpios.FirstOrDefault(p=>!usedPins.Contains(p)&&(source.Function!="GPIO_Interrupt"||!extiHangjihe.Contains(int.Parse(p[2..]))));
            if(gpio is null){Note("GPIO"+source.Pin,source.Function,"无","待处理","目标空闲 GPIO 不足。");continue;}
            Add(source,gpio,source.Function,0);
            if(source.Function=="GPIO_Interrupt"){int hangWenben=int.Parse(gpio[2..]);extiHangjihe.Add(hangWenben);Note("EXTI",$"GPIO{source.Pin}",$"{gpio} / EXTI{hangWenben}","重新配置","独占 EXTI 线路，生成 NVIC 和处理函数。");}
        }
        foreach(var source in project.Pins.Where(p=>DedicatedPinFunctions.IsDedicated(p.Function)))Note("专用引脚",source.Function,"待配置","待处理","目标晶振和 USB 需重新接线。");
        var renwuJi=Stm32Resources.Tasks(project,mappings);
        var zhijieCunchuqiFangwen=Stm32Resources.Allocate(buses,mappings);
        if(project.EnableWifi||project.EnableBluetooth)Note("无线","ESP32 内置","外部模块","待处理","STM32F407VG 无原生无线控制器。");
        if(project.EnablePsram||project.Power.SleepMode!="None"||project.Kconfig.Count>0)Note("系统配置","ESP-IDF 专用","需适配","待处理","存储、电源与 Kconfig 需要独立适配。");
        foreach(var caozuo in project.ApplicationActions)Note("业务动作",caozuo.Name,"可移植业务任务","重新配置","迁移原动作和设备依赖；采样值可通过 mx_logic_variable 读取，目标日志输出由用户扩展。");
        if(project.Firmware is not null||project.ApplicationActions.Count>0)
        {
            foreach(var qijian in project.BoardDevices)
            {
                bool mapped=qijian.Pins.Values.All(n=>yinjiaoJi.Any(p=>p.SourceGpio==n))&&(qijian.BusInstance.Length==0||buses.Any(b=>b.Source==qijian.BusInstance)||qijian.Kind=="Analog"&&buses.Any(b=>b.Kind=="ADC"));
                if(!mapped)Note("业务设备 "+qijian.Name,qijian.Kind,"未迁移","待处理","可移植逻辑需目标端设备接口。");
            }
            Note("可移植业务","ESP 平台无关 C 代码","STM32 同一份 C 代码","已迁移","保留业务逻辑、手册寄存器和仿真场景，重新生成 HAL 设备接口。");
        }
        return new(project.Name+"_stm32",yinjiaoJi,buses,mappings){DmaRoutes=zhijieCunchuqiFangwen,Tasks=renwuJi};
    }

    public static void Export(ProjectConfig source,Stm32MigrationResult plan,string directory)
    {
        source=LegacyBusinessMigration.Convert(source);
        var cuowuJi=FirmwareProgramRules.Validate(source).Where(d=>d.Severity=="错误").ToArray();
        if(cuowuJi.Length>0)throw new InvalidOperationException(string.Join("\n",cuowuJi.Select(d=>d.Message)));
        directory=Path.GetFullPath(directory);Directory.CreateDirectory(directory);
        if(Directory.EnumerateFileSystemEntries(directory).Any())throw new IOException("请为 STM32 迁移选择空目录。");
        ProjectStore.WriteAtomically(Path.Combine(directory,"main.c"),sczcx(source,plan));
        string cmake=CMake;
        if(source.Firmware is not null)
        {
            var portable=PortableFirmwareGenerator.RenderPortable(source);
            foreach(var wenjian in portable)ProjectStore.WriteAtomically(Path.Combine(directory,wenjian.Key),BilingualHeader+wenjian.Value);
            ProjectStore.WriteAtomically(Path.Combine(directory,"mx_logic_port.c"),BilingualHeader+Stm32FirmwarePort.Render(source,plan));
            cmake=cmake.Replace("main.c \"","main.c mx_logic.c mx_logic_port.c "+(portable.ContainsKey("mx_logic_extension.c")?"mx_logic_extension.c ":"")+"\"");
            cmake=cmake.Replace("target_include_directories(mx_stm32.elf PRIVATE ","target_include_directories(mx_stm32.elf PRIVATE \""+ "$" + "{CMAKE_CURRENT_SOURCE_DIR}\" ");
        }
        if(plan.Tasks.Count>0)
        {
            ProjectStore.WriteAtomically(Path.Combine(directory,"FreeRTOSConfig.h"),Stm32RtosGenerator.Config(plan));
            cmake+="\n"+Stm32RtosGenerator.CMake.Replace("@D@","$")+"\n";
        }
        ProjectStore.WriteAtomically(Path.Combine(directory,"CMakeLists.txt"),cmake);
        ProjectStore.WriteAtomically(Path.Combine(directory,"arm-gcc.cmake"),Toolchain);
        ProjectStore.WriteAtomically(Path.Combine(directory,"STM32F407VG_FLASH.ld"),Linker);
        ProjectStore.WriteAtomically(Path.Combine(directory,"migration.json"),JsonSerializer.Serialize(plan,ProjectStore.Json));
        if(source.Firmware is not null)
        {
            var simulation=JsonSerializer.Deserialize<ProjectConfig>(JsonSerializer.Serialize(source,ProjectStore.Json),ProjectStore.Json)!;
            foreach(var zuoye in simulation.Firmware!.Jobs)zuoye.ExecutionUs=(int)Math.Min(10000000,Math.Ceiling((double)zuoye.ExecutionUs*source.CpuFrequencyMHz/84));
            ProjectStore.WriteAtomically(Path.Combine(directory,"firmware-simulation.json"),JsonSerializer.Serialize(FirmwareSimulation.Run(simulation),ProjectStore.Json));
        }
        var baogao=new StringBuilder($"# {plan.Name}\n\n目标 {Target}。资料 {Datasheet}\n\n| 项目 | 来源 | 目标 | 状态 | 说明 |\n|---|---|---|---|---|\n");
        foreach(var m in plan.Mappings)baogao.AppendLine($"| {m.Item.Replace("|","/")} | {m.Source.Replace("|","/")} | {m.Destination.Replace("|","/")} | {m.State} | {m.Detail.Replace("|","/")} |");
        baogao.AppendLine("\n构建命令：cmake -S . -B build -G Ninja -DCMAKE_TOOLCHAIN_FILE=arm-gcc.cmake -DSTM32_CUBE_F4_PATH=<CubeF4目录>"+(plan.Tasks.Count>0?" -DMX_FREERTOS_PATH=<FreeRTOS-Kernel目录>":"")+"\n随后执行 cmake --build build。\n待处理项目需要继续适配。");
        ProjectStore.WriteAtomically(Path.Combine(directory,"migration-report.md"),baogao.ToString());
    }

    private const string BilingualHeader="/* Generated by ESP32CubeMX / 由 ESP32CubeMX 生成 · Portable firmware / 可移植业务固件 */\n";

    private static string sczcx(ProjectConfig source,Stm32MigrationResult plan)
    {
        var shengmingJi=new StringBuilder("#include \"stm32f4xx_hal.h\"\n"+(source.Firmware is not null?"#include \"mx_logic_port.h\"\n":"")+(plan.Tasks.Count>0?"#include \"FreeRTOS.h\"\n#include \"task.h\"\n":"")+"\n/* USER CODE BEGIN Includes */\n/* USER CODE END Includes */\n");
        var init=new StringBuilder();
        string Gpio(string pin)=>"GPIO"+pin[1];
        string Mask(string pin)=>"GPIO_PIN_"+pin[2..];
        foreach(string duankou in plan.Pins.Select(p=>Gpio(p.TargetPin)).Distinct())init.AppendLine($"    __HAL_RCC_{duankou}_CLK_ENABLE();");
        foreach(var yinjiao in plan.Pins)
        {
            bool gpio=yinjiao.Function.StartsWith("GPIO_"),output=yinjiao.Function is "GPIO_Output" or "GPIO_OpenDrain";
            string mingcheng=yinjiao.TargetPin.ToLowerInvariant(),moshi=yinjiao.Function.StartsWith("ADC1_IN")?"GPIO_MODE_ANALOG":yinjiao.Function=="GPIO_Interrupt"?yinjiao.InterruptMode switch{"Rising"=>"GPIO_MODE_IT_RISING","Falling"=>"GPIO_MODE_IT_FALLING",_=>"GPIO_MODE_IT_RISING_FALLING"}:gpio?output?yinjiao.Function=="GPIO_OpenDrain"?"GPIO_MODE_OUTPUT_OD":"GPIO_MODE_OUTPUT_PP":"GPIO_MODE_INPUT":yinjiao.Function.StartsWith("I2C")?"GPIO_MODE_AF_OD":"GPIO_MODE_AF_PP";
            bool chushiZhi=yinjiao.InitialHigh||plan.Buses.Any(b=>b.Kind=="SPI"&&b.Pins.Any(p=>p.Key.StartsWith("CS")&&p.Value==yinjiao.TargetPin));
            if(gpio&&output)init.AppendLine($"    HAL_GPIO_WritePin({Gpio(yinjiao.TargetPin)}, {Mask(yinjiao.TargetPin)}, GPIO_PIN_{(chushiZhi?"SET":"RESET")});");
            init.AppendLine($"    GPIO_InitTypeDef g_{mingcheng} = {{ .Pin={Mask(yinjiao.TargetPin)}, .Mode={moshi}, .Pull={(yinjiao.PullUp?"GPIO_PULLUP":yinjiao.PullDown?"GPIO_PULLDOWN":"GPIO_NOPULL")}, .Speed={(gpio?"GPIO_SPEED_FREQ_LOW":"GPIO_SPEED_FREQ_VERY_HIGH")}, .Alternate={yinjiao.Alternate} }};");
            init.AppendLine($"    HAL_GPIO_Init({Gpio(yinjiao.TargetPin)}, &g_{mingcheng});");
        }
        foreach(var fenzu in plan.Pins.Where(p=>p.Function=="GPIO_Interrupt").GroupBy(p=>{int n=int.Parse(p.TargetPin[2..]);return n<5?"EXTI"+n:n<10?"EXTI9_5":"EXTI15_10";}))
        {
            init.AppendLine($"    HAL_NVIC_SetPriority({fenzu.Key}_IRQn, {Stm32Resources.IrqPriority(source.GpioInterruptPriority)}, 0); HAL_NVIC_EnableIRQ({fenzu.Key}_IRQn);");
            shengmingJi.AppendLine($"void {fenzu.Key}_IRQHandler(void) {{ {string.Join(" ",fenzu.Select(p=>$"HAL_GPIO_EXTI_IRQHandler({Mask(p.TargetPin)});"))} }}");
        }
        foreach(var zongxian in plan.Buses)
        {
            string biaoshi="mx_"+zongxian.Target.ToLowerInvariant();int N(string key,int fallback)=>zongxian.Parameters.TryGetValue(key,out string? zhi)&&int.TryParse(zhi,out int n)?n:fallback;
            init.AppendLine($"    __HAL_RCC_{zongxian.Target}_CLK_ENABLE();");
            switch(zongxian.Kind)
            {
                case "UART":
                    shengmingJi.AppendLine($"UART_HandleTypeDef {biaoshi};");init.AppendLine($"    {biaoshi}.Instance={zongxian.Target};");
                    string jiouJiaoyan=N("Parity",0) switch{1=>"UART_PARITY_EVEN",2=>"UART_PARITY_ODD",_=>"UART_PARITY_NONE"};
                    string zi=N("DataBits",8)+(jiouJiaoyan=="UART_PARITY_NONE"?0:1)>=9?"UART_WORDLENGTH_9B":"UART_WORDLENGTH_8B";
                    init.AppendLine($"    {biaoshi}.Init=(UART_InitTypeDef){{.BaudRate={N("BaudRate",115200)},.WordLength={zi},.StopBits=UART_STOPBITS_{N("StopBits",1)},.Parity={jiouJiaoyan},.Mode=UART_MODE_TX_RX,.HwFlowCtl=UART_HWCONTROL_NONE,.OverSampling=UART_OVERSAMPLING_16}}; if (HAL_UART_Init(&{biaoshi}) != HAL_OK) Error_Handler();");break;
                case "I2C":
                    shengmingJi.AppendLine($"I2C_HandleTypeDef {biaoshi};");init.AppendLine($"    {biaoshi}.Instance={zongxian.Target};");
                    init.AppendLine($"    {biaoshi}.Init=(I2C_InitTypeDef){{.ClockSpeed={N("SpeedHz",100000)},.DutyCycle=I2C_DUTYCYCLE_2,.AddressingMode=I2C_ADDRESSINGMODE_7BIT,.DualAddressMode=I2C_DUALADDRESS_DISABLE,.GeneralCallMode=I2C_GENERALCALL_DISABLE,.NoStretchMode=I2C_NOSTRETCH_DISABLE}}; if (HAL_I2C_Init(&{biaoshi}) != HAL_OK) Error_Handler();");break;
                case "SPI":
                    shengmingJi.AppendLine($"SPI_HandleTypeDef {biaoshi};");init.AppendLine($"    {biaoshi}.Instance={zongxian.Target};");
                    int shizhong=zongxian.Target=="SPI1"?84000000:42000000;int chushu=new[]{2,4,8,16,32,64,128,256}.FirstOrDefault(x=>shizhong/x<=N("ClockHz",1000000),256),moshiShuzi=N("Mode",0);
                    init.AppendLine($"    {biaoshi}.Init=(SPI_InitTypeDef){{.Mode=SPI_MODE_MASTER,.Direction=SPI_DIRECTION_2LINES,.DataSize=SPI_DATASIZE_8BIT,.CLKPolarity=SPI_POLARITY_{(moshiShuzi>=2?"HIGH":"LOW")},.CLKPhase=SPI_PHASE_{(moshiShuzi%2==1?"2EDGE":"1EDGE")},.NSS=SPI_NSS_SOFT,.BaudRatePrescaler=SPI_BAUDRATEPRESCALER_{chushu},.FirstBit=SPI_FIRSTBIT_MSB,.TIMode=SPI_TIMODE_DISABLE,.CRCCalculation=SPI_CRCCALCULATION_DISABLE}}; if (HAL_SPI_Init(&{biaoshi}) != HAL_OK) Error_Handler();");break;
                case "LEDC":
                    shengmingJi.AppendLine($"TIM_HandleTypeDef {biaoshi};");init.AppendLine($"    {biaoshi}.Instance={zongxian.Target};");
                    int zhouqi=Math.Max(1,1000000/N("FrequencyHz",1000))-1;
                    init.AppendLine($"    {biaoshi}.Init=(TIM_Base_InitTypeDef){{.Prescaler=83,.CounterMode=TIM_COUNTERMODE_UP,.Period={zhouqi},.ClockDivision=TIM_CLOCKDIVISION_DIV1}}; if (HAL_TIM_PWM_Init(&{biaoshi}) != HAL_OK) Error_Handler();");
                    init.AppendLine($"    TIM_OC_InitTypeDef oc_{biaoshi}={{.OCMode=TIM_OCMODE_PWM1,.Pulse={(zhouqi+1L)*N("DutyPercent",50)/100},.OCPolarity=TIM_OCPOLARITY_HIGH,.OCFastMode=TIM_OCFAST_DISABLE}}; if (HAL_TIM_PWM_ConfigChannel(&{biaoshi}, &oc_{biaoshi}, TIM_CHANNEL_1) != HAL_OK || HAL_TIM_PWM_Start(&{biaoshi}, TIM_CHANNEL_1) != HAL_OK) Error_Handler();");break;
                case "ADC":
                    shengmingJi.AppendLine("ADC_HandleTypeDef mx_adc1;");init.AppendLine("    mx_adc1.Instance=ADC1;");
                    init.AppendLine("    mx_adc1.Init=(ADC_InitTypeDef){.ClockPrescaler=ADC_CLOCK_SYNC_PCLK_DIV4,.Resolution=ADC_RESOLUTION_12B,.ScanConvMode=DISABLE,.ContinuousConvMode=DISABLE,.ExternalTrigConvEdge=ADC_EXTERNALTRIGCONVEDGE_NONE,.DataAlign=ADC_DATAALIGN_RIGHT,.NbrOfConversion=1,.EOCSelection=ADC_EOC_SINGLE_CONV}; if (HAL_ADC_Init(&mx_adc1) != HAL_OK) Error_Handler();");break;
            }
        }
        Stm32Resources.RenderDma(plan,shengmingJi,init);
        var logic=new StringBuilder();
        var local=new StringBuilder();
        foreach(var caozuo in source.ApplicationActions.Where(a=>a.Kind is "Blink" or "ButtonToLed"))
        {
            var qijian=source.BoardDevices.FirstOrDefault(d=>d.Name==caozuo.Device);
            if(qijian is null||!qijian.Pins.TryGetValue("Signal",out int gpio)||plan.Pins.FirstOrDefault(p=>p.SourceGpio==gpio) is not { } yiyingsheXiang)continue;
            if(caozuo.Kind=="Blink")
            {
                local.AppendLine($"    uint32_t last_{caozuo.Name}=HAL_GetTick();");
                logic.AppendLine($"        if ((uint32_t)(HAL_GetTick() - last_{caozuo.Name}) >= {caozuo.PeriodMs}u) {{ last_{caozuo.Name}=HAL_GetTick(); HAL_GPIO_TogglePin({Gpio(yiyingsheXiang.TargetPin)}, {Mask(yiyingsheXiang.TargetPin)}); }}");
            }
            else
            {
                var output=source.BoardDevices.FirstOrDefault(d=>d.Name==caozuo.OutputDevice);
                if(output is null||!output.Pins.TryGetValue("Signal",out int outPin)||plan.Pins.FirstOrDefault(p=>p.SourceGpio==outPin) is not { } mubiao)continue;
                logic.AppendLine($"        HAL_GPIO_WritePin({Gpio(mubiao.TargetPin)}, {Mask(mubiao.TargetPin)}, (HAL_GPIO_ReadPin({Gpio(yiyingsheXiang.TargetPin)}, {Mask(yiyingsheXiang.TargetPin)}) == GPIO_PIN_{(qijian.ActiveLow?"RESET":"SET")}) ? GPIO_PIN_{(output.ActiveLow?"RESET":"SET")} : GPIO_PIN_{(output.ActiveLow?"SET":"RESET")});");
            }
        }
        shengmingJi.AppendLine("static void Error_Handler(void) { __disable_irq(); for (;;) {} }"+(plan.Tasks.Count==0?"\nvoid SysTick_Handler(void) { HAL_IncTick(); }":""));
        if(plan.Buses.Any(b=>b.Kind=="ADC"))shengmingJi.AppendLine("""
            HAL_StatusTypeDef board_adc_read(uint32_t channel, uint32_t *value)
            {
                if (value == NULL) return HAL_ERROR;
                ADC_ChannelConfTypeDef cfg={.Channel=channel,.Rank=1,.SamplingTime=ADC_SAMPLETIME_56CYCLES};
                if (HAL_ADC_ConfigChannel(&mx_adc1,&cfg)!=HAL_OK || HAL_ADC_Start(&mx_adc1)!=HAL_OK) return HAL_ERROR;
                HAL_StatusTypeDef result=HAL_ADC_PollForConversion(&mx_adc1,20);
                if (result==HAL_OK) *value=HAL_ADC_GetValue(&mx_adc1);
                HAL_ADC_Stop(&mx_adc1); return result;
            }
            """);
        shengmingJi.AppendLine("""
            static void configure_clock(void)
            {
                __HAL_RCC_PWR_CLK_ENABLE();
                __HAL_PWR_VOLTAGESCALING_CONFIG(PWR_REGULATOR_VOLTAGE_SCALE2);
                RCC_OscInitTypeDef osc = {.OscillatorType=RCC_OSCILLATORTYPE_HSI,.HSIState=RCC_HSI_ON,
                    .HSICalibrationValue=RCC_HSICALIBRATION_DEFAULT,.PLL={.PLLState=RCC_PLL_ON,.PLLSource=RCC_PLLSOURCE_HSI,.PLLM=16,.PLLN=336,.PLLP=RCC_PLLP_DIV4,.PLLQ=7}};
                if (HAL_RCC_OscConfig(&osc)!=HAL_OK) Error_Handler();
                RCC_ClkInitTypeDef clocks={.ClockType=RCC_CLOCKTYPE_SYSCLK|RCC_CLOCKTYPE_HCLK|RCC_CLOCKTYPE_PCLK1|RCC_CLOCKTYPE_PCLK2,
                    .SYSCLKSource=RCC_SYSCLKSOURCE_PLLCLK,.AHBCLKDivider=RCC_SYSCLK_DIV1,.APB1CLKDivider=RCC_HCLK_DIV2,.APB2CLKDivider=RCC_HCLK_DIV1};
                if (HAL_RCC_ClockConfig(&clocks,FLASH_LATENCY_2)!=HAL_OK) Error_Handler();
            }
            """);
        string zhuti=logic+(source.Firmware is null?"":"        mx_logic_poll(HAL_GetTick());\n");
        if(plan.Tasks.Count>0)return BilingualHeader+shengmingJi+Stm32RtosGenerator.Render(plan,local.ToString(),zhuti,init.ToString(),source.Firmware is not null);
        return BilingualHeader+shengmingJi+
            "\nint main(void)\n{\n    HAL_Init(); configure_clock();\n"+init+local+(source.Firmware is null?"":"    mx_logic_reset();\n")+
            "\n    /* USER CODE BEGIN BeforeLoop */\n    /* USER CODE END BeforeLoop */\n    for (;;) {\n"+zhuti+
            "        /* USER CODE BEGIN Application */\n        /* USER CODE END Application */\n        HAL_Delay(1);\n    }\n}\n";
    }

    private const string Toolchain="""
        set(CMAKE_SYSTEM_NAME Generic)
        set(CMAKE_SYSTEM_PROCESSOR arm)
        set(CMAKE_TRY_COMPILE_TARGET_TYPE STATIC_LIBRARY)
        set(CMAKE_C_COMPILER arm-none-eabi-gcc)
        set(CMAKE_ASM_COMPILER arm-none-eabi-gcc)
        """;
    private const string CMake="""
        cmake_minimum_required(VERSION 3.20)
        project(mx_stm32 LANGUAGES C ASM)
        if(NOT STM32_CUBE_F4_PATH)
          message(FATAL_ERROR "Set STM32_CUBE_F4_PATH to the official STM32CubeF4 firmware package.")
        endif()
        set(CMSIS "${STM32_CUBE_F4_PATH}/Drivers/CMSIS")
        set(DEVICE "${CMSIS}/Device/ST/STM32F4xx")
        set(HAL "${STM32_CUBE_F4_PATH}/Drivers/STM32F4xx_HAL_Driver")
        configure_file("${HAL}/Inc/stm32f4xx_hal_conf_template.h" "${CMAKE_CURRENT_BINARY_DIR}/stm32f4xx_hal_conf.h" COPYONLY)
        set(HAL_MODULES hal hal_cortex hal_rcc hal_rcc_ex hal_gpio hal_dma hal_dma_ex hal_uart hal_i2c hal_spi hal_adc hal_adc_ex hal_tim hal_tim_ex hal_pwr hal_pwr_ex hal_flash hal_flash_ex)
        set(HAL_SOURCES "")
        foreach(module IN LISTS HAL_MODULES)
          list(APPEND HAL_SOURCES "${HAL}/Src/stm32f4xx_${module}.c")
        endforeach()
        add_executable(mx_stm32.elf main.c "${DEVICE}/Source/Templates/system_stm32f4xx.c" "${DEVICE}/Source/Templates/gcc/startup_stm32f407xx.s" ${HAL_SOURCES})
        target_include_directories(mx_stm32.elf PRIVATE "${CMAKE_CURRENT_BINARY_DIR}" "${HAL}/Inc" "${CMSIS}/Include" "${DEVICE}/Include")
        target_compile_definitions(mx_stm32.elf PRIVATE USE_HAL_DRIVER STM32F407xx)
        target_compile_options(mx_stm32.elf PRIVATE -mcpu=cortex-m4 -mthumb -mfpu=fpv4-sp-d16 -mfloat-abi=hard -ffunction-sections -fdata-sections -Os)
        target_link_options(mx_stm32.elf PRIVATE -mcpu=cortex-m4 -mthumb -mfpu=fpv4-sp-d16 -mfloat-abi=hard --specs=nano.specs --specs=nosys.specs -Wl,--gc-sections "-T${CMAKE_CURRENT_SOURCE_DIR}/STM32F407VG_FLASH.ld" "-Wl,-Map=${CMAKE_CURRENT_BINARY_DIR}/mx_stm32.map")
        find_program(ARM_OBJCOPY arm-none-eabi-objcopy REQUIRED)
        add_custom_command(TARGET mx_stm32.elf POST_BUILD COMMAND "${ARM_OBJCOPY}" -O binary "$<TARGET_FILE:mx_stm32.elf>" "${CMAKE_CURRENT_BINARY_DIR}/mx_stm32.bin")
        """;
    private const string Linker="""
        ENTRY(Reset_Handler)
        MEMORY {
          FLASH (rx) : ORIGIN = 0x08000000, LENGTH = 1024K
          RAM (xrw) : ORIGIN = 0x20000000, LENGTH = 128K
        }
        _estack = ORIGIN(RAM) + LENGTH(RAM);
        SECTIONS {
          .isr_vector : { . = ALIGN(4); KEEP(*(.isr_vector)); . = ALIGN(4); } > FLASH
          .text : { . = ALIGN(4); *(.text .text*) *(.rodata .rodata*) KEEP(*(.init)) KEEP(*(.fini)) . = ALIGN(4); _etext = .; } > FLASH
          .ARM.extab : { *(.ARM.extab* .gnu.linkonce.armextab.*) } > FLASH
          .ARM.exidx : { __exidx_start = .; *(.ARM.exidx*) __exidx_end = .; } > FLASH
          .preinit_array : { PROVIDE_HIDDEN(__preinit_array_start = .); KEEP(*(.preinit_array*)) PROVIDE_HIDDEN(__preinit_array_end = .); } > FLASH
          .init_array : { PROVIDE_HIDDEN(__init_array_start = .); KEEP(*(SORT(.init_array.*))) KEEP(*(.init_array*)) PROVIDE_HIDDEN(__init_array_end = .); } > FLASH
          .fini_array : { PROVIDE_HIDDEN(__fini_array_start = .); KEEP(*(SORT(.fini_array.*))) KEEP(*(.fini_array*)) PROVIDE_HIDDEN(__fini_array_end = .); } > FLASH
          _sidata = LOADADDR(.data);
          .data : { . = ALIGN(4); _sdata = .; *(.data .data*) . = ALIGN(4); _edata = .; } > RAM AT > FLASH
          .bss (NOLOAD) : { . = ALIGN(4); _sbss = .; __bss_start__ = .; *(.bss .bss*) *(COMMON) . = ALIGN(4); _ebss = .; __bss_end__ = .; } > RAM
          ._user_heap_stack (NOLOAD) : { . = ALIGN(8); PROVIDE(end = .); PROVIDE(_end = .); . += 0x800; . += 0x1000; . = ALIGN(8); } > RAM
        }
        """;
}
