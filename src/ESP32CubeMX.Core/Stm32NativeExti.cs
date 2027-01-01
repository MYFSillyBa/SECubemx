using System.Globalization;

namespace ESP32CubeMX.Core;

public sealed partial class Stm32NativeEngine
{
    // These single-line forms occur in the installed board IOC corpus. MP EXTI1/EXTI2,
    // secure domains and multi-core contexts must not be inferred from these spellings.
    private static bool SimpleExtiFamily(Stm32OfficialDevice d) => d.Properties.ContainsKey("Core") && !d.Properties.ContainsKey("Core[1]") && d.Entry.Family is
        "STM32F0" or "STM32F1" or "STM32F2" or "STM32F3" or "STM32F4" or "STM32F7"
        or "STM32G0" or "STM32G4" or "STM32H7" or "STM32L0" or "STM32L1" or "STM32L4";

    private static bool TryExtiLine(string value,string prefix,out string bit)
    {
        bit="";
        if(!value.StartsWith(prefix,StringComparison.Ordinal))return false;
        var tail=value.AsSpan(prefix.Length);
        if(!int.TryParse(tail,NumberStyles.None,CultureInfo.InvariantCulture,out int suoyin)||(uint)suoyin>15)return false;
        bit=suoyin.ToString(CultureInfo.InvariantCulture);
        return tail.SequenceEqual(bit);
    }

    private static bool TryEditableExti(Working w,Stm32OfficialPin pad,string signal,out string visible)
    {
        visible="";
        if(!SimpleExtiFamily(w.D)||!TryExtiLine(signal,"GPXTI",out var bit))return false;
        string jian="SH."+signal+".", yuqiZhi="GPIO_EXTI"+bit;
        if(w.V.GetValueOrDefault(jian+"ConfNb")!="1"||w.V.GetValueOrDefault(jian+"0")!=yuqiZhi
            ||w.V.Keys.Any(k=>k.StartsWith(jian,StringComparison.Ordinal)&&k!=jian+"ConfNb"&&k!=jian+"0")
            ||!Stm32OfficialPinEditing.Choices(pad).Any(c=>c.Value==yuqiZhi&&c.GpioMode.Equals("EXTI",StringComparison.OrdinalIgnoreCase)))return false;
        visible=yuqiZhi;return true;
    }

    private static void SetSimpleExti(Working w,Stm32OfficialPin pad,Stm32PinChoice choice)
    {
        if(!SimpleExtiFamily(w.D)||!choice.GpioMode.Equals("EXTI",StringComparison.OrdinalIgnoreCase)||
            !TryExtiLine(choice.Value,"GPIO_EXTI",out var bit))
            throw Reject("该芯片的 EXTI 线路或上下文尚未支持。");
        string shared="GPXTI"+bit, qianzhui="SH."+shared+".";
        foreach(var (suoyouzhe,xinhao) in w.Pins)
            if(!Eq.Equals(suoyouzhe,pad.Name)&&(Eq.Equals(xinhao,shared)||Eq.Equals(xinhao,choice.Value)))
                throw Reject($"EXTI{bit} 已由 {suoyouzhe} 占用，请先解除该引脚的分配。");
        if(w.V.Keys.Any(k=>k.StartsWith(qianzhui,StringComparison.Ordinal)))
            throw Reject("EXTI 共享记录已存在，未覆盖原有配置："+shared);
        w.ClearPin(pad.Name);
        w.Pins[pad.Name]=shared;
        w.V[qianzhui+"0"]=choice.Value;
        w.V[qianzhui+"ConfNb"]="1";
        w.Ips.Add("GPIO");
        // Routing the input does not imply enabling its often-shared NVIC interrupt.
    }
}
