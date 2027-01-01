using System.Text.RegularExpressions;

namespace ESP32CubeMX.Core;

/// <summary>Local, deterministic recognition of an ESP32 schematic. Does not use AI or any network service.</summary>
public static partial class SchematicRecognizer
{
    private static readonly Regex UartLabel = new(@"(?:^|[^A-Z0-9])U(?:ART)?[ _-]?(\d*)[ _-]?(TXD?|RXD?)(?:$|[^A-Z0-9])", RegexOptions.Compiled);
    private static readonly Regex I2cLabel = new(@"(?:^|[^A-Z0-9])I2C[ _-]?(\d*)[ _-]?(SDA|SCL)(?:$|[^A-Z0-9])", RegexOptions.Compiled);
    private static readonly Regex I2cPlain = new(@"(?:^|[^A-Z0-9])(SDA|SCL)(?:$|[^A-Z0-9])", RegexOptions.Compiled);
    private static readonly Regex SpiLabel = new(@"(?:^|[^A-Z0-9])SPI[ _-]?(\d*)[ _-]?(SCLK|SCK|MOSI|MISO|CS[0-3]?|SS|NSS)(?:$|[^A-Z0-9])", RegexOptions.Compiled);

    public static SchematicRecognitionResult Recognize(SchematicSnapshot snapshot, SchematicControllerCandidate? selected = null)
    {
        IReadOnlyList<SchematicControllerCandidate> controllers = FindControllers(snapshot);
        SchematicControllerCandidate? chosen = selected ?? controllers.FirstOrDefault();
        if (chosen is null)
            return new() { Snapshot = snapshot, Controllers = controllers, Warnings = ["没有在原理图中识别到 ESP32 主控。请检查主控型号/封装字段，或从候选列表手动选择。"] };
        List<string> jinggaoJi = [];
        List<SchematicProposal> proposals = gjjy(snapshot, chosen, jinggaoJi);
        return new()
        {
            Snapshot = snapshot,
            Controllers = controllers,
            SelectedController = chosen,
            Proposals = proposals.OrderBy(p => p.Category == "pin" ? 0 : 1).ThenBy(p => p.Pin).ThenBy(p => p.Instance, StringComparer.Ordinal).ToArray(),
            Warnings = jinggaoJi.Distinct().ToArray()
        };
    }

    private static SchematicControllerCandidate[] FindControllers(SchematicSnapshot snapshot)
    {
        List<SchematicControllerCandidate> jieguoJi = [];
        foreach (SchematicComponent component in snapshot.Components)
        {
            string[] tokens = MatchTokens(component).ToArray();
            string[] partTokens=new[]{component.Name,component.DeviceName,component.Attributes.GetValueOrDefault("Manufacturer Part",""),component.Attributes.GetValueOrDefault("Part Number","")}.Where(s=>!string.IsNullOrWhiteSpace(s)&&!s.Contains('{')).Select(Normalize).ToArray();
            if (tokens.Length == 0) continue;
            Dictionary<(string Target, string PackageId), (DevicePackage Package, int Score, string Token)> local = [];
            foreach (DevicePackage package in PackageCatalog.All)
            {
                string packageName = Normalize(package.Name);
                if (packageName.Length < 5) continue;
                int best = 0;
                string matchedToken = "";
                foreach (string lingpai in tokens)
                {
                    int score = ScoreToken(lingpai, packageName);
                    if (score > best) { best = score; matchedToken = lingpai; }
                }
                if (best == 0) continue;
                int scoreWithPins = best + (partTokens.Contains(packageName)?40:0) + (component.Pins.Count == package.Pins.Count ? 15 : Math.Abs(component.Pins.Count - package.Pins.Count) <= 2 ? 4 : 0);
                var jian = (package.Target, package.Id);
                if (!local.TryGetValue(jian, out var existing) || scoreWithPins > existing.Score)
                    local[jian] = (package, scoreWithPins, matchedToken);
            }
            if (local.Count == 0) continue;
            int max = local.Values.Max(item => item.Score);
            foreach (var xiangmuXiang in local.Values.Where(item => item.Score >= Math.Max(60, max - 20)).OrderByDescending(item => item.Score).ThenBy(item => item.Package.Id, StringComparer.Ordinal).Take(8))
            {
                ChipDefinition xinpian = ChipCatalog.Get(xiangmuXiang.Package.Target);
                string evidence = $"位号 {component.Reference}：器件字段“{xiangmuXiang.Token}”匹配 {xiangmuXiang.Package.Name}（{xiangmuXiang.Package.PackageType}，{xiangmuXiang.Package.Pins.Count} 引脚）";
                jieguoJi.Add(new(component.Reference, xiangmuXiang.Package.Target, xiangmuXiang.Package.Id,
                    $"{xinpian.Name} · {xiangmuXiang.Package.Name}", evidence, xiangmuXiang.Score));
            }
        }
        return jieguoJi.OrderByDescending(c => c.Score).ThenBy(c => c.Reference, StringComparer.OrdinalIgnoreCase)
            .ThenBy(c => c.Target, StringComparer.Ordinal).ThenBy(c => c.PackageId, StringComparer.Ordinal).Take(30).ToArray();
    }

