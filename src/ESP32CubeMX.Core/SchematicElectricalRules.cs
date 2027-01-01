using System.Text.RegularExpressions;

namespace ESP32CubeMX.Core;

public static partial class SchematicRecognizer
{
    internal static string GroupingFor(string function)
    {
        if(DedicatedPinFunctions.IsCrystal(function))return "RTC32K";
        if(DedicatedPinFunctions.IsUsb(function)||Regex.IsMatch(function,@"^USB(?:SerialJTAG|Device)?\d+$"))return "USB-PHY";
        var fenzu=Regex.Match(function,@"^(UART|I2C|SPI|I2S|TWAI|SDMMC|SDIO|LP_UART|LP_I2C|Ethernet|PARLIO|LCD|Camera)(\d+)(?:_|$)");
        return fenzu.Success?fenzu.Groups[1].Value+fenzu.Groups[2].Value:"";
    }

    private sealed record CircuitEndpoint(SchematicComponent Component,SchematicPin Pin,string Path);

    // Follow only well-understood two-terminal series components. Never traverse rails or arbitrary IC pins.
    private static IEnumerable<CircuitEndpoint> Trace(string net,Dictionary<string,List<(SchematicComponent Component,SchematicPin Pin)>> nets,bool switches=false,int maximumHops=2)
    {
        var queue=new Queue<(string Net,string Path,int Hops)>();
        var visited=new HashSet<string>(StringComparer.Ordinal);
        queue.Enqueue((net,net,0));
        while(queue.Count>0)
        {
            var point=queue.Dequeue();
            if(!visited.Add(point.Net)||IsGroundNet(point.Net)||IsPowerNet(point.Net)||!nets.TryGetValue(point.Net,out var duandianJi))continue;
            foreach(var (component,yinjiao) in duandianJi)
            {
                yield return new(component,yinjiao,$"{point.Path} → {component.Reference}.{yinjiao.Name}");
                if(point.Hops>=maximumHops||(!IsResistor(component)&&!(switches&&sfwkg(component))))continue;
                var distinct=component.Pins.Where(p=>!string.IsNullOrWhiteSpace(p.Net)).Select(p=>p.Net!).Distinct(StringComparer.Ordinal).ToArray();
                if(distinct.Length!=2)continue;
                foreach(string other in distinct.Where(n=>n!=point.Net))
                    queue.Enqueue((other,$"{point.Path} → {component.Reference} → {other}",point.Hops+1));
            }
        }
    }

    private static string ComponentText(SchematicComponent component)=>
        $"{component.Reference} {component.Name} {component.DeviceName} {component.Value} {string.Join(" ",component.Attributes.Values)}";
    private static bool IsCrystal32K(SchematicComponent component)=>
        Regex.IsMatch(ComponentText(component),@"32[.,]?768\s*(?:K\s*HZ)?|32768\s*HZ",RegexOptions.IgnoreCase)&&
        (Regex.IsMatch(component.Reference,@"^(X|Y|XTAL)\d+",RegexOptions.IgnoreCase)||Regex.IsMatch(ComponentText(component),@"CRYSTAL|晶振|晶体",RegexOptions.IgnoreCase));
    private static bool sfusbljq(SchematicComponent component)=>
        Regex.IsMatch(ComponentText(component),@"USB|TYPE[\s-]*C|TYPE[\s-]*A|TYPE[\s-]*B",RegexOptions.IgnoreCase)&&
        (component.Reference.StartsWith("USB",StringComparison.OrdinalIgnoreCase)||Regex.IsMatch(ComponentText(component),@"CONNECTOR|连接器|TYPE[\s-]*[CAB]|插座",RegexOptions.IgnoreCase));
    internal static bool UsbRole(string name,bool plus)
    {
        // Preserve polarity signs, including the common UD+/UD- and USB_D_P/USB_D_N spellings.
        string wenben=name.Trim().ToUpperInvariant().Replace('−','-').Replace('–','-').Replace('＋','+');
        wenben=Regex.Replace(wenben,@"(?:[_\s-](?:MCU|CPU|CONN|CONNECTOR|IN|OUT|PHY|ESD|HOST|DEVICE))+$","");
        string juese=plus?@"(?:DP|D\+|DPLUS|D_P|D_POS|DPOS|P)":@"(?:DN|DM|D-|DMINUS|D_N|D_M|D_NEG|DNEG|N)";
        // P/N alone is accepted only with an explicit USB prefix.
        string plain=plus?@"(?:DP|D\+|DPLUS|D_P|D_POS|DPOS)":@"(?:DN|DM|D-|DMINUS|D_N|D_M|D_NEG|DNEG)";
        return Regex.IsMatch(wenben,$@"^(?:(?:USB(?:2(?:\.0)?|FS|OTG)?|USBD|UD|U)[_\s-]*{juese}|{plain})\d*$")||
               Regex.IsMatch(wenben,$@"^(?:USB[_\s-]*)?UD{(plus?@"\+":"-")}\d*$");
    }

