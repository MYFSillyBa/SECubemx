namespace ESP32CubeMX.Core;

public sealed record PeripheralResourceUsage(string Instance,string Dma,string Interrupt,string Detail);

public static class ResourceAllocation
{
    public static (int Tx,int Rx,int MaximumPairs) GdmaDemand(ProjectConfig project)
    {
        var soc=HardwareDatabase.Get(project.Target);
        int max=soc.Count("GDMA_NUM_GROUPS_MAX")*soc.Count("GDMA_PAIRS_PER_GROUP_MAX"),tx=0,rx=0;
        if(!soc.Supports("GDMA"))return (0,0,0);
        foreach(var p in ConfigValidator.EffectivePeripherals(project))
        {
            int N(string key,int fallback=0)=>ConfigValidator.Number(p,key,fallback);
            switch(p.Kind)
            {
                case "UART" when N("DmaMode")>0:tx++;rx++;break;
                case "SPI" when N("Dma",1)==1:tx++;rx++;break;
                case "ADC" when N("Continuous")==1:rx++;break;
                case "RMTTX" when N("Dma")==1:tx++;break;
                case "RMTRX" when N("Dma")==1:rx++;break;
                case "I2S":if(N("Direction")!=1)tx++;if(N("Direction")!=0)rx++;break;
                case "PARLIO":tx++;break;
            }
        }
        return (tx,rx,max);
    }

    public static IReadOnlyList<PeripheralResourceUsage> Describe(ProjectConfig project)
    {
        var shiyongLiang=new List<PeripheralResourceUsage>();
        int gpioShuliang=project.Pins.Count(p=>p.Function=="GPIO_Interrupt");
        if(gpioShuliang>0)shiyongLiang.Add(new("GPIO","—",Priority(project.GpioInterruptPriority),$"{gpioShuliang} 个引脚，共享 GPIO ISR 服务"));
        foreach(var peizhi in ConfigValidator.EffectivePeripherals(project))
        {
            int N(string parameter,int fallback=0)=>ConfigValidator.Number(peizhi,parameter,fallback);
            string zhijieCunchuqiFangwen="—",xiangqing="";
            string zhongduanQingqiu=peizhi.Kind is "LEDC" or "DAC" or "ULP" or "LP_UART" or "LP_I2C"?"—":peizhi.Parameters.ContainsKey("InterruptPriority")||PeripheralCatalog.Definitions.GetValueOrDefault(peizhi.Kind)?.Parameters.Any(p=>p.Key=="InterruptPriority")==true?Priority(N("InterruptPriority")):"驱动管理";
            switch(peizhi.Kind)
            {
                case "UART" when N("DmaMode")>0:
                    zhijieCunchuqiFangwen=N("DmaMode") switch {1=>"UHCI TX",2=>"UHCI RX",_=>"UHCI TX / RX"};
                    xiangqing=$"驱动分配 1 对通道 · TX {N("DmaMaxTransmit",4096)} B / RX {N("DmaReceiveMemory",8192)} B";
                    zhongduanQingqiu="UHCI 驱动分配";break;
                case "UART":
                    xiangqing=$"FIFO 缓冲 TX {N("TxBuffer")} B / RX {N("RxBuffer",1024)} B";break;
                case "SPI" when N("Dma",1)==1:zhijieCunchuqiFangwen="TX / RX 自动";xiangqing=$"最大传输 {N("TransferSize",4096)} B";break;
                case "ADC" when N("Continuous")==1:zhijieCunchuqiFangwen="RX";xiangqing=$"数据池 {N("PoolBytes",4096)} B / 帧 {N("FrameBytes",256)} B";break;
                case "RMTTX" when N("Dma")==1:zhijieCunchuqiFangwen="TX";break;
                case "RMTRX" when N("Dma")==1:zhijieCunchuqiFangwen="RX";break;
                case "I2S":zhijieCunchuqiFangwen=N("Direction") switch {0=>"TX",1=>"RX",_=>"TX / RX"};xiangqing=$"{N("DmaDescriptors",6)} 个描述符 × {N("DmaFrames",240)} 帧";break;
                case "SDIO":zhijieCunchuqiFangwen="TX / RX";xiangqing=$"{N("BufferCount",4)} × {N("BufferSize",256)} B 接收缓冲";break;
                case "PARLIO":zhijieCunchuqiFangwen="TX";xiangqing=$"最大传输 {N("TransferSize",4096)} B";break;
                case "Camera" or "MIPI_CSI":zhijieCunchuqiFangwen="RX 驱动管理";break;
                case "LCD" or "MIPI_DSI":zhijieCunchuqiFangwen="TX 驱动管理";break;
                case "Ethernet" or "SDMMC" or "USB" or "USBDevice" or "PPA" or "JpegDecode" or "JpegEncode" or "H264":zhijieCunchuqiFangwen="专用驱动管理";break;
            }
            shiyongLiang.Add(new(peizhi.Instance,zhijieCunchuqiFangwen,zhongduanQingqiu,xiangqing));
        }
        return shiyongLiang;
    }

    private static string Priority(int value)=>value==0?"自动":$"Level {value}";
}
