using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace ESP32CubeMX.Core;

// These records represent the static STM32 HAL2 DFP metadata, not a HAL1 IOC recipe.
// A physical position may have multiple bonds; a supply pad may have many positions.
// Keep those facts distinct rather than treating pad names as unique package positions.
public sealed record Stm32Hal2DiePad(string Name,string Type,string PinType,string Function,string Port,int? Index,
    JsonElement IoStructure,string PowerSource)
{
    public bool IsGpio => Type=="gpio" && PinType=="I/O";
}
public sealed record Stm32Hal2Signal(string Name,string Instance,string DiePad,string FunctionType,string FunctionId,
    int? Alternate,JsonElement Raw);
public sealed record Stm32Hal2Bond(string DiePad,string Position,JsonElement Sharing)
{
    public bool HasSharing => Sharing.ValueKind is not (JsonValueKind.Undefined or JsonValueKind.Null);
}
public sealed record Stm32Hal2Position(string Position,IReadOnlyList<Stm32Hal2Bond> Bonds);
public sealed record Stm32Hal2Route(string Position,string DiePad,string Signal,int? Alternate=null);

public sealed class Stm32Hal2Pinout
{
    public string SchemaVersion { get; }
    public string Version { get; }
    public string PackageName { get; }
    public string PackageType { get; }
    public string DieName { get; }
    // Keep the vendor's declared count, even when fewer user_gpio signal records exist
    // (e.g. shared oscillators or reset pads). Never infer package ball count from it.
    public int? DeclaredIoCount { get; }
    public IReadOnlyDictionary<string,Stm32Hal2DiePad> DiePads { get; }
    public IReadOnlyList<Stm32Hal2Signal> Signals { get; }
    public IReadOnlyList<Stm32Hal2Bond> Bonds { get; }
    public IReadOnlyList<Stm32Hal2Position> Positions { get; }
    private readonly IReadOnlyDictionary<string,Stm32Hal2Position> byPosition;
    private readonly ILookup<string,Stm32Hal2Signal> byPad;
    private readonly ILookup<string,Stm32Hal2Bond> bondsByPad;
    internal Stm32Hal2Pinout(string schema,string version,string package,string packageType,string die,int? declaredIoCount,
        IReadOnlyDictionary<string,Stm32Hal2DiePad> pads,Stm32Hal2Signal[] signals,Stm32Hal2Bond[] bonds,
        IReadOnlyList<string> positions)
    {
        SchemaVersion=schema;Version=version;PackageName=package;PackageType=packageType;DieName=die;DeclaredIoCount=declaredIoCount;
        DiePads=pads;Signals=signals;Bonds=bonds;
        var grouped=bonds.ToLookup(b=>b.Position,StringComparer.Ordinal);
        Positions=positions.Select(p=>new Stm32Hal2Position(p,grouped[p].ToArray())).ToArray();
        byPosition=Positions.ToDictionary(p=>p.Position,StringComparer.Ordinal);
        byPad=signals.ToLookup(s=>s.DiePad,StringComparer.Ordinal);
        bondsByPad=bonds.ToLookup(b=>b.DiePad,StringComparer.Ordinal);
    }

    public IReadOnlyList<Stm32Hal2Signal> SignalsForPad(string pad)=>byPad[pad].ToArray();

    /// <summary>Read-only physical representation for the existing catalog renderer.
    /// Every package position is retained (including a BGA ball with no bond).
    /// For alias bonds, maintain each actual pad name/position. No HAL1 mode or default AF is inferred.</summary>
    public IReadOnlyList<Stm32OfficialPin> ToOfficialPins()
    {
        var jieguo=new List<Stm32OfficialPin>();
        foreach(var p in Positions)
        {
            if(p.Bonds.Count==0)
            {
                jieguo.Add(new("NC",p.Position,"NC",[],"HAL2_READ_ONLY"));
                continue;
            }
            foreach(var b in p.Bonds)
            {
                var hanpan=DiePads[b.DiePad];
                var routes=byPad[hanpan.Name].Select(s=>new Stm32OfficialSignal(s.Name,s.FunctionType=="user_gpio"?"Input,Output":"",s.Alternate)).Distinct().ToArray();
                // Signal modes other than plain GPIO must NOT be borrowed from legacy family XML.
                // Variant is an explicit read-only marker; the HAL2 workspace itself is also read-only.
                jieguo.Add(new(hanpan.Name,p.Position,hanpan.IsGpio?"I/O":hanpan.PinType=="I/O"?"FIXED I/O":hanpan.PinType, routes,"HAL2_READ_ONLY"));
            }
        }
        return jieguo;
    }

