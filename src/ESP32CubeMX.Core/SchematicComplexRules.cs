using System.Text.RegularExpressions;

namespace ESP32CubeMX.Core;

public static partial class SchematicRecognizer
{
    private static void RecognizeRs485(SchematicSnapshot snapshot,Dictionary<int,ConnectedPin> connected,
        Dictionary<string,List<(SchematicComponent Component,SchematicPin Pin)>> nets,Dictionary<int,SchematicProposal> pins,
        List<SchematicProposal> proposals,ChipDefinition chip,string target,HashSet<string> used,List<string> warnings,
        Action<string,string,string,string,string,SchematicConfidence> addPeripheral,
        Func<ConnectedPin,string,SchematicConfidence,string,string,bool,bool,bool> addPin)
    {
        foreach(var zujian in snapshot.Components.Where(c=>Regex.IsMatch(ComponentText(c),
            @"MAX(?:348[3-9]|485|487)|SP(?:348[1-9]|485)|SN65HVD(?:0[6789]|1[0-9]{1,2}|3[0-9]{2})|SN75176|ADM(?:485|348[1-9])|RS[\s-]?485",RegexOptions.IgnoreCase)))
        {
            var duandianJi=connected.Values.Where(p=>!pins.ContainsKey(p.Gpio)).SelectMany(p=>Trace(p.Net,nets)
                .Where(e=>e.Component.Reference==zujian.Reference).Select(e=>(Pin:p,Endpoint:e))).ToArray();
            ConnectedPin? Get(params string[] roles)
            {
                var pipeiJieguoJi=duandianJi.Where(e=>roles.Contains(Normalize(e.Endpoint.Pin.Name))).Select(e=>e.Pin).DistinctBy(p=>p.Gpio).ToArray();
                return pipeiJieguoJi.Length==1?pipeiJieguoJi[0]:null;
            }
            var fasongXinhao=Get("DI","D","TXD");var jieshouXinhao=Get("RO","R","RXD");
            if(fasongXinhao is null||jieshouXinhao is null||fasongXinhao.Gpio==jieshouXinhao.Gpio)continue;
            // A single direction line may drive DE and active-low RE. A fixed low RE is also valid.
            var de=Get("DE","DRIVERENABLE");var re=Get("RE","RECEIVERENABLE");
            bool receiverAlwaysOn=zujian.Pins.Any(p=>(Normalize(p.Name) is "RE" or "RECEIVERENABLE")&&p.Net is not null&&IsGroundNet(p.Net));
            string zhengju=$"{zujian.Reference} RS-485 收发器：{fasongXinhao.Net} → DI，{jieshouXinhao.Net} ← RO";
            if(!cstjuart(fasongXinhao,jieshouXinhao,null,SchematicConfidence.Confirmed,zhengju,warnings,pins,chip,target,used,addPeripheral,addPin))continue;
            string shili=pins[fasongXinhao.Gpio].Function.Split('_')[0];
            var waishe=proposals.First(p=>p.IsPeripheral&&p.Instance==shili);
            if(de is not null&&de.Gpio!=fasongXinhao.Gpio&&de.Gpio!=jieshouXinhao.Gpio&&(re?.Gpio==de.Gpio||receiverAlwaysOn)&&de.Definition.Functions.Contains(shili+"_RTS"))
            {
                if(addPin(de,shili+"_RTS",SchematicConfidence.Confirmed,$"{zujian.Reference}.DE 及接收使能连接 {de.Net}","RS-485 半双工方向控制，由 UART RTS 管理。",false,false))
                {waishe.Parameters["Rs485"]="1";waishe.Detail+=" 已识别半双工方向控制。";}
            }
            else
            {
                if(de is not null&&!pins.ContainsKey(de.Gpio))addPin(de,"GPIO_Output",SchematicConfidence.Confirmed,$"{zujian.Reference}.DE 与 {de.Net} 相连","发送驱动使能，初始化为禁用（低电平）。",false,false);
                if(re is not null&&!pins.ContainsKey(re.Gpio))addPin(re,"GPIO_Output",SchematicConfidence.Confirmed,$"{zujian.Reference}.~RE 与 {re.Net} 相连","接收使能输入，默认低电平。",false,false);
            }
        }
    }