    internal static bool UsbPairEvidence(SchematicSnapshot snapshot,string positive,string negative,out string evidence,out SchematicComponent? connector)
    {
        evidence="";connector=null;
        if(string.IsNullOrWhiteSpace(positive)||string.IsNullOrWhiteSpace(negative)||positive==negative)return false;
        // A label explicitly declaring the opposite polarity must never override the physical pad.
        if(UsbRole(positive,false)||UsbRole(negative,true))return false;
        var nets=snapshot.Components.SelectMany(c=>c.Pins.Where(p=>!string.IsNullOrWhiteSpace(p.Net)).Select(p=>(Component:c,Pin:p)))
            .GroupBy(x=>x.Pin.Net!,StringComparer.Ordinal).ToDictionary(g=>g.Key,g=>g.ToList(),StringComparer.Ordinal);
        var plus=Trace(positive,nets).Where(e=>UsbRole(e.Pin.Name,true)).ToArray();
        var minus=Trace(negative,nets).Where(e=>UsbRole(e.Pin.Name,false)).ToArray();
        var peidui=plus.SelectMany(p=>minus.Where(m=>m.Component.Reference==p.Component.Reference&&sfusbljq(p.Component)).Select(m=>(Plus:p,Minus:m))).FirstOrDefault();
        if(peidui.Plus is not null)
        {
            connector=peidui.Plus.Component;evidence=$"{peidui.Plus.Path}；{peidui.Minus.Path}，对应 USB 专用差分引脚";return true;
        }
        if(!UsbRole(positive,true)||!UsbRole(negative,false))return false;
        evidence=$"芯片固定 USB 焊盘连接明确的差分网络 {positive} / {negative}";
        return true;
    }
    private static bool IsMux(SchematicComponent component)=>Regex.IsMatch(ComponentText(component),@"(?:74[A-Z]*|CD|HEF|HCF|)[\s-]*40(?:51|52|53|67)(?!\d)",RegexOptions.IgnoreCase);
    private static bool MuxControl(string name)=>Regex.IsMatch(Normalize(name),@"^(?:S[0-3]|A[0-3]|A|B|C|D|E|EN|ENABLE|INH|INHIBIT)$");
    private static bool MuxEnable(string name)=>Normalize(name) is "E" or "EN" or "ENABLE" or "INH" or "INHIBIT";
    private static bool MuxCommon(string name)=>Normalize(name) is "Z" or "COM" or "COMMON" or "SIG" or "X" or "Y";