    /// <summary>Checks package-level route identity and conflict, not a full HAL2 configuration.
    /// Additional/analog/shared/unknown routes are visible in data but deliberately not accepted
    /// for edits here. No mode requirements, power domains, ownership or code generation assumed.</summary>
    public IReadOnlyList<string> ValidatePhysicalRoutes(IEnumerable<Stm32Hal2Route> routes)
    {
        var cuowuJi=new List<string>();var usedPositions=new HashSet<string>(StringComparer.Ordinal);
        var usedPads=new HashSet<string>(StringComparer.Ordinal);
        var usedSignals=new HashSet<string>(StringComparer.Ordinal);
        foreach(var r in routes)
        {
            if(!byPosition.TryGetValue(r.Position,out var p)||!p.Bonds.Any(b=>b.DiePad==r.DiePad))
            {cuowuJi.Add($"Unbonded or wrong package position: {r.Position}/{r.DiePad}");continue;}
            if(!usedPositions.Add(r.Position)||!usedPads.Add(r.DiePad))
            {cuowuJi.Add($"Duplicate physical route: {r.Position}/{r.DiePad}");continue;}
            if(p.Bonds.Count!=1||p.Bonds[0].HasSharing||bondsByPad[r.DiePad].Count()!=1||!DiePads[r.DiePad].IsGpio)
            {cuowuJi.Add($"Ambiguous, shared or non-GPIO pad requires additional HAL2 constraints: {r.DiePad}");continue;}
            var pipeiJieguoJi=byPad[r.DiePad].Where(s=>s.Name==r.Signal&&s.Alternate==r.Alternate).ToArray();
            if(pipeiJieguoJi.Length!=1)
            {cuowuJi.Add($"No unique exact signal/AF on {r.Position}/{r.DiePad}: {r.Signal}");continue;}
            var s=pipeiJieguoJi[0];
            if((s.FunctionType!="user_gpio"||r.Alternate is not null)&&(s.FunctionType!="alternate"||s.Alternate is null||s.Alternate is <0 or >15))
            {cuowuJi.Add($"Unsupported or non-exclusive pin function: {r.Signal}");continue;}
            if(s.FunctionType=="alternate"&&!usedSignals.Add(s.Name))
                cuowuJi.Add($"Duplicate peripheral signal (sharing not inferred): {s.Name}");
        }
        return cuowuJi;
    }
}

public sealed record Stm32Hal2ProtocolSignal(string Signal,string Role);
public sealed record Stm32Hal2Protocol(string Type,string Version,IReadOnlyList<string> Modes,
    IReadOnlyList<Stm32Hal2ProtocolSignal> Signals,JsonElement IndexedSignals,JsonElement Raw);
public sealed record Stm32Hal2Connection(string Kind,string Id,string Peripheral,string ResourceId,string IpSignal,
    string Direction,string Source,IReadOnlyList<string> Destinations,string ConnectedInstance="")
{
    // These are descriptive interconnections, NOT HAL request constants/IRQ numbers.
    public bool IsInterrupt=>Kind is "interrupt" or "wake_up interrupt";
    public bool IsDma=>Kind is "dma request" or "dma trigger";
}
public sealed record Stm32Hal2Peripheral(string Name,string Id,string Type,string EntityType,string Version,
    string ConfigurationName,string DigitalName,string Parent,IReadOnlyList<string> Children,
    IReadOnlyList<Stm32Hal2ProtocolSignal> PinSignals,IReadOnlyList<Stm32Hal2Protocol> Protocols,
    IReadOnlyList<Stm32Hal2Connection> Connections,JsonElement Features,JsonElement Resources,JsonElement Raw);