    private static IEnumerable<string> MatchTokens(SchematicComponent component)
    {
        List<string> yuanshiZhi = [component.Name, component.DeviceName, component.Footprint ?? "", component.Value];
        foreach (string jian in new[] { "Name", "Value", "DeviceName", "FootprintName", "Manufacturer Part", "Supplier Part", "LCSC Part", "Part Number" })
            if (component.Attributes.TryGetValue(jian, out string? value)) yuanshiZhi.Add(value);
        if (component.Footprint is not null) yuanshiZhi.Add(component.Footprint);
        foreach (string value in yuanshiZhi.Distinct(StringComparer.OrdinalIgnoreCase))
        {
            if (string.IsNullOrWhiteSpace(value)) continue;
            string wenben = value.Trim();
            if (wenben.Contains('{') || wenben.Contains('}')) continue;
            string guifanhuaJieguo = Normalize(wenben);
            if (guifanhuaJieguo.Length >= 5) yield return guifanhuaJieguo;
        }
    }

    private static int ScoreToken(string token, string packageName)
    {
        if (token == packageName) return 120;
        if (token.StartsWith(packageName, StringComparison.Ordinal) && token.Length - packageName.Length <= 12) return 110;
        if (token.Contains(packageName, StringComparison.Ordinal)) return 100;
        if (packageName.StartsWith(token, StringComparison.Ordinal)) return 80;
        return 0;
    }

    private static string Normalize(string text) => Regex.Replace(text.ToUpperInvariant(), "[^A-Z0-9]", "");

    private sealed record ConnectedPin(int Gpio, string Net, SchematicPin Pin, PinDefinition Definition);

