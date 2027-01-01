using System.Text;

namespace ESP32CubeMX.Core;

public static class Stm32FirmwarePort
{
    public static string Render(ProjectConfig project,Stm32MigrationResult plan)
    {
        var daima=new StringBuilder("#include \"mx_logic_port.h\"\n#include \"stm32f4xx_hal.h\"\n");
        if(plan.Tasks.Count>0)daima.AppendLine("#include \"FreeRTOS.h\"\n#include \"task.h\"");
        foreach(var bus in plan.Buses.Where(b=>b.Kind is "UART" or "I2C" or "SPI" or "ADC"))
            daima.AppendLine($"extern {bus.Kind}_HandleTypeDef mx_{bus.Target.ToLowerInvariant()};");
        if(plan.Buses.Any(b=>b.Kind=="ADC"))daima.AppendLine("extern HAL_StatusTypeDef board_adc_read(uint32_t channel, uint32_t *value);");
        if(project.BoardDevices.Any(d=>d.Kind is "I2CRegister" or "SPI"))
            daima.AppendLine("""
                static int32_t decode(const uint8_t *data, const mx_logic_register_t *r)
                {
                    uint32_t value=0;
                    for (unsigned i=0; i<r->width; ++i) value=(value<<8)|data[r->big_endian?i:r->width-1u-i];
                    return (int32_t)value;
                }
                static void encode(uint8_t *data,const mx_logic_register_t *r,int32_t value)
                {
                    uint32_t u=(uint32_t)value;
                    for (unsigned i=0;i<r->width;++i) {data[r->big_endian?r->width-1u-i:i]=(uint8_t)u;u>>=8;}
                }
                """);
        if(plan.DmaRoutes.Count>0)daima.AppendLine(plan.Tasks.Count>0?"static void transfer_wait(void) { vTaskDelay(1); }":"static void transfer_wait(void) { HAL_Delay(1); }");
        string Port(string pin)=>"GPIO"+pin[1];
        string Mask(string pin)=>"GPIO_PIN_"+pin[2..];
        string? TargetPin(BoardDeviceConfig device,string role)=>device.Pins.TryGetValue(role,out int n)?plan.Pins.FirstOrDefault(p=>p.SourceGpio==n)?.TargetPin:null;
        string? PinFunction(BoardDeviceConfig device,string role)=>device.Pins.TryGetValue(role,out int n)?plan.Pins.FirstOrDefault(p=>p.SourceGpio==n)?.Function:null;
        static string Level(bool high)=>high?"GPIO_PIN_SET":"GPIO_PIN_RESET";
        int N(Stm32BusMap bus,string key,int fallback)=>bus.Parameters.TryGetValue(key,out string? v)&&int.TryParse(v,out int shuzi)?shuzi:fallback;
        var effective=ConfigValidator.EffectivePeripherals(project);
        string Body(BoardDeviceConfig device,bool read)
        {
            string? yinjiao=TargetPin(device,"Signal");
            var bus=plan.Buses.FirstOrDefault(b=>b.Source==device.BusInstance);
            string biaoshi=bus is null?"":"mx_"+bus.Target.ToLowerInvariant();
            switch(device.Kind)
            {
                case "LED" when !read&&yinjiao is not null:
                    return $"if(reg>=0)return -3; HAL_GPIO_WritePin({Port(yinjiao)}, {Mask(yinjiao)}, (value!=0)?{Level(!device.ActiveLow)}:{Level(device.ActiveLow)}); return 0;";
                case "Button" when read&&yinjiao is not null:
                    return $"if(reg>=0)return -3; *value=HAL_GPIO_ReadPin({Port(yinjiao)}, {Mask(yinjiao)})=={Level(!device.ActiveLow)}; return 0;";
                case "Analog" when read&&PinFunction(device,"Signal") is string moshuZhuanhuan&&moshuZhuanhuan.StartsWith("ADC1_IN"):
                    return $"if(reg>=0)return -3; uint32_t raw; if(board_adc_read(ADC_CHANNEL_{moshuZhuanhuan[7..]}, &raw)!=HAL_OK)return -1; *value=(int32_t)raw; return 0;";
                case "Mux4051":
                    if(read)
                    {
                        string? gongtongXiang=TargetPin(device,"Common"),gongneng=PinFunction(device,"Common");
                        if(gongtongXiang is null)return "return -3;";
                        if(gongneng?.StartsWith("ADC1_IN")==true)return $"if(reg>=0)return -3; uint32_t raw; if(board_adc_read(ADC_CHANNEL_{gongneng[7..]}, &raw)!=HAL_OK)return -1; *value=(int32_t)raw; return 0;";
                        return $"if(reg>=0)return -3; *value=HAL_GPIO_ReadPin({Port(gongtongXiang)}, {Mask(gongtongXiang)}); return 0;";
                    }
                    if(new[]{"S0","S1","S2"}.Any(role=>TargetPin(device,role) is null))return "return -3;";
                    var shuchu=new StringBuilder("if(reg>=0||value<0||value>7)return -3; ");
                    string? enable=TargetPin(device,"Enable");
                    if(enable is not null)shuchu.Append($"HAL_GPIO_WritePin({Port(enable)}, {Mask(enable)}, GPIO_PIN_SET); ");
                    for(int xunhuanSuoyin=0;xunhuanSuoyin<3;xunhuanSuoyin++){string p=TargetPin(device,"S"+xunhuanSuoyin)!;shuchu.Append($"HAL_GPIO_WritePin({Port(p)}, {Mask(p)}, (value&(1<<{xunhuanSuoyin}))?GPIO_PIN_SET:GPIO_PIN_RESET); ");}
                    if(enable is not null)shuchu.Append($"HAL_GPIO_WritePin({Port(enable)}, {Mask(enable)}, GPIO_PIN_RESET); ");
                    return shuchu+"return 0;";
                case "UART" when bus is not null:
                    string direction=read?"RX":"TX",caozuoGuocheng=read?"Receive":"Transmit";
                    if(!bus.Pins.ContainsKey(direction))return "return -3;";
                    bool zhijieCunchuqiFangwen=plan.DmaRoutes.Any(d=>d.Peripheral==bus.Target&&d.Direction==direction);
                    string qianzhui=read?"if(reg>=0)return -3; uint8_t data=0; ":"if(reg>=0||value<0||value>255)return -3; uint8_t data=(uint8_t)value; ";
                    string finish=read?"*value=data; return 0;":"return 0;";
                    if(!zhijieCunchuqiFangwen)return qianzhui+$"HAL_StatusTypeDef e=HAL_UART_{caozuoGuocheng}(&{biaoshi},&data,1,{(read?1:20)}); if(e!=HAL_OK)return e==HAL_TIMEOUT?-2:-1; "+finish;
                    string zhuangtai=read?"RxState":"gState";
                    return qianzhui+$"if(HAL_UART_{caozuoGuocheng}_DMA(&{biaoshi},&data,1)!=HAL_OK)return -3; uint32_t start=HAL_GetTick(); while({biaoshi}.{zhuangtai}!=HAL_UART_STATE_READY){{ if((uint32_t)(HAL_GetTick()-start)>=20u){{ HAL_UART_Abort{caozuoGuocheng}(&{biaoshi}); return -2; }} transfer_wait(); }} if(HAL_UART_GetError(&{biaoshi})!=HAL_UART_ERROR_NONE)return -1; "+finish;
                case "I2CRegister" when bus is not null:
                    var yuanshiXiang=effective.First(p=>p.Instance==device.BusInstance);
                    var ewaiXiang=yuanshiXiang.Devices.FirstOrDefault(d=>d.Name==device.BusDevice);
                    if(ewaiXiang?.TenBitAddress==true)return "return -3;";
                    int dizhi=ewaiXiang?.Address??N(bus,"DeviceAddress",80);
                    return read
                        ?$"if(!r)return -3; uint8_t data[4]; HAL_StatusTypeDef e=HAL_I2C_Mem_Read(&{biaoshi},{dizhi<<1},r->address,I2C_MEMADD_SIZE_8BIT,data,r->width,20); if(e!=HAL_OK)return e==HAL_TIMEOUT?-2:-1; *value=decode(data,r); return 0;"
                        :$"if(!r)return -3; uint8_t data[4]; encode(data,r,value); HAL_StatusTypeDef e=HAL_I2C_Mem_Write(&{biaoshi},{dizhi<<1},r->address,I2C_MEMADD_SIZE_8BIT,data,r->width,20); return e==HAL_OK?0:e==HAL_TIMEOUT?-2:-1;";
                case "SPI" when bus is not null:
                    var spi=effective.First(p=>p.Instance==device.BusInstance);
                    var spiQijian=spi.Devices.FirstOrDefault(d=>d.Name==device.BusDevice);
                    string csKey=spiQijian is null?"CS":"CS"+spiQijian.ChipSelect;
                    if(!bus.Pins.TryGetValue(csKey,out string? cs))return "return -3;";
                    int shizhong=bus.Target=="SPI1"?84000000:42000000,speed=spiQijian?.SpeedHz??N(bus,"ClockHz",1000000),moshi=spiQijian?.Mode??N(bus,"Mode",0);
                    int chushu=new[]{2,4,8,16,32,64,128,256}.FirstOrDefault(n=>shizhong/n<=speed,256);
                    bool spiDma=plan.DmaRoutes.Count(d=>d.Peripheral==bus.Target)==2;
                    string prep=read?"uint8_t tx[5]={0},rx[5]={0}; if(r)tx[0]=r->address|r->read_mask; ":"uint8_t tx[5]={0},rx[5]={0}; if(r){tx[0]=r->address|r->write_mask;encode(tx+1,r,value);}else{if(value<0||value>255)return -3;tx[0]=(uint8_t)value;} ";
                    string cfg=$"if({biaoshi}.Init.BaudRatePrescaler!=SPI_BAUDRATEPRESCALER_{chushu}||{biaoshi}.Init.CLKPolarity!=SPI_POLARITY_{(moshi>=2?"HIGH":"LOW")}||{biaoshi}.Init.CLKPhase!=SPI_PHASE_{(moshi%2==1?"2EDGE":"1EDGE")}){{ {biaoshi}.Init.BaudRatePrescaler=SPI_BAUDRATEPRESCALER_{chushu}; {biaoshi}.Init.CLKPolarity=SPI_POLARITY_{(moshi>=2?"HIGH":"LOW")}; {biaoshi}.Init.CLKPhase=SPI_PHASE_{(moshi%2==1?"2EDGE":"1EDGE")}; if(HAL_SPI_Init(&{biaoshi})!=HAL_OK)return -1; }} ";
                    string select=$"HAL_GPIO_WritePin({Port(cs)}, {Mask(cs)}, GPIO_PIN_RESET); ";
                    string deselect=$"HAL_GPIO_WritePin({Port(cs)}, {Mask(cs)}, GPIO_PIN_SET); ";
                    string transfer=spiDma
                        ?$"HAL_StatusTypeDef e=HAL_SPI_TransmitReceive_DMA(&{biaoshi},tx,rx,r?r->width+1u:1); if(e==HAL_OK){{uint32_t start=HAL_GetTick();while(HAL_SPI_GetState(&{biaoshi})!=HAL_SPI_STATE_READY){{if((uint32_t)(HAL_GetTick()-start)>=20u){{HAL_SPI_Abort(&{biaoshi});e=HAL_TIMEOUT;break;}}transfer_wait();}} if(HAL_SPI_GetError(&{biaoshi})!=HAL_SPI_ERROR_NONE&&e==HAL_OK)e=HAL_ERROR;}} "
                        :$"HAL_StatusTypeDef e=HAL_SPI_TransmitReceive(&{biaoshi},tx,rx,r?r->width+1u:1,20); ";
                    return prep+cfg+select+transfer+deselect+"if(e!=HAL_OK)return e==HAL_TIMEOUT?-2:-1; "+(read?"*value=r?decode(rx+1,r):rx[0]; ":"")+"return 0;";
                default:return "return -3;";
            }
        }
        daima.AppendLine("int mx_port_read(int device,int reg,int32_t *value)\n{\n    if(value==NULL)return -3; const mx_logic_register_t *r=mx_logic_register(reg,device,false); if(reg>=0&&!r)return -3;\n    switch(device){");
        foreach(var device in project.BoardDevices)daima.AppendLine($"    case MX_DEVICE_{device.Name}: {{ {Body(device,true)} }}");
        daima.AppendLine("    default:return -3; }\n}\nint mx_port_write(int device,int reg,int32_t value)\n{\n    (void)value; const mx_logic_register_t *r=mx_logic_register(reg,device,true); if(reg>=0&&!r)return -3;\n    switch(device){");
        foreach(var device in project.BoardDevices)daima.AppendLine($"    case MX_DEVICE_{device.Name}: {{ {Body(device,false)} }}");
        daima.AppendLine("    default:return -3; }\n}");
        return daima.ToString();
    }
}