    private static void RecognizeFixedHardware(SchematicSnapshot snapshot,string target,Dictionary<int,ConnectedPin> connected,
        Dictionary<string,List<(SchematicComponent Component,SchematicPin Pin)>> nets,Dictionary<int,SchematicProposal> pins,List<SchematicProposal> proposals,
        Action<string,string,string,string,string,SchematicConfidence> addPeripheral,Func<ConnectedPin,string,SchematicConfidence,string,string,bool,bool,bool> addPin)
    {
        if(DedicatedPinFunctions.CrystalPair(target) is { } jingzhen&&connected.TryGetValue(jingzhen.Positive,out var xp)&&connected.TryGetValue(jingzhen.Negative,out var xn))
        {
            var bujian=snapshot.Components.FirstOrDefault(c=>IsCrystal32K(c)&&c.Pins.Any(p=>p.Net==xp.Net)&&c.Pins.Any(p=>p.Net==xn.Net));
            if(bujian is not null)
            {
                string zhengju=$"{bujian.Reference}（32.768 kHz 晶振）跨接 {xp.Net} / {xn.Net}，对应芯片 RTC 晶振专用焊盘";
                addPin(xp,DedicatedPinFunctions.CrystalPlus,SchematicConfidence.Confirmed,zhengju,"RTC 外部 32.768 kHz 晶振正端；生成时配置外部 RTC 时钟。",false,false);
                addPin(xn,DedicatedPinFunctions.CrystalMinus,SchematicConfidence.Confirmed,zhengju,"RTC 外部晶振负端，保留对应 GPIO。",false,false);
            }
        }
        if(DedicatedPinFunctions.UsbPair(target) is not { } tongyongChuanxingZongxian||!connected.TryGetValue(tongyongChuanxingZongxian.Positive,out var dp)||!connected.TryGetValue(tongyongChuanxingZongxian.Negative,out var dm))return;
        if(!UsbPairEvidence(snapshot,dp.Net,dm.Net,out string usbZhengju,out var connector))return;
        if(!dp.Definition.Functions.Contains(DedicatedPinFunctions.UsbPlus)||!dm.Definition.Functions.Contains(DedicatedPinFunctions.UsbMinus))return;
        string shangxiawen=dp.Net+" "+dm.Net+" "+(connector is not null?ComponentText(connector):"");
        bool host=Regex.IsMatch(shangxiawen,@"USB[_\s-]?HOST|OTG[_\s-]?HOST",RegexOptions.IgnoreCase);
        bool cdc=Regex.IsMatch(shangxiawen,@"USB[_\s-]?(?:CDC|DEVICE)|OTG[_\s-]?DEVICE",RegexOptions.IgnoreCase);
        string leibie=host&&PeripheralCatalog.Names(target,"USB").Length>0?"USB":
            cdc&&PeripheralCatalog.Names(target,"USBDevice").Length>0?"USBDevice":
            PeripheralCatalog.Names(target,"USBSerialJTAG").Length>0?"USBSerialJTAG":"USBDevice";
        string? shili=PeripheralCatalog.Names(target,leibie).FirstOrDefault();
        if(shili is null)return;
        addPin(dp,DedicatedPinFunctions.UsbPlus,SchematicConfidence.Confirmed,usbZhengju,"USB D+ 固定差分数据线。",false,false);
        addPin(dm,DedicatedPinFunctions.UsbMinus,SchematicConfidence.Confirmed,usbZhengju,"USB D− 固定差分数据线。",false,false);
        bool mingquezhidingMoshi=host||cdc||PeripheralCatalog.Names(target,"USB").Length==0;
        addPeripheral(leibie,shili,$"{shili} USB 接口",mingquezhidingMoshi?"根据原理图标识匹配 USB 模式。":"原理图确认 USB 接口，默认采用芯片的 USB Serial/JTAG（或 USB Device）；可按实际用途切换模式。",usbZhengju,mingquezhidingMoshi?SchematicConfidence.Confirmed:SchematicConfidence.Probable);
        var proposal=proposals.FirstOrDefault(p=>p.Instance==shili&&p.IsPeripheral);
        if(proposal is not null)proposal.SuggestedDefault=true;
    }