    private static void RecognizeControlSignals(string target,Dictionary<int,ConnectedPin> connected,
        Dictionary<string,List<(SchematicComponent Component,SchematicPin Pin)>> nets,Dictionary<int,SchematicProposal> pins,List<SchematicProposal> proposals,
        HashSet<string> used,Action<string,string,string,string,string,SchematicConfidence> addPeripheral,
        Func<ConnectedPin,string,SchematicConfidence,string,string,bool,bool,bool> addPin)
    {
        foreach(var cp in connected.Values.Where(p=>!pins.ContainsKey(p.Gpio)))
        {
            var duandianJi=Trace(cp.Net,nets).ToArray();
            var analog=duandianJi.FirstOrDefault(e=>Regex.IsMatch(ComponentText(e.Component),@"NTC|THERMISTOR|热敏电阻|光敏电阻|LDR\b|POTENTIOMETER|电位器",RegexOptions.IgnoreCase)&&
                (Regex.IsMatch(Normalize(e.Pin.Name),@"^(?:W|WIPER|2)$")||e.Component.Pins.Count==2));
            string? moshuZhuanhuan=cp.Definition.Functions.FirstOrDefault(f=>f.StartsWith("ADC",StringComparison.Ordinal));
            var waibuXiang=ExternalPull(cp,nets);
            if(analog is not null&&moshuZhuanhuan is not null&&(waibuXiang.Up||waibuXiang.Down||analog.Component.Pins.Count>=3))
            {
                string shili=moshuZhuanhuan.Split('_')[0];
                if(PeripheralCatalog.IsAvailable(target,"ADC",shili))
                {
                    string zhengju=$"{analog.Path}（{analog.Component.Name}），GPIO{cp.Gpio} 支持 {moshuZhuanhuan}";
                    addPeripheral("ADC",shili,$"{shili} 模拟采样","检测到电阻式传感器或电位器，采样参数需按量程确认。",zhengju,SchematicConfidence.Probable);
                    addPin(cp,moshuZhuanhuan,SchematicConfidence.Probable,zhengju,"建议 ADC 采样，确认传感器实际用途和电压范围。",false,false);
                    continue;
                }
            }

            // Named device interrupt/reset/enable pins establish the direction independently of generic net names.
            var shuru=duandianJi.FirstOrDefault(e=>Regex.IsMatch(Normalize(e.Pin.Name),@"^(?:INT[0-9]?|IRQ[0-9]?|DRDY|DATARDY|ALERT|BUSY|FAULT|PGOOD|PWRGOOD)N?$")&&
                !sfwkg(e.Component)&&!IsResistor(e.Component));
            if(shuru is not null&&Regex.IsMatch(cp.Net,@"(?:INT|IRQ|DRDY|DATARDY|ALERT|BUSY|FAULT|PGOOD|PWRGOOD)",RegexOptions.IgnoreCase))
            {
                bool activeLow=Regex.IsMatch(cp.Net,@"(?:^~|^/|[_-]N$|[_-]B$|[_-]L$)",RegexOptions.IgnoreCase)||Regex.IsMatch(shuru.Pin.Name,@"(?:^~|^/|#$|_N$)");
                if(activeLow&&waibuXiang.Up&&cp.Definition.Functions.Contains("GPIO_Interrupt"))
                {
                    if(addPin(cp,"GPIO_Interrupt",SchematicConfidence.Confirmed,shuru.Path,"有外部上拉的低有效中断信号，使用下降沿触发。",false,false))pins[cp.Gpio].InterruptMode="Falling";
                }
                else addPin(cp,"GPIO_Input",SchematicConfidence.Probable,shuru.Path,"器件状态/中断输出接 MCU，默认输入；可按器件协议设置触发方式。",false,false);
                continue;
            }
            var shuchu=duandianJi.FirstOrDefault(e=>Regex.IsMatch(Normalize(e.Pin.Name),@"^(?:RST|RESET|RESETN|RSTN|EN|ENABLE|SHDN|SHUTDOWN|STBY|SLEEP|CE|CSN)$")&&
                !sfwkg(e.Component)&&!IsMux(e.Component)&&!IsResistor(e.Component));
            if(shuchu is not null&&Regex.IsMatch(cp.Net,@"(?:RST|RESET|ENABLE|(?:^|[_-])EN(?:$|[_-])|SHDN|STBY|SLEEP)",RegexOptions.IgnoreCase))
            {
                bool? chushiZhi=waibuXiang.Up&&!waibuXiang.Down?true:waibuXiang.Down&&!waibuXiang.Up?false:null;
                if(addPin(cp,"GPIO_Output",SchematicConfidence.Probable,shuchu.Path,"器件控制输入，沿用外部默认电平；请核对使能或复位极性。",false,false)&&chushiZhi.HasValue)pins[cp.Gpio].InitialHigh=chushiZhi.Value;
                continue;
            }
            var menkong=duandianJi.FirstOrDefault(e=>Regex.IsMatch(Normalize(e.Pin.Name),@"^(?:G|GATE|B|BASE)$")&&
                Regex.IsMatch(ComponentText(e.Component),@"MOSFET|NMOS|PMOS|NPN|PNP|晶体管|三极管|2N390[46]|AO340[01]|S80[56]0|S85[05]0",RegexOptions.IgnoreCase));
            if(menkong is not null)
            {
                bool highSide=Regex.IsMatch(ComponentText(menkong.Component),@"PMOS|PNP|2N3906|AO3401|S8550",RegexOptions.IgnoreCase);
                if(addPin(cp,"GPIO_Output",SchematicConfidence.Probable,menkong.Path,"检测到晶体管驱动控制，建议 GPIO 输出；初始电平需核对实际电路。",false,false))pins[cp.Gpio].InitialHigh=waibuXiang.Up&&!waibuXiang.Down||!waibuXiang.Down&&highSide;
            }
        }
    }
}