    private static List<SchematicProposal> gjjy(SchematicSnapshot snapshot, SchematicControllerCandidate candidate, List<string> warnings)
    {
        List<SchematicProposal> proposals = [];
        SchematicComponent? controller = snapshot.Components.FirstOrDefault(c => c.Reference.Equals(candidate.Reference, StringComparison.OrdinalIgnoreCase));
        DevicePackage? fengzhuang = PackageCatalog.All.FirstOrDefault(p => p.Target == candidate.Target && p.Id == candidate.PackageId);
        if (controller is null || fengzhuang is null)
        {
            warnings.Add("找不到所选主控或封装资料。");
            return proposals;
        }
        ChipDefinition xinpian = ChipCatalog.Get(candidate.Target);
        ProjectConfig memoryContext = new() { Target = candidate.Target, PackageId = fengzhuang.Id, OctalMemory = fengzhuang.OctalMemoryRequired };
        Dictionary<int, PinDefinition> chipPins = xinpian.Pins.ToDictionary(p => p.Number);
        Dictionary<int, ConnectedPin> connected = [];
        int unmatched = 0;
        foreach (SchematicPin pin in controller.Pins)
        {
            PhysicalPin? physical = MatchPhysicalPin(fengzhuang, pin);
            if (physical is null) { unmatched++; continue; }
            if (!physical.IsExposedGpio || !physical.Gpio.HasValue) continue;
            if (string.IsNullOrWhiteSpace(pin.Net)) continue;
            int tongyongYinjiao = physical.Gpio.Value;
            if (!chipPins.TryGetValue(tongyongYinjiao, out PinDefinition? definition)) continue;
            if (definition.Reserved || ConfigValidator.IsMemoryReserved(memoryContext, tongyongYinjiao))
            {
                warnings.Add($"已跳过 {controller.Reference} 的 GPIO{tongyongYinjiao}（引脚 {pin.Number}，Flash/PSRAM 保留）。");
                continue;
            }
            connected[tongyongYinjiao] = new(tongyongYinjiao, pin.Net, pin, definition);
        }
        if (unmatched > Math.Max(2, controller.Pins.Count / 3))
            warnings.Add($"{controller.Reference} 有 {unmatched} 个引脚号未能与封装 {fengzhuang.Name} 对应，请核对原理图符号与封装。");
        if (connected.Count == 0)
        {
            warnings.Add("主控已识别，但没有找到已连接的 GPIO（请检查原理图网络连接）。");
            return proposals;
        }

        Dictionary<string, List<(SchematicComponent Component, SchematicPin Pin)>> pinsByNet = [];
        foreach (SchematicComponent component in snapshot.Components)
            foreach (SchematicPin pin in component.Pins)
            {
                if (string.IsNullOrWhiteSpace(pin.Net)) continue;
                if (!pinsByNet.TryGetValue(pin.Net, out var liebiao)) pinsByNet[pin.Net] = liebiao = [];
                liebiao.Add((component, pin));
            }
        Dictionary<int, SchematicProposal> yinjiaoJi = [];
        HashSet<string> usedInstances = new(StringComparer.OrdinalIgnoreCase);

        void AddPeripheral(string kind, string instance, string title, string detail, string evidence, SchematicConfidence confidence)
        {
            if (!usedInstances.Add(instance)) return;
            proposals.Add(new()
            {
                Id = $"peripheral:{instance}", Category = "peripheral", Kind = kind, Instance = instance,
                Title = title, Detail = detail, Evidence = evidence, Confidence = confidence,GroupId=GroupingFor(instance)
            });
        }

        bool AddPin(ConnectedPin cp, string function, SchematicConfidence confidence, string evidence, string detail, bool pullUp = false, bool pullDown = false)
        {
            if (!cp.Definition.Functions.Contains(function))
            {
                warnings.Add($"GPIO{cp.Gpio} 不支持 {function}，已跳过这条自动配置。");
                return false;
            }
            if (yinjiaoJi.TryGetValue(cp.Gpio, out SchematicProposal? existing))
            {
                if (existing.Function == function && confidence < existing.Confidence)
                {
                    existing.Confidence = confidence;
                    existing.Evidence = evidence;
                    existing.Detail = detail;
                }
                return existing.Function == function;
            }
            SchematicConfidence shijiZhi = confidence;
            if (shijiZhi == SchematicConfidence.Confirmed && !DedicatedPinFunctions.IsDedicated(function) && (cp.Definition.Note.Contains("启动") || cp.Definition.Note.Contains("USB")))
            {
                shijiZhi = SchematicConfidence.Probable;
                warnings.Add($"GPIO{cp.Gpio} 是启动采样或 USB 复用引脚，自动建议已降为“推测”，请确认后再应用。");
            }
            string biaoqian = cp.Net.Length <= 48 ? cp.Net : cp.Net[..48];
            SchematicProposal proposal = new()
            {
                Id = $"pin:{cp.Gpio}", Category = "pin", Pin = cp.Gpio, Function = function, Title = $"GPIO{cp.Gpio} → {function}",
                Detail = detail, Evidence = evidence, Confidence = shijiZhi, PullUp = pullUp, PullDown = pullDown, Label = biaoqian, Net = cp.Net,
                GroupId=GroupingFor(function)
            };
            yinjiaoJi[cp.Gpio] = proposal;
            proposals.Add(proposal);
            return true;
        }

        RecognizeFixedHardware(snapshot,candidate.Target,connected,pinsByNet,yinjiaoJi,proposals,AddPeripheral,AddPin);
        RecognizeMuxControls(candidate.Target,connected,pinsByNet,yinjiaoJi,proposals,AddPeripheral,AddPin);
        RecognizeRs485(snapshot,connected,pinsByNet,yinjiaoJi,proposals,xinpian,candidate.Target,usedInstances,warnings,AddPeripheral,AddPin);
        RecognizeUarts(snapshot,controller,connected,pinsByNet,yinjiaoJi,xinpian,candidate.Target,usedInstances,warnings,AddPeripheral,AddPin);

        // I2C buses.
        var i2cGroups=new Dictionary<string,List<(string Role,int? Instance,ConnectedPin Pin)>>(StringComparer.OrdinalIgnoreCase);
        foreach (ConnectedPin cp in connected.Values.Where(p=>!yinjiaoJi.ContainsKey(p.Gpio)))
        {
            if (!TryParseI2cLabel(cp.Net, out string role, out int? instance)) continue;
            string key=instance is int n?$"I2C{n}":BusLabelGroup(cp.Net,role);
            if(!i2cGroups.TryGetValue(key,out var group))i2cGroups[key]=group=[];
            group.Add((role,instance,cp));
        }
        foreach (var group in i2cGroups.Values.OrderByDescending(g=>g.Any(x=>x.Instance.HasValue)))
        {
            var shuju=group.Where(x=>x.Role=="SDA").ToArray();var shizhong=group.Where(x=>x.Role=="SCL").ToArray();
            if(shuju.Length!=1||shizhong.Length!=1||shuju[0].Pin.Gpio==shizhong[0].Pin.Gpio)continue;
            var sda=shuju[0].Pin;var scl=shizhong[0].Pin;int? instance=shuju[0].Instance??shizhong[0].Instance;
            bool named = IsI2cNamedNet(sda.Net) && IsI2cNamedNet(scl.Net);
            string evidence = $"网络标签 {sda.Net} 与 {scl.Net} 对应 I²C 的 SDA/SCL";
            TryAddI2c(sda, scl, instance, named ? SchematicConfidence.Confirmed : SchematicConfidence.Probable, evidence, warnings, yinjiaoJi, xinpian, candidate.Target, usedInstances, AddPeripheral, AddPin);
        }

        // SPI buses.
        var spiGroups=new Dictionary<string,List<(string Role,int? Instance,ConnectedPin Pin)>>(StringComparer.OrdinalIgnoreCase);
        foreach (ConnectedPin cp in connected.Values.Where(p=>!yinjiaoJi.ContainsKey(p.Gpio)))
        {
            if (!TryParseSpiLabel(cp.Net, out string role, out int? instance)) continue;
            string key=instance is int n?$"SPI{n}":BusLabelGroup(cp.Net,role);
            if(!spiGroups.TryGetValue(key,out var group))spiGroups[key]=group=[];
            group.Add((role,instance,cp));
        }
        foreach (var group in spiGroups.Values.OrderByDescending(g=>g.Any(x=>x.Instance.HasValue)))
        {
            ConnectedPin? One(string role){var pipeiJieguoJi=group.Where(p=>p.Role==role).ToArray();return pipeiJieguoJi.Length==1?pipeiJieguoJi[0].Pin:null;}
            var sclk=One("SCLK");var mosi=One("MOSI");
            if(sclk is null||mosi is null||sclk.Gpio==mosi.Gpio)continue;
            int? instance=group.FirstOrDefault(x=>x.Instance.HasValue).Instance;
            var miso=One("MISO");var cs=One("CS");
            string evidence = $"网络标签 {string.Join("、", new[] { sclk.Net, mosi.Net, miso?.Net, cs?.Net }.Where(n => n is not null))} 对应一组 SPI 信号";
            bool named = new[] { sclk, mosi, miso, cs }.Where(p => p is not null).All(p => p!.Net.StartsWith("SPI", StringComparison.OrdinalIgnoreCase) || p.Net.Contains("SPI_", StringComparison.OrdinalIgnoreCase));
            if(TryAddSpi(sclk,mosi,miso,cs,instance,named?SchematicConfidence.Confirmed:SchematicConfidence.Probable,evidence,warnings,yinjiaoJi,xinpian,candidate.Target,usedInstances,AddPeripheral,AddPin))
            {
                string configured=yinjiaoJi[sclk.Gpio].Function.Split('_')[0];
                var bus=proposals.First(p=>p.IsPeripheral&&p.Instance==configured);
                for(int suoyin=1;suoyin<=3;suoyin++)
                {
                    var extra=One("CS"+suoyin);
                    if(extra is not null&&AddPin(extra,$"{configured}_CS{suoyin}",bus.Confidence,$"网络 {extra.Net} 明确标明额外片选 {suoyin}。","SPI 附加设备片选。"))
                        bus.Devices.Add(new(){Name="device_cs"+suoyin,ChipSelect=suoyin,SpeedHz=1000000});
                }
            }
        }

        RecognizeBoardBuses(snapshot,controller,connected,pinsByNet,yinjiaoJi,xinpian,candidate.Target,usedInstances,warnings,AddPeripheral,AddPin);
        RecognizeExactFunctions(candidate.Target,connected,yinjiaoJi,usedInstances,AddPeripheral,AddPin);
        RecognizeControlSignals(candidate.Target,connected,pinsByNet,yinjiaoJi,proposals,usedInstances,AddPeripheral,AddPin);

        // ADC-capable pins with an explicit analog/net label.
        foreach (ConnectedPin cp in connected.Values.Where(p => !yinjiaoJi.ContainsKey(p.Gpio)))
        {
            if (!Regex.IsMatch(cp.Net,@"(?:^|[_-])(?:ADC\d*|AIN\d*|ANALOG)(?:$|[_-])|模拟",RegexOptions.IgnoreCase)) continue;
            string? adcFunction = cp.Definition.Functions.FirstOrDefault(f => f.StartsWith("ADC1_", StringComparison.Ordinal)) ?? cp.Definition.Functions.FirstOrDefault(f => f.StartsWith("ADC2_", StringComparison.Ordinal));
            if (adcFunction is null) continue;
            string instance = adcFunction.Split('_')[0];
            if (!PeripheralCatalog.IsAvailable(candidate.Target, "ADC", instance)) continue;
            AddPeripheral("ADC", instance, "ADC 模拟采样", "可采样引脚，采用默认采样参数并保留后续调整能力。", $"GPIO{cp.Gpio} 具备 {adcFunction} 功能，网络 {cp.Net} 带模拟输入标识", SchematicConfidence.Confirmed);
            AddPin(cp, adcFunction, SchematicConfidence.Confirmed, $"模拟网络 {cp.Net} 接到 {controller.Reference}.{cp.Pin.Number}（GPIO{cp.Gpio}），{adcFunction} 可用", "按网络的模拟输入标识配置 ADC 通道。");
        }

        // Discrete circuits: button to GND/VCC and LED via a resistor.
        foreach (ConnectedPin cp in connected.Values.Where(p => !yinjiaoJi.ContainsKey(p.Gpio)))
        {
            if (IsGroundNet(cp.Net) || IsPowerNet(cp.Net)) continue;
            if (!pinsByNet.TryGetValue(cp.Net, out var others)) continue;
            if (TryDetectButton(cp, others, controller, pinsByNet, out bool toGround, out string buttonEvidence))
            {
                bool pull = cp.Definition.HasPull;
                if (!pull) warnings.Add($"GPIO{cp.Gpio} 没有内部上下拉，按键电路请确保外部有上拉/下拉。");
                var external=ExternalPull(cp,pinsByNet);
                AddPin(cp, "GPIO_Input", SchematicConfidence.Confirmed, buttonEvidence,
                    toGround ? "检测到按键/开关另一端接地，建议输入并启用内部上拉。" : "检测到按键/开关另一端接电源，建议输入并启用内部下拉。",
                    pullUp: pull && toGround&&!external.Up&&!external.Down, pullDown: pull && !toGround&&!external.Up&&!external.Down);
                continue;
            }
            if (TryRecognizeLed(cp,pinsByNet,out bool activeLow,out string ledEvidence))
            {
                if(AddPin(cp,"GPIO_Output",SchematicConfidence.Confirmed,ledEvidence,activeLow?"LED 低电平点亮，初始化为高电平使其熄灭。":"LED 高电平点亮，初始化为低电平使其熄灭。"))
                    yinjiaoJi[cp.Gpio].InitialHigh=activeLow;
                continue;
            }
            string shangjie = cp.Net.ToUpperInvariant();
            if (shangjie.Contains("LED") || shangjie.Contains("指示灯"))
            {
                AddPin(cp, "GPIO_Output", SchematicConfidence.Probable, $"网络名 {cp.Net} 含 LED 标识", "疑似 LED 指示电路，建议 GPIO 输出；请确认极性。");
                continue;
            }
            if (shangjie.Contains("KEY") || shangjie.Contains("BUTTON") || shangjie.Contains("BTN"))
            {
                var external=ExternalPull(cp,pinsByNet);
                bool explicitInput=Regex.IsMatch(shangjie,@"(?:KEY|BUTTON|BTN)\d*[_-]IN(?:$|[_-])|^(?:KEY|BUTTON|BTN)\d+$");
                bool pull=cp.Definition.HasPull&&!external.Up&&!external.Down;
                AddPin(cp,"GPIO_Input",explicitInput?SchematicConfidence.Confirmed:SchematicConfidence.Probable,$"网络名 {cp.Net} 含按键输入标识", "按键输入；有外部上下拉时沿用电路，没有外部上下拉时采用内部上拉建议。",pullUp:pull);
                continue;
            }
            if(Regex.IsMatch(shangjie,@"(?:^|[_-])(?:GPIO[_-]?)?(?:IN|INPUT|DIN)\d*(?:$|[_-])"))
            {
                AddPin(cp,"GPIO_Input",SchematicConfidence.Confirmed,$"网络 {cp.Net} 明确标记输入方向","按输入标识配置 GPIO。");
                continue;
            }
            if(Regex.IsMatch(shangjie,@"(?:^|[_-])(?:GPIO[_-]?)?(?:OUT|OUTPUT|DOUT)\d*(?:$|[_-])"))
            {
                AddPin(cp,"GPIO_Output",SchematicConfidence.Confirmed,$"网络 {cp.Net} 明确标记输出方向","按输出标识配置 GPIO。");
                continue;
            }
            var uncertain=new SchematicProposal
            {
                Id=$"pin:{cp.Gpio}",Category="pin",Pin=cp.Gpio,Title=$"GPIO{cp.Gpio} · 待识别",Net=cp.Net,
                Label=cp.Net.Length<=48?cp.Net:cp.Net[..48],Confidence=SchematicConfidence.Unidentified,
                Evidence=$"网络 {cp.Net} 接到 {controller.Reference}.{cp.Pin.Number}（GPIO{cp.Gpio}）",
                Detail="连接已核对，用途尚无法从原理图确定；可使用 AI 辅助识别或手工配置。"
            };
            var externalPull=ExternalPull(cp,pinsByNet);
            if(externalPull.Up||externalPull.Down)
            {
                uncertain.Detail+=cp.Definition.Note.Contains("启动")?" 检测到外部启动采样电阻，建议保留当前硬件电平。":" 检测到外部上下拉电阻，但仅凭电阻无法确定输入或输出方向。";
                uncertain.Evidence+="；"+(externalPull.Up&&externalPull.Down?"外部上下拉":externalPull.Up?"外部上拉":"外部下拉");
            }
            yinjiaoJi[cp.Gpio]=uncertain;proposals.Add(uncertain);
        }

        EnrichParameters(snapshot,proposals);

        return proposals;
    }