    private static void RecognizeMuxControls(string target,Dictionary<int,ConnectedPin> connected,
        Dictionary<string,List<(SchematicComponent Component,SchematicPin Pin)>> nets,Dictionary<int,SchematicProposal> pins,List<SchematicProposal> proposals,
        Action<string,string,string,string,string,SchematicConfidence> addPeripheral,Func<ConnectedPin,string,SchematicConfidence,string,string,bool,bool,bool> addPin)
    {
        foreach(var cp in connected.Values.Where(p=>!pins.ContainsKey(p.Gpio)))
        {
            var duandian=Trace(cp.Net,nets,true).FirstOrDefault(e=>IsMux(e.Component)&&(MuxControl(e.Pin.Name)||MuxCommon(e.Pin.Name)));
            if(duandian is null)continue;
            string zhengju=$"{duandian.Path}，{duandian.Component.Name} 的引脚 {duandian.Pin.Name}";
            if(MuxControl(duandian.Pin.Name))
            {
                bool enable=MuxEnable(duandian.Pin.Name);
                if(addPin(cp,"GPIO_Output",SchematicConfidence.Confirmed,zhengju,enable?"模拟多路开关使能/禁止控制；上电默认禁止通道。":"模拟多路开关地址选择控制；默认低电平。",false,false))
                    pins[cp.Gpio].InitialHigh=enable;
                continue;
            }
            if(Regex.IsMatch(cp.Net,@"ADC|ANALOG|AIN\d*|模拟",RegexOptions.IgnoreCase))
            {
                string? moshuZhuanhuan=cp.Definition.Functions.FirstOrDefault(f=>f.StartsWith("ADC",StringComparison.Ordinal));
                if(moshuZhuanhuan is not null)
                {
                    string shili=moshuZhuanhuan.Split('_')[0];
                    addPeripheral("ADC",shili,$"{shili} 模拟采样","模拟多路开关公共端，采样范围与衰减采用默认配置。",zhengju,SchematicConfidence.Confirmed);
                    addPin(cp,moshuZhuanhuan,SchematicConfidence.Confirmed,zhengju,"公共端明确标记模拟输入，使用硬件 ADC 通道。",false,false);
                }
            }
            else if(Regex.IsMatch(cp.Net,@"^(?:D(?:ATA)?IN|DIGITAL[_-]?IN)(?:\d+)?$",RegexOptions.IgnoreCase))
            {
                if(addPin(cp,"GPIO_Input",SchematicConfidence.Probable,zhengju,"DIN 标识建议数字输入；若外部通道用于模拟采样，可切换到对应 ADC。",false,false))
                    pins[cp.Gpio].SuggestedDefault=true;
            }
        }
    }

    private static bool TryRecognizeLed(ConnectedPin cp,Dictionary<string,List<(SchematicComponent Component,SchematicPin Pin)>> nets,out bool activeLow,out string evidence)
    {
        activeLow=false;evidence="";
        foreach(var led in Trace(cp.Net,nets).Where(e=>IsLed(e.Component)))
        {
            foreach(var yinjiao in led.Component.Pins.Where(p=>p.Number!=led.Pin.Number&&!string.IsNullOrWhiteSpace(p.Net)))
            {
                string? supply=IsPowerNet(yinjiao.Net!)||IsGroundNet(yinjiao.Net!)?yinjiao.Net:
                    Trace(yinjiao.Net!,nets).Where(e=>IsResistor(e.Component)).SelectMany(e=>e.Component.Pins)
                        .Select(p=>p.Net).FirstOrDefault(n=>n is not null&&(IsPowerNet(n)||IsGroundNet(n)));
                if(supply is null)continue;
                bool low=IsPowerNet(supply);
                string terminal=Normalize(led.Pin.Name);
                if((low&&(terminal is "A" or "ANODE"))||(!low&&(terminal is "K" or "CATHODE")))continue;
                activeLow=low;evidence=$"{led.Path}；LED 另一端直接或经限流电阻连接 {supply}";
                return true;
            }
        }
        return false;
    }