public sealed class Stm32Hal2Peripherals
{
    public string SchemaVersion { get; }
    public string Version { get; }
    public IReadOnlyList<Stm32Hal2Peripheral> Peripherals { get; }
    public JsonElement AnalogInterconnections { get; }
    private readonly IReadOnlyDictionary<string,Stm32Hal2Peripheral> byName;
    internal Stm32Hal2Peripherals(string schema,string version,Stm32Hal2Peripheral[] peripherals,JsonElement analog)
    {
        SchemaVersion=schema;Version=version;Peripherals=peripherals;AnalogInterconnections=analog;
        byName=peripherals.ToDictionary(p=>p.Name,StringComparer.Ordinal);
    }
    public Stm32Hal2Peripheral? Find(string name)=>byName.GetValueOrDefault(name);
    public IEnumerable<Stm32Hal2Connection> Interrupts=>Peripherals.SelectMany(p=>p.Connections).Where(c=>c.IsInterrupt);
    public IEnumerable<Stm32Hal2Connection> DmaConnections=>Peripherals.SelectMany(p=>p.Connections).Where(c=>c.IsDma);
    public IEnumerable<Stm32Hal2Peripheral> ExtiControllers=>Peripherals.Where(p=>p.Type=="exti");
    public IEnumerable<Stm32Hal2Peripheral> DmaControllers=>Peripherals.Where(p=>p.Type is "dma" or "dmamux");
    public IReadOnlyList<Stm32OfficialIp> ToOfficialIps()=>Peripherals.Where(p=>p.EntityType is "peripheral" or "peripheralBlock")
        .Select(p=>new Stm32OfficialIp(p.Type.ToUpperInvariant(),p.Name,p.Version,"HAL2_READ_ONLY")).ToArray();
    public Stm32OfficialIpProfile ProfileFor(string instance)
    {
        var p=Find(instance)??throw new ArgumentException("Unknown HAL2 peripheral: "+instance,nameof(instance));
        var ip=new Stm32OfficialIp(p.Type.ToUpperInvariant(),p.Name,p.Version,"HAL2_READ_ONLY");
        // Protocol modes and protocol-level signal roles are descriptive only. The source
        // does not specify which roles are required for a particular protocol mode nor the
        // corresponding HAL2 project parameter IDs/defaults. Never pass them to HAL1 editing.
        return new(ip,[],[],p.PinSignals.Select(s=>s.Signal).Distinct(StringComparer.Ordinal).ToArray(),
            "", "HAL2 static descriptor only; configuration constraints and generation are not yet verified.", [],[]);
    }
}

/// <summary>Pure System.Text.Json parser for ST's public DFP descriptors (no Java or vendor runtime).
/// The caller must resolve exact package/pinout and die/peripherals associations via the PDSC.
/// Documents can be disposed immediately after parsing; retained optional metadata is cloned.</summary>
public static partial class Stm32Hal2Metadata
{
    private static JsonElement Require(JsonElement obj,string key,JsonValueKind kind)
    {
        if(obj.ValueKind!=JsonValueKind.Object||!obj.TryGetProperty(key,out var v)||v.ValueKind!=kind)
            throw new InvalidDataException("Missing or invalid HAL2 "+key+" ("+kind+")");
        return v;
    }
    private static JsonElement Optional(JsonElement obj,string key)=>obj.ValueKind==JsonValueKind.Object&&obj.TryGetProperty(key,out var v)?v:default;
    private static string Text(JsonElement obj,string key)
    {
        var v=Require(obj,key,JsonValueKind.String);var wenben=v.GetString()??"";
        if(wenben.Length==0)throw new InvalidDataException("Empty HAL2 "+key);
        return wenben;
    }
    private static string Str(JsonElement obj,string key)
    {
        var v=Optional(obj,key);return v.ValueKind==JsonValueKind.String?v.GetString()??"":v.ValueKind==JsonValueKind.Number?v.GetRawText():"";
    }
    private static int? Number(JsonElement obj,string key)
    {var v=Optional(obj,key);return v.ValueKind==JsonValueKind.Number&&v.TryGetInt32(out var n)?n:null;}
    private static JsonElement Keep(JsonElement obj,string key)
    {var v=Optional(obj,key);return v.ValueKind==JsonValueKind.Undefined?default:v.Clone();}
    private static JsonElement[] Items(JsonElement obj,string key,bool required=false)
    {
        var v=Optional(obj,key);
        if(v.ValueKind==JsonValueKind.Undefined&&!required)return [];
        if(v.ValueKind!=JsonValueKind.Array)throw new InvalidDataException("Invalid HAL2 array "+key);
        return v.EnumerateArray().ToArray();
    }
    private static string[] Strings(JsonElement obj,string key,bool required=false)=>
        Items(obj,key,required).Select(x=>x.ValueKind==JsonValueKind.String?x.GetString()??"":throw new InvalidDataException("Non-string HAL2 "+key)).ToArray();
    private static string Schema(JsonElement root)
    {
        string banben=Text(root,"schema_version");
        if(!banben.StartsWith("1.",StringComparison.Ordinal))throw new NotSupportedException("Unsupported HAL2 descriptor schema: "+banben);
        return banben;
    }
    private static void Distinct(IEnumerable<string> keys,string kind)
    {
        var yijianXiang=new HashSet<string>(StringComparer.Ordinal);
        foreach(string jian in keys)if(jian.Length==0||!yijianXiang.Add(jian))throw new InvalidDataException($"Empty or duplicate HAL2 {kind}: {jian}");
    }

    public static Stm32Hal2Pinout LoadPinout(string path)
    {using var shujuliu=File.OpenRead(path);using var wendang=JsonDocument.Parse(shujuliu);return ReadPinout(wendang.RootElement);}
    public static Stm32Hal2Peripherals LoadPeripherals(string path)
    {using var shujuliu=File.OpenRead(path);using var wendang=JsonDocument.Parse(shujuliu);return ReadPeripherals(wendang.RootElement);}