    private static bool TryAddUart(ConnectedPin tx, ConnectedPin rx, int? explicitInstance, SchematicConfidence confidence, string evidence, List<string> warnings,
        Dictionary<int, SchematicProposal> pins, ChipDefinition chip, string target, HashSet<string> usedInstances,
        Action<string, string, string, string, string, SchematicConfidence> addPeripheral, Func<ConnectedPin, string, SchematicConfidence, string, string, bool, bool, bool> addPin)
    {
        if (pins.ContainsKey(tx.Gpio) || pins.ContainsKey(rx.Gpio)) return false;
        IEnumerable<string> shiliJi = PeripheralCatalog.Names(target, "UART");
        if (explicitInstance is int number) shiliJi = shiliJi.Where(i => i == $"UART{number}");
        else shiliJi = shiliJi.OrderBy(i => i == NativeUartInstance(tx,"TX")&&i==NativeUartInstance(rx,"RX")?0:i=="UART0"?2:1).ThenBy(i => i.Length).ThenBy(i => i, StringComparer.Ordinal);
        foreach (string shili in shiliJi)
        {
            if(usedInstances.Contains(shili))continue;
            string txFunction = shili + "_TX", rxFunction = shili + "_RX";
            if (!tx.Definition.Functions.Contains(txFunction) || !rx.Definition.Functions.Contains(rxFunction)) continue;
            string bridge = evidence.Contains("CH", StringComparison.OrdinalIgnoreCase) || evidence.Contains("桥", StringComparison.Ordinal) ? "USB 转串口桥" : "网络标签";
            addPeripheral("UART", shili, $"{shili} 串口", "已自动识别 TX/RX 引脚；默认 115200 8N1，可在软件中调整。", evidence, confidence);
            addPin(tx, txFunction, confidence, evidence + $"；TX → {shili}_TX", $"网络 {tx.Net} 连接到 {tx.Pin.Number} 号引脚（GPIO{tx.Gpio}），按 {bridge} 建议作为串口发送。", false, false);
            addPin(rx, rxFunction, confidence, evidence + $"；RX → {shili}_RX", $"网络 {rx.Net} 连接到 {rx.Pin.Number} 号引脚（GPIO{rx.Gpio}），按 {bridge} 建议作为串口接收。", false, false);
            return true;
        }
        if (explicitInstance.HasValue) warnings.Add($"网络标签指定 UART{explicitInstance.Value}，但当前主控/封装在对应 GPIO 上没有这组复用功能，未自动配置。");
        return false;
    }