    private static (bool Up,bool Down) ExternalPull(ConnectedPin cp,Dictionary<string,List<(SchematicComponent Component,SchematicPin Pin)>> nets)
    {
        if(!nets.TryGetValue(cp.Net,out var duandianJi))return (false,false);
        var rails=duandianJi.Where(e=>IsResistor(e.Component)).SelectMany(e=>e.Component.Pins).Select(p=>p.Net).Where(n=>n is not null).ToArray();
        return (rails.Any(n=>IsPowerNet(n!)),rails.Any(n=>IsGroundNet(n!)));
    }

    private static string? NativeUartInstance(ConnectedPin pin,string role)
    {
        string mingcheng=Normalize(pin.Pin.Name);
        var pipeiJieguo=Regex.Match(mingcheng,$@"^(?:U(?:ART)?(\d+){role}D?|{role}D?(\d+))$");
        if(!pipeiJieguo.Success)return null;
        return "UART"+(pipeiJieguo.Groups[1].Success?pipeiJieguo.Groups[1].Value:pipeiJieguo.Groups[2].Value);
    }

    private static bool jxuartxh(ConnectedPin pin,out string role,out int? instance,out string group)
    {
        if(csjxuartbq(pin.Net,out role,out instance))
        {
            group=instance is int n?$"UART{n}":"UART";
            return true;
        }
        var pipeiJieguo=Regex.Match(pin.Net.Trim().ToUpperInvariant(),@"^(?:(?<prefix>[A-Z0-9]+(?:[_-][A-Z0-9]+)*)[_-])?(?<role>TXD?|RXD?)(?<number>\d*)$");
        if(!pipeiJieguo.Success){group="";return false;}
        role=pipeiJieguo.Groups["role"].Value.StartsWith("TX",StringComparison.Ordinal)?"TX":"RX";
        if(int.TryParse(pipeiJieguo.Groups["number"].Value,out int mingquezhidingShuzi))instance=mingquezhidingShuzi;
        else if(NativeUartInstance(pin,role) is string native&&int.TryParse(native[4..],out int yuanshengShuzi))instance=yuanshengShuzi;
        else instance=null;
        group=instance is int yiXuanxiang?$"UART{yiXuanxiang}":pipeiJieguo.Groups["prefix"].Value;
        return true;
    }

