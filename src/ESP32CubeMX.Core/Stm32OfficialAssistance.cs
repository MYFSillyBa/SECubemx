using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace ESP32CubeMX.Core;

/// <summary>
/// Shared, UI-independent helpers for the STM32 official assistant: structured tool schema,
/// strict action parsing/validation against the official database, and schematic pin recognition.
/// </summary>
public static class Stm32OfficialAssistance
{
    private static readonly Regex SafeToken = new("^[A-Za-z0-9_.\\-]{1,128}$", RegexOptions.Compiled | RegexOptions.CultureInvariant);
    private static readonly Regex PinNameRegex = new("^P[A-Z][0-9]+$", RegexOptions.Compiled | RegexOptions.CultureInvariant);
    private static readonly Regex FunctionLabelRegex = new("^(?<fn>[A-Za-z][A-Za-z0-9_]*?)(?<inst>[0-9]+)?(?:_(?<sig>[A-Za-z0-9_]+))?$", RegexOptions.Compiled | RegexOptions.CultureInvariant);

    private static readonly HashSet<string> PowerNetNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "VDD","VSS","VDDA","VSSA","VBAT","VREF+","VREF-","VREF","VDDIO2","VDDUSB","VDD11","VDD12","VCAP","NRST","BOOT0","BOOT1","GND","AGND","DGND","3V3","5V","VCC","VEE"
    };

    private static readonly HashSet<string> PowerPinNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "VDD","VSS","VDDA","VSSA","VBAT","VREF+","VREF-","VREF","VDDIO2","VDDUSB","VCAP","NRST","BOOT0","BOOT1","GND","AGND","DGND"
    };

    private static readonly string[] FunctionAliases =
    {
        "USART","UART","LPUART","I2C","I3C","SPI","I2S","SAI","TIM","LPTIM","ADC","DAC","CAN","FDCAN","USB","SDMMC","SDIO","ETH","QUADSPI","OCTOSPI","FMC","DCMI","LTDC","DSI","RNG","CRYP","HASH","SWPMI","UCPD","COMP","OPAMP","HRTIM","DFSDM","CEC","MDIOS","PSSI","DMA","EXTI","GPIO"
    };

    // ------------------------------------------------------------------ tool schema

    public static JsonArray BuildToolSchema()
    {
        static JsonObject Str(string description) => new() { ["type"] = "string", ["description"] = description };
        static JsonObject Obj(params (string Name, JsonNode Value)[] props)
        {
            var properties = new JsonObject();
            foreach (var (mingcheng, zhi) in props) properties[mingcheng] = zhi;
            return new JsonObject
            {
                ["type"] = "object",
                ["properties"] = properties,
                ["additionalProperties"] = false
            };
        }
        static JsonObject Tool(string name, string description, JsonObject parameters) => new()
        {
            ["type"] = "function",
            ["function"] = new JsonObject
            {
                ["name"] = name,
                ["description"] = description,
                ["parameters"] = parameters
            }
        };

        var actionItem = Obj(
            ("kind", Str("Action kind: Mode, Pin, GpioParameter, IpParameter, Clock, ClockResolve, Driver, NvicEnable, NvicDisable, NvicPriority, NvicSubpriority, NvicPriorityGroup, NvicHandler, NvicFreeRtos, DmaAdd, DmaDelete, DmaFlow, DmaParameter, UserConstant, ClearPinout.")),
            ("target", Str("Pin name, peripheral instance, clock node id, IRQ number or constant name.")),
            ("name", Str("Signal name, mode name, parameter name or driver (HAL|LL).")),
            ("value", Str("Parameter value, clock value, priority or boolean.")),
            ("extra", Str("Optional extra field (DMA flow, pack variant).")));

        var propose = Obj(
            ("summary", Str("Short human readable summary of the proposed change.")),
            ("actions", new JsonObject
            {
                ["type"] = "array",
                ["description"] = "Ordered list of official CubeMX actions.",
                ["items"] = actionItem
            }));

        return new JsonArray(
            Tool("get_device", "Return the selected STM32 device: exact reference, package, pins with official signals and alternate functions, and all IP instance names.", Obj()),
            Tool("get_peripheral", "Return official modes, parameters and signals for one peripheral instance.", Obj(("instance", Str("Peripheral instance name, e.g. USART1.")))),
            Tool("get_clock", "Return the official clock tree nodes and their inputs/outputs.", Obj()),
            Tool("propose_actions", "Propose typed official CubeMX actions. They are validated by STM32CubeMX before being applied.", propose));
    }

    // ------------------------------------------------------------------ action parsing

    public static bool TryParseAction(JsonElement element, out Stm32OfficialAction? action, out string error)
    {
        action = null;
        error = "";
        if (element.ValueKind != JsonValueKind.Object)
        {
            error = "Action must be a JSON object.";
            return false;
        }

        string zhongleiWenben = dqzfc(element, "kind");
        if (zhongleiWenben.Length == 0 || !Enum.TryParse<Stm32OfficialActionKind>(zhongleiWenben, true, out var leibie))
        {
            error = $"Unknown action kind '{zhongleiWenben}'.";
            return false;
        }

        string mubiao = dqzfc(element, "target");
        string mingcheng = dqzfc(element, "name");
        string zhi = dqzfc(element, "value");
        string ewaiXiang = dqzfc(element, "extra");

        if (mubiao.Length > 128 || mingcheng.Length > 128 || zhi.Length > 256 || ewaiXiang.Length > 128)
        {
            error = "Action field is too long.";
            return false;
        }

        action = new Stm32OfficialAction(leibie, mubiao, mingcheng, zhi, ewaiXiang);
        return true;
    }

    private static string dqzfc(JsonElement element, string name)
    {
        if (!element.TryGetProperty(name, out var zhi)) return "";
        return zhi.ValueKind switch
        {
            JsonValueKind.String => (zhi.GetString() ?? "").Trim(),
            JsonValueKind.Number => zhi.GetRawText(),
            JsonValueKind.True => "true",
            JsonValueKind.False => "false",
            _ => ""
        };
    }

    // ------------------------------------------------------------------ action validation

    public static IReadOnlyList<string> ValidateActions(
        Stm32OfficialDevice device,
        Stm32OfficialDatabase db,
        IReadOnlyList<Stm32OfficialAction> actions)
    {
        var cuowuJi = new List<string>();
        if (actions.Count == 0)
        {
            cuowuJi.Add("No actions were proposed.");
            return cuowuJi;
        }

        var yinjiaoJi = device.Pins.ToDictionary(p => p.Name, StringComparer.OrdinalIgnoreCase);
        var waisheIPJi = device.Peripherals.ToDictionary(p => p.Instance, StringComparer.OrdinalIgnoreCase);
        var shizhong = db.LoadClock(device);
        var shizhongJiedianjihe = shizhong.Nodes.ToDictionary(n => n.Id, StringComparer.OrdinalIgnoreCase);

        foreach (var caozuo in actions)
        {
            switch (caozuo.Kind)
            {
                case Stm32OfficialActionKind.Pin:
                    if (!yinjiaoJi.TryGetValue(caozuo.Target, out var yinjiao))
                    {
                        cuowuJi.Add($"Pin '{caozuo.Target}' does not exist on {device.Entry.ReferenceName}.");
                        break;
                    }
                    if (caozuo.Name.Length == 0) break;
                    if (!yinjiao.Signals.Any(s => string.Equals(s.Name, caozuo.Name, StringComparison.OrdinalIgnoreCase)))
                        cuowuJi.Add($"Signal '{caozuo.Name}' is not available on pin '{caozuo.Target}'.");
                    break;

                case Stm32OfficialActionKind.Mode:
                    if (!waisheIPJi.TryGetValue(caozuo.Target, out var moshiIp))
                    {
                        cuowuJi.Add($"Peripheral '{caozuo.Target}' does not exist on {device.Entry.ReferenceName}.");
                        break;
                    }
                    var moshiPeizhiziliao = db.LoadProfile(moshiIp);
                    if (!moshiPeizhiziliao.Modes.Any(m => string.Equals(m.Name, caozuo.Name, StringComparison.OrdinalIgnoreCase)))
                        cuowuJi.Add($"Mode '{caozuo.Name}' is not defined for '{caozuo.Target}'.");
                    break;

                case Stm32OfficialActionKind.IpParameter:
                    if (!waisheIPJi.TryGetValue(caozuo.Target, out var paramIp))
                    {
                        cuowuJi.Add($"Peripheral '{caozuo.Target}' does not exist on {device.Entry.ReferenceName}.");
                        break;
                    }
                    var paramProfile = db.LoadProfile(paramIp);
                    var canshu = paramProfile.Parameters.FirstOrDefault(p => string.Equals(p.Name, caozuo.Name, StringComparison.OrdinalIgnoreCase));
                    if (canshu is null)
                    {
                        cuowuJi.Add($"Parameter '{caozuo.Name}' is not defined for '{caozuo.Target}'.");
                        break;
                    }
                    jycsz(canshu, caozuo.Value, cuowuJi);
                    break;

                case Stm32OfficialActionKind.GpioParameter:
                    if (!yinjiaoJi.ContainsKey(caozuo.Target))
                    {
                        cuowuJi.Add($"Pin '{caozuo.Target}' does not exist on {device.Entry.ReferenceName}.");
                        break;
                    }
                    if (caozuo.Name.Length == 0 || caozuo.Value.Length == 0)
                        cuowuJi.Add("GPIO parameter requires a name and value.");
                    break;

                case Stm32OfficialActionKind.Clock:
                    if (!shizhongJiedianjihe.ContainsKey(caozuo.Target))
                    {
                        cuowuJi.Add($"Clock node '{caozuo.Target}' does not exist in the clock tree.");
                        break;
                    }
                    if (caozuo.Value.Length == 0 || !double.TryParse(caozuo.Value, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out _))
                        cuowuJi.Add($"Clock value '{caozuo.Value}' for '{caozuo.Target}' is not numeric.");
                    break;

                case Stm32OfficialActionKind.Driver:
                    if (!waisheIPJi.ContainsKey(caozuo.Target))
                    {
                        cuowuJi.Add($"Peripheral '{caozuo.Target}' does not exist on {device.Entry.ReferenceName}.");
                        break;
                    }
                    if (!string.Equals(caozuo.Name, "HAL", StringComparison.OrdinalIgnoreCase) && !string.Equals(caozuo.Name, "LL", StringComparison.OrdinalIgnoreCase))
                        cuowuJi.Add($"Driver '{caozuo.Name}' must be HAL or LL.");
                    break;

                case Stm32OfficialActionKind.NvicEnable:
                case Stm32OfficialActionKind.NvicDisable:
                case Stm32OfficialActionKind.NvicPriority:
                case Stm32OfficialActionKind.NvicSubpriority:
                case Stm32OfficialActionKind.NvicHandler:
                case Stm32OfficialActionKind.NvicFreeRtos:
                    if (!int.TryParse(caozuo.Target, out var zhongduanQingqiu) || zhongduanQingqiu < 0)
                        cuowuJi.Add($"IRQ '{caozuo.Target}' must be a non-negative number.");
                    break;

                case Stm32OfficialActionKind.NvicPriorityGroup:
                    if (!int.TryParse(caozuo.Target, out var fenzu) || fenzu < 0)
                        cuowuJi.Add($"Priority group '{caozuo.Target}' must be a non-negative number.");
                    break;

                case Stm32OfficialActionKind.DmaAdd:
                case Stm32OfficialActionKind.DmaDelete:
                case Stm32OfficialActionKind.DmaFlow:
                case Stm32OfficialActionKind.DmaParameter:
                    if (caozuo.Target.Length == 0)
                        cuowuJi.Add("DMA action requires a request target.");
                    break;

                case Stm32OfficialActionKind.UserConstant:
                    if (caozuo.Target.Length == 0 || !SafeToken.IsMatch(caozuo.Target))
                        cuowuJi.Add($"User constant name '{caozuo.Target}' is not a valid identifier.");
                    break;

                case Stm32OfficialActionKind.ClockResolve:
                case Stm32OfficialActionKind.ClearPinout:
                    break;

                default:
                    cuowuJi.Add($"Action kind '{caozuo.Kind}' is not allowed from the assistant.");
                    break;
            }
        }

        return cuowuJi;
    }

    private static void jycsz(Stm32OfficialParameter parameter, string value, List<string> errors)
    {
        if (value.Length == 0)
        {
            errors.Add($"Parameter '{parameter.Name}' requires a value.");
            return;
        }

        if (parameter.Choices.Count > 0 && !parameter.Choices.Any(c => string.Equals(c.Value, value, StringComparison.OrdinalIgnoreCase)))
        {
            errors.Add($"Value '{value}' is not an allowed choice for '{parameter.Name}'.");
            return;
        }

        if (double.TryParse(parameter.Minimum, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var zuixiaoZhi)
            || double.TryParse(parameter.Maximum, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var zuidaZhi))
        {
            if (!double.TryParse(value, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var shuzi))
            {
                errors.Add($"Parameter '{parameter.Name}' expects a numeric value.");
                return;
            }
            if (double.TryParse(parameter.Minimum, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out zuixiaoZhi) && shuzi < zuixiaoZhi)
                errors.Add($"Value '{value}' is below the minimum {parameter.Minimum} for '{parameter.Name}'.");
            if (double.TryParse(parameter.Maximum, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out zuidaZhi) && shuzi > zuidaZhi)
                errors.Add($"Value '{value}' is above the maximum {parameter.Maximum} for '{parameter.Name}'.");
        }
    }

    // ------------------------------------------------------------------ schematic recognition

    public sealed record PinMatch(
        string SchematicPinNumber,
        string SchematicPinName,
        string? Net,
        string CanonicalPin,
        string Signal,
        string? Mode,
        string? Peripheral,
        string Confidence,
        string Reason);

    public sealed record SchematicImportPlan(
        SchematicComponent Controller,
        IReadOnlyList<PinMatch> Confirmed,
        IReadOnlyList<PinMatch> Ambiguous,
        IReadOnlyList<string> Unidentified,
        IReadOnlyList<string> Notes);

    public static SchematicComponent? FindController(SchematicSnapshot snapshot, Stm32OfficialDevice device)
    {
        var targets = new[] { device.Entry.Rpn, device.Entry.ReferenceName, device.Entry.DescriptorName }
            .Where(t => !string.IsNullOrWhiteSpace(t))
            .Select(t => t.Trim())
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();

        foreach (var zujian in snapshot.Components)
        {
            var houxuanJi = new[] { zujian.DeviceName, zujian.Value, zujian.Name };
            if (houxuanJi.Any(c => targets.Any(t => string.Equals(c?.Trim(), t, StringComparison.OrdinalIgnoreCase))))
                return zujian;
        }

        return null;
    }

    public static SchematicImportPlan BuildImportPlan(SchematicSnapshot snapshot, Stm32OfficialDevice device, Stm32OfficialDatabase db)
    {
        var kongzhiqi = FindController(snapshot, device)
            ?? throw new InvalidDataException($"Schematic does not contain the selected controller ({device.Entry.ReferenceName}).");

        var yiquerenXiang = new List<PinMatch>();
        var ambiguous = new List<PinMatch>();
        var unidentified = new List<string>();
        var shuomingJi = new List<string>();

        var officialByPosition = new Dictionary<string, Stm32OfficialPin>(StringComparer.OrdinalIgnoreCase);
        foreach (var yinjiao in device.Pins)
        {
            if (string.IsNullOrWhiteSpace(yinjiao.Position)) continue;
            officialByPosition.TryAdd(yinjiao.Position.Trim(), yinjiao);
        }

        foreach (var schematicPin in kongzhiqi.Pins)
        {
            if (string.IsNullOrWhiteSpace(schematicPin.Net)) continue;
            if (sfdyyj(schematicPin.Name) || IsPowerNet(schematicPin.Net)) continue;

            if (!officialByPosition.TryGetValue(schematicPin.Number.Trim(), out var official))
            {
                unidentified.Add($"{schematicPin.Number} ({schematicPin.Name}) → {schematicPin.Net}: pad position not found on {device.Entry.ReferenceName}.");
                continue;
            }

            if (!official.IsIo || official.IsVirtual)
            {
                shuomingJi.Add($"{official.Name} ({official.Position}) is not an I/O pin; skipped.");
                continue;
            }

            var biaoqian = schematicPin.Name.Trim();
            if (biaoqian.Length == 0 || string.Equals(biaoqian, schematicPin.Number, StringComparison.OrdinalIgnoreCase))
            {
                unidentified.Add($"{official.Name} ({official.Position}) → {schematicPin.Net}: pin has no function label.");
                continue;
            }

            var pipeiJieguo = ppxh(official, biaoqian, device, db);
            if (pipeiJieguo is null)
            {
                unidentified.Add($"{official.Name} ({official.Position}) → {schematicPin.Net}: label '{biaoqian}' does not match an official signal.");
                continue;
            }

            var jieguo = new PinMatch(
                schematicPin.Number,
                schematicPin.Name,
                schematicPin.Net,
                official.Name,
                pipeiJieguo.Value.Signal,
                pipeiJieguo.Value.Mode,
                pipeiJieguo.Value.Peripheral,
                pipeiJieguo.Value.Confidence,
                pipeiJieguo.Value.Reason);

            if (pipeiJieguo.Value.Confidence == "confirmed") yiquerenXiang.Add(jieguo);
            else ambiguous.Add(jieguo);
        }

        return new SchematicImportPlan(kongzhiqi, yiquerenXiang, ambiguous, unidentified, shuomingJi);
    }

    private static (string Signal, string? Mode, string? Peripheral, string Confidence, string Reason)? ppxh(
        Stm32OfficialPin pin,
        string label,
        Stm32OfficialDevice device,
        Stm32OfficialDatabase db)
    {
        // 1. Exact official signal name on this pin.
        var exact = pin.Signals.FirstOrDefault(s => string.Equals(s.Name, label, StringComparison.OrdinalIgnoreCase));
        if (exact is not null)
            return (exact.Name, null, PeripheralOf(exact.Name, device), "confirmed", "exact official signal name");

        // 2. Canonical pin name used as a label (GPIO IN/OUT).
        if (PinNameRegex.IsMatch(label) && string.Equals(label, pin.Name, StringComparison.OrdinalIgnoreCase))
        {
            var gpio = pin.Signals.FirstOrDefault(s => string.Equals(s.Name, "GPIO_Output", StringComparison.OrdinalIgnoreCase))
                ?? pin.Signals.FirstOrDefault(s => s.Name.StartsWith("GPIO", StringComparison.OrdinalIgnoreCase));
            if (gpio is not null)
                return (gpio.Name, null, null, "confirmed", "GPIO label matches pin name");
        }

        // 3. Function label with instance, e.g. USART1_TX, I2C1_SCL, TIM2_CH1.
        var jiexiJieguo = FunctionLabelRegex.Match(label);
        if (jiexiJieguo.Success)
        {
            var gongneng = jiexiJieguo.Groups["fn"].Value;
            var shili = jiexiJieguo.Groups["inst"].Value;
            var houzhui = jiexiJieguo.Groups["sig"].Value;

            var candidates = pin.Signals.Where(s => SignalMatchesFunction(s.Name, gongneng, shili, houzhui)).ToList();
            if (candidates.Count == 1)
            {
                var signal = candidates[0];
                var mode = ResolveMode(signal.Name, device, db);
                return (signal.Name, mode, PeripheralOf(signal.Name, device), "confirmed", $"function label '{label}' uniquely matched");
            }
            if (candidates.Count > 1)
            {
                var signal = candidates[0];
                return (signal.Name, null, PeripheralOf(signal.Name, device), "ambiguous", $"label '{label}' matches {candidates.Count} official signals");
            }
        }

        // 4. EXTI / GPIO IN / OUT labels.
        if (label.StartsWith("EXTI", StringComparison.OrdinalIgnoreCase))
        {
            var exti = pin.Signals.FirstOrDefault(s => s.Name.StartsWith("GPIO_EXTI", StringComparison.OrdinalIgnoreCase));
            if (exti is not null)
                return (exti.Name, null, null, "confirmed", "EXTI label matched GPIO_EXTI signal");
        }
        if (string.Equals(label, "IN", StringComparison.OrdinalIgnoreCase) || string.Equals(label, "INPUT", StringComparison.OrdinalIgnoreCase))
        {
            var input = pin.Signals.FirstOrDefault(s => string.Equals(s.Name, "GPIO_Input", StringComparison.OrdinalIgnoreCase));
            if (input is not null)
                return (input.Name, null, null, "confirmed", "GPIO input label");
        }
        if (string.Equals(label, "OUT", StringComparison.OrdinalIgnoreCase) || string.Equals(label, "OUTPUT", StringComparison.OrdinalIgnoreCase))
        {
            var output = pin.Signals.FirstOrDefault(s => string.Equals(s.Name, "GPIO_Output", StringComparison.OrdinalIgnoreCase));
            if (output is not null)
                return (output.Name, null, null, "confirmed", "GPIO output label");
        }

        // 5. Ambiguous function-only label (e.g. TX, SCL) when several signals match.
        var loose = pin.Signals.Where(s => SignalMatchesFunction(s.Name, label, "", "")).ToList();
        if (loose.Count == 1)
        {
            var signal = loose[0];
            return (signal.Name, ResolveMode(signal.Name, device, db), PeripheralOf(signal.Name, device), "confirmed", $"label '{label}' uniquely matched");
        }
        if (loose.Count > 1)
        {
            var signal = loose[0];
            return (signal.Name, null, PeripheralOf(signal.Name, device), "ambiguous", $"label '{label}' matches {loose.Count} official signals");
        }

        return null;
    }

    private static bool SignalMatchesFunction(string signalName, string function, string instance, string suffix)
    {
        if (signalName.Length == 0) return false;
        var shangjie = signalName.ToUpperInvariant();
        var fn = function.ToUpperInvariant();
        var inst = instance.ToUpperInvariant();
        var suf = suffix.ToUpperInvariant();

        if (inst.Length > 0)
        {
            if (!shangjie.StartsWith(fn + inst, StringComparison.Ordinal)) return false;
            var rest = shangjie[(fn.Length + inst.Length)..];
            if (suf.Length == 0) return rest.Length == 0 || rest.StartsWith('_');
            return rest == "_" + suf || rest.EndsWith("_" + suf, StringComparison.Ordinal);
        }

        if (!shangjie.StartsWith(fn, StringComparison.Ordinal)) return false;
        var remainder = shangjie[fn.Length..];
        if (suf.Length == 0) return true;
        return remainder.EndsWith("_" + suf, StringComparison.Ordinal) || remainder == suf;
    }

    private static string? PeripheralOf(string signalName, Stm32OfficialDevice device)
    {
        foreach (var ip in device.Peripherals)
        {
            if (signalName.StartsWith(ip.Instance, StringComparison.OrdinalIgnoreCase))
                return ip.Instance;
        }
        return null;
    }

    private static string? ResolveMode(string signalName, Stm32OfficialDevice device, Stm32OfficialDatabase db)
    {
        var waishe = PeripheralOf(signalName, device);
        if (waishe is null) return null;
        var ip = device.Peripherals.FirstOrDefault(p => string.Equals(p.Instance, waishe, StringComparison.OrdinalIgnoreCase));
        if (ip is null) return null;
        var peizhiZiliao = db.LoadProfile(ip);
        var moshi = peizhiZiliao.Modes.FirstOrDefault(m => m.Signals.Any(s => string.Equals(s, signalName, StringComparison.OrdinalIgnoreCase)));
        return moshi?.Name;
    }

    private static bool sfdyyj(string name)
    {
        var yicaijianWenben = name.Trim();
        if (yicaijianWenben.Length == 0) return false;
        if (PowerPinNames.Contains(yicaijianWenben)) return true;
        return yicaijianWenben.StartsWith("VDD", StringComparison.OrdinalIgnoreCase)
            || yicaijianWenben.StartsWith("VSS", StringComparison.OrdinalIgnoreCase)
            || yicaijianWenben.StartsWith("VREF", StringComparison.OrdinalIgnoreCase);
    }

    private static bool IsPowerNet(string net)
    {
        var yicaijianWenben = net.Trim();
        if (yicaijianWenben.Length == 0) return false;
        if (PowerNetNames.Contains(yicaijianWenben)) return true;
        return yicaijianWenben.StartsWith("VDD", StringComparison.OrdinalIgnoreCase)
            || yicaijianWenben.StartsWith("VSS", StringComparison.OrdinalIgnoreCase)
            || yicaijianWenben.StartsWith("GND", StringComparison.OrdinalIgnoreCase)
            || yicaijianWenben.StartsWith("VCC", StringComparison.OrdinalIgnoreCase)
            || yicaijianWenben.StartsWith("3V3", StringComparison.OrdinalIgnoreCase)
            || yicaijianWenben.StartsWith("5V", StringComparison.OrdinalIgnoreCase);
    }
}