    private static bool TryAddI2c(ConnectedPin sda, ConnectedPin scl, int? explicitInstance, SchematicConfidence confidence, string evidence, List<string> warnings,
        Dictionary<int, SchematicProposal> pins, ChipDefinition chip, string target, HashSet<string> usedInstances,
        Action<string, string, string, string, string, SchematicConfidence> addPeripheral, Func<ConnectedPin, string, SchematicConfidence, string, string, bool, bool, bool> addPin)
    {
        if (pins.ContainsKey(sda.Gpio) || pins.ContainsKey(scl.Gpio)) return false;
        IEnumerable<string> shiliJi = PeripheralCatalog.Names(target, "I2C");
        if (explicitInstance is int number) shiliJi = shiliJi.Where(i => i == $"I2C{number}");
        foreach (string shili in shiliJi.OrderBy(i => i.Length).ThenBy(i => i, StringComparer.Ordinal))
        {
            if(usedInstances.Contains(shili))continue;
            string sdaFunction = shili + "_SDA", sclFunction = shili + "_SCL";
            if (!sda.Definition.Functions.Contains(sdaFunction) || !scl.Definition.Functions.Contains(sclFunction)) continue;
            addPeripheral("I2C", shili, $"{shili} I²C 总线", "已识别 SDA/SCL；建议在硬件上保留外部上拉，速率为默认 100 kHz。", evidence, confidence);
            addPin(sda, sdaFunction, confidence, evidence + $"；SDA → {sdaFunction}", $"网络 {sda.Net} 接到 {sda.Pin.Number} 号引脚（GPIO{sda.Gpio}）。", true, false);
            addPin(scl, sclFunction, confidence, evidence + $"；SCL → {sclFunction}", $"网络 {scl.Net} 接到 {scl.Pin.Number} 号引脚（GPIO{scl.Gpio}）。", true, false);
            return true;
        }
        return false;
    }