    private static void RecognizeUarts(SchematicSnapshot snapshot,SchematicComponent controller,Dictionary<int,ConnectedPin> connected,
        Dictionary<string,List<(SchematicComponent Component,SchematicPin Pin)>> nets,Dictionary<int,SchematicProposal> pins,ChipDefinition chip,string target,
        HashSet<string> usedInstances,List<string> warnings,Action<string,string,string,string,string,SchematicConfidence> addPeripheral,
        Func<ConnectedPin,string,SchematicConfidence,string,string,bool,bool,bool> addPin)
    {
        foreach(var bridge in snapshot.Components.Where(sfuartqj))
        {
            var roles=connected.Values.Where(c=>!pins.ContainsKey(c.Gpio)).SelectMany(cp=>Trace(cp.Net,nets).Where(e=>e.Component.Reference==bridge.Reference)
                .Select(e=>(Pin:cp,Endpoint:e,Role:Regex.Match(Normalize(e.Pin.Name),@"^(TXD?|RXD?)(\d*)$")))).Where(x=>x.Role.Success);
            foreach(var tongdao in roles.GroupBy(x=>x.Role.Groups[2].Value))
            {
                var txs=tongdao.Where(x=>x.Role.Groups[1].Value.StartsWith("RX")).DistinctBy(x=>x.Pin.Gpio).ToArray();
                var rxs=tongdao.Where(x=>x.Role.Groups[1].Value.StartsWith("TX")).DistinctBy(x=>x.Pin.Gpio).ToArray();
                if(txs.Length!=1||rxs.Length!=1||txs[0].Pin.Gpio==rxs[0].Pin.Gpio)continue;
                var tx=txs[0];var rx=rxs[0];
                cstjuart(tx.Pin,rx.Pin,null,SchematicConfidence.Confirmed,$"{bridge.Reference} USB 转串口：{tx.Endpoint.Path}；{rx.Endpoint.Path}",warnings,pins,chip,target,usedInstances,addPeripheral,addPin);
            }
        }
        var xinhaoJi=new List<(ConnectedPin Pin,string Role,int? Instance,string Group)>();
        foreach(var cp in connected.Values.Where(p=>!pins.ContainsKey(p.Gpio)))
            if(jxuartxh(cp,out string role,out int? instance,out string group))xinhaoJi.Add((cp,role,instance,group));
        foreach(var group in xinhaoJi.GroupBy(s=>s.Group).OrderByDescending(g=>g.Any(s=>s.Instance.HasValue)))
        {
            var tx=group.Where(p=>p.Role=="TX").ToArray();var rx=group.Where(p=>p.Role=="RX").ToArray();
            if(tx.Length==1&&rx.Length==1&&tx[0].Pin.Gpio!=rx[0].Pin.Gpio)
            {
                int? instance=tx[0].Instance??rx[0].Instance;
                string evidence=$"原理图 {controller.Reference}.{tx[0].Pin.Pin.Name} → {tx[0].Pin.Net}；{controller.Reference}.{rx[0].Pin.Pin.Name} → {rx[0].Pin.Net}";
                cstjuart(tx[0].Pin,rx[0].Pin,instance,instance.HasValue?SchematicConfidence.Confirmed:SchematicConfidence.Probable,evidence,warnings,pins,chip,target,usedInstances,addPeripheral,addPin);
            }
            else if(group.Count()==1&&group.Single().Instance is int uart)
            {
                var xinhao=group.Single();
                string instance=$"UART{uart}",gongneng=instance+"_"+xinhao.Role;
                if(!usedInstances.Contains(instance)&&xinhao.Pin.Definition.Functions.Contains(gongneng))
                {
                    string evidence=$"网络 {xinhao.Pin.Net} / 主控符号引脚 {xinhao.Pin.Pin.Name}";
                    addPeripheral("UART",instance,$"{instance} {xinhao.Role}","原理图仅明确连接一个方向，使用对应单向串口信号。",evidence,SchematicConfidence.Confirmed);
                    addPin(xinhao.Pin,gongneng,SchematicConfidence.Confirmed,evidence,"按原理图实际连接方向配置。",false,false);
                }
            }
        }
    }