    public static Stm32Hal2Pinout ReadPinout(JsonElement root)
    {
        var jiegouMoshi=Schema(root);var c=Require(root,"characteristics",JsonValueKind.Object);
        var positions=Strings(root,"package_pins",true);Distinct(positions,"package position");
        var properties=Require(root,"die_pads",JsonValueKind.Object).EnumerateObject().ToArray();
        Distinct(properties.Select(p=>p.Name),"die pad");
        var hanpanJi=properties.ToDictionary(p=>p.Name,p=>new Stm32Hal2DiePad(p.Name,Text(p.Value,"type"),Text(p.Value,"pin_type"),
            Str(p.Value,"function"),Str(p.Value,"port"),Number(p.Value,"index"),Keep(p.Value,"io_structure"),Str(p.Value,"power_source")),StringComparer.Ordinal);
        var fengzhuangShezhi=positions.ToHashSet(StringComparer.Ordinal);
        var bonds=Items(root,"bonds",true).Select(b=>new Stm32Hal2Bond(Text(b,"die_pad"),Text(b,"position"),Keep(b,"sharing"))).ToArray();
        foreach(var b in bonds)
            if(!hanpanJi.ContainsKey(b.DiePad)||!fengzhuangShezhi.Contains(b.Position))throw new InvalidDataException($"Unknown die pad or position in bond {b.DiePad}/{b.Position}");
        Distinct(bonds.Select(b=>b.DiePad+"\u001f"+b.Position),"bond identity");
        var xinhaoJi=new List<Stm32Hal2Signal>();
        foreach(var yuansu in Items(root,"signals",true))
        {
            string hanpan=Text(yuansu,"die_pad");
            if(!hanpanJi.ContainsKey(hanpan))throw new InvalidDataException("Signal references unknown die pad: "+hanpan);
            var f=Require(yuansu,"function",JsonValueKind.Object);
            string leibie=Text(f,"type"),biaoshi=Str(f,"id");
            var pipeiJieguo=Regex.Match(biaoshi,@"^AF(\d+)$",RegexOptions.CultureInvariant);
            int? alternate=leibie=="alternate"&&pipeiJieguo.Success&&int.TryParse(pipeiJieguo.Groups[1].Value,NumberStyles.None,CultureInfo.InvariantCulture,out int fuyongGongneng)?fuyongGongneng:null;
            xinhaoJi.Add(new(Text(yuansu,"name"),Text(yuansu,"instance"),hanpan,leibie,biaoshi,alternate,yuansu.Clone()));
        }
        return new(jiegouMoshi,Str(root,"version"),Text(c,"package_name"),Text(c,"package_type"),Text(c,"die_name"),Number(c,"NbIOs"),
            hanpanJi,xinhaoJi.ToArray(),bonds,positions);
    }

    public static Stm32Hal2Peripherals ReadPeripherals(JsonElement root)
    {
        var jiegouMoshi=Schema(root);
        var all=new List<Stm32Hal2Peripheral>();
        foreach(var p in Items(root,"peripherals",true))
        {
            var protocols=Items(p,"protocols").Select(q=>new Stm32Hal2Protocol(Text(q,"type"),Str(q,"version"),
                Strings(q,"modes"),Items(q,"signals").Select(s=>new Stm32Hal2ProtocolSignal(Text(s,"signal"),Str(s,"type"))).ToArray(),
                Keep(q,"indexed_signals"),q.Clone())).ToArray();
            var yinjiaoJi=Items(p,"pinout_signals").Select(s=>new Stm32Hal2ProtocolSignal(Text(s,"name"),Str(s,"id"))).ToArray();
            string mingcheng=Text(p,"name");
            var connections=Items(p,"interconnect").Select(c=>new Stm32Hal2Connection(Text(c,"type"),Str(c,"id"),
                mingcheng,Str(c,"resource_id"),Str(c,"ip_signal"),Str(c,"direction"),Str(c,"source"),Strings(c,"source_destination"),Str(c,"instance"))).ToArray();
            // 1.8.0 descriptor (G5/H7P) does not have an id; name alone is declared.
            all.Add(new(mingcheng,Str(p,"id"),Text(p,"peripheralType"),Text(p,"entityType"),Str(p,"peripheralVersionNum"),
                Str(p,"configurationName"),Str(p,"digitalName"),Str(p,"parent"),Strings(p,"children"),
                yinjiaoJi,protocols,connections,Keep(p,"features"),Keep(p,"resources"),p.Clone()));
        }
        Distinct(all.Select(x=>x.Name),"peripheral name");
        return new(jiegouMoshi,Str(root,"version"),all.ToArray(),Keep(root,"analogInterconnections"));
    }
}