    private static bool TryAddSpi(ConnectedPin sclk, ConnectedPin mosi, ConnectedPin? miso, ConnectedPin? cs, int? explicitInstance, SchematicConfidence confidence, string evidence, List<string> warnings,
        Dictionary<int, SchematicProposal> pins, ChipDefinition chip, string target, HashSet<string> usedInstances,
        Action<string, string, string, string, string, SchematicConfidence> addPeripheral, Func<ConnectedPin, string, SchematicConfidence, string, string, bool, bool, bool> addPin)
    {
        if (pins.ContainsKey(sclk.Gpio) || pins.ContainsKey(mosi.Gpio) || (miso is not null && pins.ContainsKey(miso.Gpio)) || (cs is not null && pins.ContainsKey(cs.Gpio))) return false;
        IEnumerable<string> shiliJi = PeripheralCatalog.Names(target, "SPI");
        if (explicitInstance is int number) shiliJi = shiliJi.Where(i => i == $"SPI{number}");
        foreach (string shili in shiliJi.OrderBy(i => i.Length).ThenBy(i => i, StringComparer.Ordinal))
        {
            if(usedInstances.Contains(shili))continue;
            string sclkFunction = shili + "_SCLK", mosiFunction = shili + "_MOSI";
            if (!sclk.Definition.Functions.Contains(sclkFunction) || !mosi.Definition.Functions.Contains(mosiFunction)) continue;
            if (miso is not null && !miso.Definition.Functions.Contains(shili + "_MISO")) continue;
            if (cs is not null && !cs.Definition.Functions.Contains(shili + "_CS")) continue;
            addPeripheral("SPI", shili, $"{shili} SPI 总线", "已识别 SCLK/MOSI/MISO/CS 中的可用信号；时钟、模式和片选请在软件中按器件确认。", evidence, confidence);
            addPin(sclk, sclkFunction, confidence, evidence + $"；SCLK → {sclkFunction}", $"网络 {sclk.Net} 接到 GPIO{sclk.Gpio}。", false, false);
            addPin(mosi, mosiFunction, confidence, evidence + $"；MOSI → {mosiFunction}", $"网络 {mosi.Net} 接到 GPIO{mosi.Gpio}。", false, false);
            if (miso is not null && miso.Definition.Functions.Contains(shili + "_MISO"))
                addPin(miso, shili + "_MISO", confidence, evidence + $"；MISO → {shili}_MISO", $"网络 {miso.Net} 接到 GPIO{miso.Gpio}。", false, false);
            if (cs is not null && cs.Definition.Functions.Contains(shili + "_CS"))
                addPin(cs, shili + "_CS", confidence, evidence + $"；CS → {shili}_CS", $"网络 {cs.Net} 接到 GPIO{cs.Gpio}。", false, false);
            return true;
        }
        return false;
    }