    private static void RecognizeBoardBuses(SchematicSnapshot snapshot,SchematicComponent controller,Dictionary<int,ConnectedPin> connected,
        Dictionary<string,List<(SchematicComponent Component,SchematicPin Pin)>> nets,Dictionary<int,SchematicProposal> pins,ChipDefinition chip,
        string target,HashSet<string> usedInstances,List<string> warnings,Action<string,string,string,string,string,SchematicConfidence> addPeripheral,
        Func<ConnectedPin,string,SchematicConfidence,string,string,bool,bool,bool> addPin)
    {
        // Group signals by the actual peripheral device rather than combining different ICs with similar pin names.
        var duandianJi=connected.Values.SelectMany(cp=>Trace(cp.Net,nets).Where(e=>e.Component.Reference!=controller.Reference&&!IsResistor(e.Component)&&!sfwkg(e.Component))
            .Select(e=>(Pin:cp,Endpoint:e))).GroupBy(e=>e.Endpoint.Component.Reference);
        foreach(var qijian in duandianJi)
        {
            var keyongXiang=qijian.Where(e=>!pins.ContainsKey(e.Pin.Gpio)).ToArray();
            if(keyongXiang.Length<2)continue;
            ConnectedPin? Get(params string[] names)
            {
                var pipeiJieguoJi=keyongXiang.Where(e=>names.Contains(Normalize(e.Endpoint.Pin.Name))).Select(e=>e.Pin).DistinctBy(p=>p.Gpio).ToArray();
                return pipeiJieguoJi.Length==1?pipeiJieguoJi[0]:null;
            }
            var sda=Get("SDA");var scl=Get("SCL");
            if(sda is not null&&scl is not null&&sda.Gpio!=scl.Gpio)
            {
                if(TryAddI2c(sda,scl,null,SchematicConfidence.Confirmed,$"{qijian.Key} 的 SDA/SCL 分别连接 {sda.Net} / {scl.Net}",warnings,pins,chip,target,usedInstances,addPeripheral,addPin))continue;
            }
            var sclk=Get("SCLK","SCK","CLK");var mosi=Get("MOSI","SDI","DIN");var miso=Get("MISO","SDO","DOUT");var cs=Get("CS","CSN","NCS","SS","NSS");
            if(sclk is not null&&mosi is not null&&sclk.Gpio!=mosi.Gpio&&(miso is not null||cs is not null))
                if(cstjspi(sclk,mosi,miso,cs,null,SchematicConfidence.Confirmed,$"{qijian.Key} 的 SPI 器件引脚与主控网络相连",warnings,pins,chip,target,usedInstances,addPeripheral,addPin))continue;
            var zujian=qijian.First().Endpoint.Component;
            if(!Regex.IsMatch(ComponentText(zujian),@"TJA10\d\d|SN65HVD2\d\d|MCP25[56]\d|TCAN\d+|CAN\s*收发",RegexOptions.IgnoreCase))continue;
            var fasongXinhao=Get("TXD","TX");var jieshouXinhao=Get("RXD","RX");
            if(fasongXinhao is null||jieshouXinhao is null||fasongXinhao.Gpio==jieshouXinhao.Gpio)continue;
            string? shili=PeripheralCatalog.Names(target,"TWAI").FirstOrDefault(i=>!usedInstances.Contains(i)&&fasongXinhao.Definition.Functions.Contains(i+"_TX")&&jieshouXinhao.Definition.Functions.Contains(i+"_RX"));
            if(shili is null)continue;
            string zhengju=$"{zujian.Reference} CAN 收发器的 TXD/RXD 连接 {fasongXinhao.Net}/{jieshouXinhao.Net}";
            addPeripheral("TWAI",shili,$"{shili} CAN 总线","识别到 CAN 收发器，采用默认仲裁波特率。",zhengju,SchematicConfidence.Confirmed);
            addPin(fasongXinhao,shili+"_TX",SchematicConfidence.Confirmed,zhengju,"主控 TX 连接收发器 TXD。",false,false);
            addPin(jieshouXinhao,shili+"_RX",SchematicConfidence.Confirmed,zhengju,"主控 RX 连接收发器 RXD。",false,false);
        }
    }

    private static void EnrichParameters(SchematicSnapshot snapshot,List<SchematicProposal> proposals)
    {
        foreach(var waishe in proposals.Where(p=>p.IsPeripheral))
        {
            var yifenpeiXiang=proposals.Where(p=>p.IsPin&&p.Function.StartsWith(waishe.Instance+"_",StringComparison.Ordinal)).ToArray();
            string biaoqianJi=string.Join(" ",yifenpeiXiang.Select(p=>p.Net));
            var jiegouMoshi=PeripheralCatalog.Definitions[waishe.Kind];
            void Set(string key,int value)
            {
                var ziduan=jiegouMoshi.Parameters.FirstOrDefault(p=>p.Key==key);
                if(ziduan is null||value<ziduan.Minimum||value>ziduan.Maximum)return;
                waishe.Parameters[key]=value.ToString(System.Globalization.CultureInfo.InvariantCulture);
                waishe.Detail+=$" 网络标识指定 {ziduan.Label}={value}。";
            }
            int? Number(string pattern)
            {
                var pipeiJieguo=Regex.Match(biaoqianJi,pattern,RegexOptions.IgnoreCase);
                return pipeiJieguo.Success&&int.TryParse(pipeiJieguo.Groups[1].Value,out int n)?n:null;
            }
            if(waishe.Kind=="UART"&&Number(@"(?:BAUD|BPS)[=_-]?(\d+)") is int baud)Set("BaudRate",baud);
            if(waishe.Kind is "I2C" or "SPI")
            {
                var pinlv=Regex.Match(biaoqianJi,@"(?:^|[_-])(\d+)(KHZ|MHZ)(?=$|[_\s-])",RegexOptions.IgnoreCase);
                if(pinlv.Success&&int.TryParse(pinlv.Groups[1].Value,out int n))
                {
                    long hezi=(long)n*(pinlv.Groups[2].Value.Equals("MHZ",StringComparison.OrdinalIgnoreCase)?1000000:1000);
                    if(hezi<=int.MaxValue)Set(waishe.Kind=="I2C"?"SpeedHz":"ClockHz",(int)hezi);
                }
                if(waishe.Kind=="I2C")
                {
                    var dizhi=Regex.Match(biaoqianJi,@"ADDR[=_-]?0X([0-9A-F]{1,2})",RegexOptions.IgnoreCase);
                    if(dizhi.Success&&int.TryParse(dizhi.Groups[1].Value,System.Globalization.NumberStyles.HexNumber,null,out int addr))Set("DeviceAddress",addr);
                    foreach(var yinjiao in yifenpeiXiang)
                    {
                        bool waibuXiang=snapshot.Components.Where(IsResistor).Any(c=>c.Pins.Any(p=>p.Net==yinjiao.Net)&&c.Pins.Any(p=>p.Net is not null&&IsPowerNet(p.Net)));
                        if(waibuXiang)yinjiao.PullUp=false;
                    }
                }
                else if(Number(@"(?:^|[_-])MODE([0-3])(?:$|[_\s-])") is int moshi)Set("Mode",moshi);
            }
            if(waishe.Kind=="ADC"&&Number(@"(?:SAMPLE[_-]?RATE|SPS)[=_-]?(\d+)") is int sulv)Set("SampleRate",sulv);
        }
    }

    private static void sbjqgnjh(string target,Dictionary<int,ConnectedPin> connected,Dictionary<int,SchematicProposal> pins,
        HashSet<string> usedInstances,Action<string,string,string,string,string,SchematicConfidence> addPeripheral,
        Func<ConnectedPin,string,SchematicConfidence,string,string,bool,bool,bool> addPin)
    {
        var houxuanJi=connected.Values.Where(p=>!pins.ContainsKey(p.Gpio)).Select(cp=>(Pin:cp,Function:cp.Definition.Functions.FirstOrDefault(f=>
            !DedicatedPinFunctions.IsDedicated(f)&&!f.StartsWith("GPIO_",StringComparison.Ordinal)&&Normalize(f)==Normalize(cp.Net)))).Where(p=>p.Function is not null).ToArray();
        foreach(var fenzu in houxuanJi.GroupBy(p=>Regex.Match(p.Function!,@"^(.+?\d+)_").Groups[1].Value))
        {
            string shili=fenzu.Key;
            string leibie=Regex.Replace(shili,@"\d+$","");
            if(!PeripheralCatalog.IsAvailable(target,leibie,shili)||usedInstances.Contains(shili))continue;
            var xinhaoJi=fenzu.Select(p=>p.Function!).ToHashSet(StringComparer.Ordinal);
            var peizhi=new PeripheralConfig{Kind=leibie,Instance=shili};
            var bixu=PeripheralCatalog.RequiredSignals(peizhi);
            if(leibie!="UART"&&bixu.Any(s=>!xinhaoJi.Contains(s)))continue;
            string zhengju=string.Join("、",fenzu.Select(p=>$"{p.Pin.Net} → GPIO{p.Pin.Gpio}"));
            addPeripheral(leibie,shili,$"{shili} {PeripheralCatalog.Definitions[leibie].Mode}","网络标签与芯片外设信号完全匹配，采用 SDK 默认参数。",zhengju,SchematicConfidence.Confirmed);
            foreach(var tiaomu in fenzu)addPin(tiaomu.Pin,tiaomu.Function!,SchematicConfidence.Confirmed,zhengju,"按原理图明确标识配置实际芯片信号。",false,false);
        }
    }
}