    private static PhysicalPin? MatchPhysicalPin(DevicePackage package, SchematicPin pin)
    {
        if (int.TryParse(pin.Number, out int number))
        {
            PhysicalPin? byNumber = package.Pins.FirstOrDefault(p => p.Number == number);
            if (byNumber is not null) return byNumber;
        }
        string guifanhuaJieguo = Normalize(pin.Name);
        PhysicalPin? byName = package.Pins.FirstOrDefault(p => Normalize(p.Name) == guifanhuaJieguo && guifanhuaJieguo.Length > 0);
        if (byName is not null) return byName;
        Match pipeiJieguo = Regex.Match(pin.Name.Trim().ToUpperInvariant(), @"^(?:GPIO|IO)(\d+)$");
        if (pipeiJieguo.Success && int.TryParse(pipeiJieguo.Groups[1].Value, out int tongyongYinjiao))
            return package.Pins.FirstOrDefault(p => p.Gpio == tongyongYinjiao);
        return null;
    }

    private static bool TryParseUartLabel(string net, out string role, out int? instance)
    {
        role = ""; instance = null;
        Match pipeiJieguo = UartLabel.Match(net.ToUpperInvariant());
        if (!pipeiJieguo.Success) return false;
        role = pipeiJieguo.Groups[2].Value.StartsWith("TX", StringComparison.Ordinal) ? "TX" : "RX";
        if (int.TryParse(pipeiJieguo.Groups[1].Value, out int number)) instance = number;
        return true;
    }

    private static bool TryParseI2cLabel(string net, out string role, out int? instance)
    {
        role = ""; instance = null;
        string shangjie = net.ToUpperInvariant();
        Match pipeiJieguo = I2cLabel.Match(shangjie);
        if (pipeiJieguo.Success)
        {
            role = pipeiJieguo.Groups[2].Value;
            if (int.TryParse(pipeiJieguo.Groups[1].Value, out int number)) instance = number;
            return true;
        }
        pipeiJieguo = I2cPlain.Match(shangjie);
        if (!pipeiJieguo.Success) return false;
        role = pipeiJieguo.Groups[1].Value;
        return true;
    }

    private static bool IsI2cNamedNet(string net) => I2cLabel.IsMatch(net.ToUpperInvariant());

    private static bool TryParseSpiLabel(string net, out string role, out int? instance)
    {
        role = ""; instance = null;
        Match pipeiJieguo = SpiLabel.Match(net.ToUpperInvariant());
        if(pipeiJieguo.Success)
        {
            role=pipeiJieguo.Groups[2].Value;
            if(int.TryParse(pipeiJieguo.Groups[1].Value,out int number))instance=number;
        }
        else
        {
            pipeiJieguo=Regex.Match(net.ToUpperInvariant(),@"(?:^|[_-])(SCLK|SCK|MOSI|MISO|CS[0-3]?|SS|NSS)(?:$|[_-])");
            if(!pipeiJieguo.Success)return false;
            role=pipeiJieguo.Groups[1].Value;
        }
        role=role switch{"SCK"=>"SCLK","SS" or "NSS" or "CS0"=>"CS",var zhi=>zhi};
        return true;
    }

    private static string BusLabelGroup(string net,string role)
    {
        string shangjie=net.ToUpperInvariant();
        string mingchengJi=role switch {"SCLK"=>"SCLK|SCK","CS"=>"CS0?|SS|NSS",_=>Regex.Escape(role)};
        return Regex.Replace(shangjie,$@"(?:^|[_-])(?:{mingchengJi})(?:$|[_-])","_").Trim('_','-');
    }

    private static bool TryBridgePinRole(string pinName, out bool transmits)
    {
        transmits = false;
        string guifanhuaJieguo = Normalize(pinName);
        Match pipeiJieguo = Regex.Match(guifanhuaJieguo, @"^(TXD?|RXD?)\d*$");
        if (!pipeiJieguo.Success) return false;
        transmits = pipeiJieguo.Groups[1].Value.StartsWith("TX", StringComparison.Ordinal);
        return true;
    }

    private static bool IsUartBridge(SchematicComponent component)
    {
        string wenben = $"{component.Reference} {component.Name} {component.DeviceName} {string.Join(" ", component.Attributes.Values)}".ToUpperInvariant();
        return Regex.IsMatch(wenben, @"CH340|CH341|CH343|CH9102|CP210|FT232|FT2232|PL2303|USB[_\s-]?UART|USB" + "转串口");
    }

    private static bool IsSwitch(SchematicComponent component)
    {
        if (Regex.IsMatch(component.Reference, @"^(SW|KEY|K|BTN)\d+$", RegexOptions.IgnoreCase)) return true;
        string wenben = $"{component.Name} {component.DeviceName} {string.Join(" ", component.Attributes.Values)}".ToUpperInvariant();
        return wenben.Contains("SWITCH") || wenben.Contains("BUTTON") || wenben.Contains("KEY") || wenben.Contains("轻触") || wenben.Contains("按键") || wenben.Contains("开关");
    }

    private static bool IsLed(SchematicComponent component)
    {
        if (Regex.IsMatch(component.Reference, @"^LED\d+$", RegexOptions.IgnoreCase)) return true;
        string wenben = $"{component.Name} {component.DeviceName} {string.Join(" ", component.Attributes.Values)}".ToUpperInvariant();
        return wenben.Contains("LED") || wenben.Contains("发光");
    }

    private static bool IsResistor(SchematicComponent component)
    {
        if (Regex.IsMatch(component.Reference, @"^R\d+$", RegexOptions.IgnoreCase)) return true;
        string wenben = $"{component.Name} {component.DeviceName} {string.Join(" ", component.Attributes.Values)}".ToUpperInvariant();
        return wenben.Contains("RES") || wenben.Contains("电阻");
    }

    private static bool IsGroundNet(string net)
    {
        string guifanhuaJieguo = net.ToUpperInvariant();
        return guifanhuaJieguo == "GND" || guifanhuaJieguo == "AGND" || guifanhuaJieguo == "PGND" || guifanhuaJieguo == "DGND" || guifanhuaJieguo == "VSS"
            || guifanhuaJieguo.EndsWith("GND", StringComparison.Ordinal) || guifanhuaJieguo.StartsWith("GND_", StringComparison.Ordinal) || guifanhuaJieguo.Contains("GROUND");
    }

    private static bool IsPowerNet(string net)
    {
        string guifanhuaJieguo = net.Trim().TrimStart('+','-').ToUpperInvariant();
        return Regex.IsMatch(guifanhuaJieguo,@"^(?:\d+(?:V\d*|\.\d+V)|V(?:CC|DD|BUS|BAT|IN)(?:\d+|_\d+V\d*)?|PWR(?:_\d+V\d*)?)$");
    }

    private static bool TryDetectButton(ConnectedPin cp, List<(SchematicComponent Component, SchematicPin Pin)> others, SchematicComponent controller,
        Dictionary<string, List<(SchematicComponent Component, SchematicPin Pin)>> pinsByNet, out bool toGround, out string evidence)
    {
        toGround = false; evidence = "";
        foreach (var (component, yinjiao) in others)
        {
            if (component.Reference.Equals(controller.Reference, StringComparison.OrdinalIgnoreCase) || !IsSwitch(component)) continue;
            foreach (SchematicPin other in component.Pins)
            {
                if (string.Equals(other.Number, yinjiao.Number, StringComparison.OrdinalIgnoreCase)) continue;
                string? otherNet = other.Net;
                if (string.IsNullOrWhiteSpace(otherNet) || otherNet == cp.Net) continue;
                if (IsGroundNet(otherNet)) { toGround = true; evidence = $"网络 {cp.Net} 接 {component.Reference}（{component.Name}）的 {yinjiao.Name}，另一端经网络 {otherNet} 接地"; return true; }
                if (IsPowerNet(otherNet)) { toGround = false; evidence = $"网络 {cp.Net} 接 {component.Reference}（{component.Name}）的 {yinjiao.Name}，另一端经网络 {otherNet} 接电源"; return true; }
            }
        }
        return false;
    }

    private static bool TryDetectLed(ConnectedPin cp, List<(SchematicComponent Component, SchematicPin Pin)> others, SchematicComponent controller,
        Dictionary<string, List<(SchematicComponent Component, SchematicPin Pin)>> pinsByNet, out string evidence)
    {
        evidence = "";
        foreach (var (component, yinjiao) in others)
        {
            if (component.Reference.Equals(controller.Reference, StringComparison.OrdinalIgnoreCase)) continue;
            if (IsLed(component) && czgdyj(component, yinjiao, pinsByNet, out string directSupplyNet))
            {
                evidence = $"网络 {cp.Net} 接 {component.Reference}（{component.Name}）的 {yinjiao.Name}，LED 另一端经网络 {directSupplyNet} 到 GND/电源";
                return true;
            }
            if (!IsResistor(component)) continue;
            foreach (SchematicPin resistorOther in component.Pins)
            {
                if (string.Equals(resistorOther.Number, yinjiao.Number, StringComparison.OrdinalIgnoreCase)) continue;
                if (string.IsNullOrWhiteSpace(resistorOther.Net) || resistorOther.Net == cp.Net) continue;
                if (!pinsByNet.TryGetValue(resistorOther.Net, out var ledNetPins)) continue;
                foreach (var (led, ledPin) in ledNetPins)
                {
                    if (led.Reference.Equals(component.Reference, StringComparison.OrdinalIgnoreCase) || !IsLed(led)) continue;
                    if (!czgdyj(led, ledPin, pinsByNet, out string ledSupplyNet)) continue;
                    evidence = $"网络 {cp.Net} 经 {component.Reference}（{component.Name}）的 {yinjiao.Name} → {resistorOther.Name}、网络 {resistorOther.Net} → {led.Reference}（{led.Name}）的 {ledPin.Name}，LED 另一端经网络 {ledSupplyNet} 到 GND/电源";
                    return true;
                }
            }
        }
        return false;
    }

    private static bool czgdyj(SchematicComponent led, SchematicPin inputPin, Dictionary<string, List<(SchematicComponent Component, SchematicPin Pin)>> pinsByNet, out string supplyNet)
    {
        supplyNet = "";
        if (led.Pins.Count < 2) return false;
        foreach (SchematicPin other in led.Pins.Where(p => !string.Equals(p.Number, inputPin.Number, StringComparison.OrdinalIgnoreCase)))
        {
            if (string.IsNullOrWhiteSpace(other.Net) || other.Net == inputPin.Net) continue;
            if (!IsGroundNet(other.Net) && !IsPowerNet(other.Net)) continue;
            supplyNet = other.Net;
            return true;
        }
        return false;
    }
}
