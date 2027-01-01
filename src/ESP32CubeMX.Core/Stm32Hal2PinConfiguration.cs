using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace ESP32CubeMX.Core;

/// <summary>Explicit electrical intent. OutputPushPull is always low speed in this
/// profile; InitialHigh is mandatory for output and must be absent on input.</summary>
public sealed record Stm32Hal2GpioSettings(string Mode,string Pull,bool? InitialHigh);

/// <summary>Versioned pin-routing intent, NOT a full HAL project,
/// peripheral mode, or register/firmware generator. Reject routes not witnessed on this SKU.</summary>
public sealed class Stm32Hal2PinConfiguration
{
    private const string Format = Stm32ProjectFileFormat.Hal2Format;
    private const int MaxBytes = 1024 * 1024;
    private static readonly JsonSerializerOptions Json = new()
    {
        WriteIndented = true, MaxDepth = 16, UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        RespectRequiredConstructorParameters = true, RespectNullableAnnotations = true
    };
    private sealed record Document(string Format, string Device, string OrderCode, string Context,
        string Package, string Die, string DescriptorFingerprint, Stm32Hal2Route[] Routes, Dictionary<string,Stm32Hal2GpioSettings>? Gpio = null);
    private readonly IReadOnlyDictionary<string,Stm32Hal2Route[]> candidates;
    private List<Stm32Hal2Route> routes = [];
    private Dictionary<string,Stm32Hal2GpioSettings> gpio = new(StringComparer.Ordinal);
    private sealed record State(List<Stm32Hal2Route> Routes, Dictionary<string,Stm32Hal2GpioSettings> Gpio);
    private readonly LinkedList<State> history = new();
    private readonly string fingerprint;
    // Exact bytes read/saved by this editor. Do not silently replace a different valid project.
    private string? savedPath;
    private byte[]? savedDigest;
    private readonly Stm32Hal2Catalog catalog;
    public Stm32Hal2DeviceEntry Entry { get; }
    public string OrderCode { get; }
    public string Context { get; }
    public IReadOnlyList<Stm32Hal2Route> Routes => routes.AsReadOnly();
    public bool CanUndo => history.Count > 0;

    public static Stm32Hal2PinConfiguration Create(Stm32Hal2Catalog catalog, Stm32Hal2DeviceEntry entry,
        string orderCode, string context) => new(catalog, entry, orderCode, context);
    private Stm32Hal2PinConfiguration(Stm32Hal2Catalog catalog, Stm32Hal2DeviceEntry selected, string order, string context)
    {
        this.catalog=catalog;
        Entry = catalog.ResolveEntry(selected.Id)
            ?? throw new InvalidDataException("所选器件不属于当前 HAL2 数据包。");
        if (!Entry.OrderCodes.Contains(order, StringComparer.Ordinal))
            throw new InvalidDataException("必须选择此器件的完整型号。");
        bool single = (Entry.PackName,Entry.PackVersion) is ("stm32c5xx_dfp","2.2.0") or ("stm32h7pxx_dfp","2.0.0");
        bool multi = (Entry.PackName,Entry.PackVersion) == ("stm32g5xx_dfp","2.0.0");
        if (context != "NoTZ" || !(single && Entry.ExecutionEngines.Count == 0 || multi && Entry.ExecutionEngines.Count(e =>
            e.Name == "NoTZ" && e.TrustZone == "false" && e.Security == "TZ-disabled") == 1))
            throw new NotSupportedException("仅支持已核实的无 TrustZone 上下文；此安全域或数据包只读。");
        OrderCode = order; Context = context;
        var hashes = new List<string> { Entry.Id, Entry.Package, Entry.DieName, order, context };
        string dqlj(string kind, string schema)
        {
            var path = catalog.ResolveDescriptor(Entry,kind)
                ?? throw new InvalidDataException("缺少此器件的 HAL2 描述：" + kind);
            var d = Entry.Descriptors[kind];
            if (d.ActualSchemaVersion != schema || d.ActualVersion != d.Version)
                throw new NotSupportedException("未核实的 HAL2 描述版本：" + kind);
            hashes.Add(kind); hashes.Add(d.RelativePath);
            return path;
        }
        // Hash and parse the same bytes, so changing a pack on disk cannot bind a
        // route to different metadata within this transaction.
        T Read<T>(string kind, string schema, Func<JsonElement,T> read)
        {
            string path = dqlj(kind,schema);
            using var fs = new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.Read);
            if (fs.Length > 32L*1024*1024) throw new InvalidDataException("HAL2 描述过大。");
            hashes.Add(Convert.ToHexString(SHA256.HashData(fs))); fs.Position = 0;
            using var wendang = JsonDocument.Parse(fs,new JsonDocumentOptions { MaxDepth=128 });
            if (!wendang.RootElement.TryGetProperty("schema_version",out var shijiJiegoumoshi) || shijiJiegoumoshi.GetString()!=schema ||
                !wendang.RootElement.TryGetProperty("version",out var banben) || banben.GetString()!=Entry.Descriptors[kind].Version)
                throw new InvalidDataException("HAL2 描述在打开目录后发生了变化。");
            return read(wendang.RootElement);
        }
        var yinjiaoJi = Read("pinout","1.0.0",Stm32Hal2Metadata.ReadPinout);
        var waisheIPJi = Read("peripherals",Entry.PackName=="stm32c5xx_dfp"?"1.12.0":"1.8.0",Stm32Hal2Metadata.ReadPeripherals);
        var lim = Read("limitations","1.1.0",Stm32Hal2Metadata.ReadLimitations).For(order)
            ?? throw new InvalidDataException("缺少此具体型号的外设限制记录。");
        if (yinjiaoJi.PackageName != Entry.Package || yinjiaoJi.DieName != Entry.DieName)
            throw new InvalidDataException("封装或裸片与目录不一致。");
        fingerprint = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(string.Join("\n",hashes))));
        var removed = lim.RemovedPeripherals.ToHashSet(StringComparer.OrdinalIgnoreCase);
        bool Supported(Stm32Hal2Peripheral? ip) => ip != null && !removed.Contains(ip.Name) && !removed.Contains(ip.Id) &&
            (string.IsNullOrEmpty(ip.Parent) || !removed.Contains(ip.Parent));
        var bondCounts = yinjiaoJi.Bonds.ToLookup(b=>b.DiePad,StringComparer.Ordinal);
        var biaoge = new Dictionary<string,Stm32Hal2Route[]>(StringComparer.Ordinal);
        foreach (var pos in yinjiaoJi.Positions)
        {
            if (pos.Bonds.Count != 1 || pos.Bonds[0].HasSharing) continue;
            var hanpan = yinjiaoJi.DiePads[pos.Bonds[0].DiePad];
            if (!hanpan.IsGpio || hanpan.Index is not (>=0 and <=15) || hanpan.Port.Length != 1 || hanpan.Port[0] is <'A' or >'Z' ||
                hanpan.Name != "P"+hanpan.Port+hanpan.Index.Value.ToString(CultureInfo.InvariantCulture) ||
                bondCounts[hanpan.Name].Count()!=1 || hanpan.PowerSource!="VDD" || hanpan.Function.Length!=0) continue;
            var duankou = waisheIPJi.Find("GPIO"+hanpan.Port);
            if (!Supported(duankou) || duankou!.Type!="gpio" || duankou.Features.ValueKind!=JsonValueKind.Object ||
                !duankou.Features.TryGetProperty("SEC_CFG",out var sec) || !sec.TryGetInt32(out int cfg) ||
                (single ? cfg!=0 : cfg is not (0 or 1))) continue;
            // The DFP explicitly marks implemented bits, including unbonded port bits.
            if (!duankou.Features.TryGetProperty("EN_IO",out var mask) || mask.ValueKind!=JsonValueKind.String ||
                mask.GetString() is not string weiJi || !weiJi.StartsWith("16'h",StringComparison.OrdinalIgnoreCase) ||
                !ushort.TryParse(weiJi.AsSpan(4),NumberStyles.AllowHexSpecifier,CultureInfo.InvariantCulture,out var yiQiyong) ||
                (yiQiyong & (1 << hanpan.Index.Value))==0) continue;
            var xinhaoJi = yinjiaoJi.SignalsForPad(hanpan.Name);
            if (xinhaoJi.Any(s=>s.Name.StartsWith("RCC_OSC",StringComparison.Ordinal) ||
                s.Name.StartsWith("DEBUG_JT",StringComparison.Ordinal) || s.Name is "DEBUG_SWDIO" or "DEBUG_SWCLK" ||
                s.Name.Contains("NRST",StringComparison.Ordinal) || s.Name.Contains("BOOT0",StringComparison.Ordinal))) continue;
            bool sfhxx(Stm32Hal2Signal s)
            {
                if (s.FunctionType=="user_gpio") return s.Instance==duankou.Name && s.Name=="GPIO" && s.Alternate==null &&
                    duankou.PinSignals.Any(a=>a.Signal==s.Name);
                if (s.FunctionType!="alternate" || s.Alternate is not (>=0 and <=15) ||
                    s.Instance is "DEBUG" or "TRACE" or "RCC" or "PWR" or "GTZC") return false;
                var ip=waisheIPJi.Find(s.Instance);
                return Supported(ip) && ip!.PinSignals.Any(a=>a.Signal==s.Name);
            }
            var xuanxiang=xinhaoJi.GroupBy(s=>(s.Name,s.Alternate)).Where(g=>g.Count()==1 && sfhxx(g.First()))
                .Select(g=>new Stm32Hal2Route(pos.Position,hanpan.Name,g.Key.Name,g.Key.Alternate)).ToArray();
            if (xuanxiang.Length>0) biaoge.Add(pos.Position,xuanxiang);
        }
        candidates = biaoge;
    }

    public IReadOnlyList<Stm32Hal2Route> Candidates(string position) =>
        candidates.TryGetValue(position,out var zhiJi) ? Array.AsReadOnly(zhiJi) : Array.Empty<Stm32Hal2Route>();

    private void Check(IReadOnlyList<Stm32Hal2Route> value)
    {
        var positions = new HashSet<string>(); var hanpanJi = new HashSet<string>(); var usedSignals = new HashSet<string>();
        foreach (var luyou in value)
        {
            if (luyou is null || luyou.Position is null || !candidates.TryGetValue(luyou.Position,out var xuanxiang) ||
                !xuanxiang.Contains(luyou))
                throw new InvalidDataException("此封装、具体型号或上下文不支持所选引脚/信号。");
            if (!positions.Add(luyou.Position) || !hanpanJi.Add(luyou.DiePad))
                throw new InvalidDataException("同一物理引脚不能重复分配。");
            if (luyou.Alternate!=null && !usedSignals.Add(luyou.Signal))
                throw new InvalidDataException("该复用信号已由另一个引脚使用："+luyou.Signal);
        }
    }
    // These exact PPN/RPN/package triples were compiled against their native HAL2 SDKs.
    // No global default: even supported routes do not gain settings until explicitly set.
    private bool ElectricalProfile => Stm32Hal2GpioTargets.Matches(Entry,OrderCode,Context);
    public bool SupportsGpioSettings(string position) => ElectricalProfile &&
        routes.Any(r=>r.Position==position && r.Signal=="GPIO" && r.Alternate==null);
    public Stm32Hal2GpioSettings? GetGpio(string position) => gpio.GetValueOrDefault(position);
    public void SetGpio(string position, Stm32Hal2GpioSettings settings)
    {
        if (!SupportsGpioSettings(position) || settings==null || settings.Pull is not ("None" or "Up" or "Down") ||
            !(settings.Mode=="Input" && settings.InitialHigh==null ||
              settings.Mode=="OutputPushPull" && settings.InitialHigh.HasValue))
            throw new InvalidDataException("此具体型号、引脚路径或显式 GPIO 电气参数组合未得到确认。");
        if (GetGpio(position)==settings) return;
        var xiayiXiang=new Dictionary<string,Stm32Hal2GpioSettings>(gpio,StringComparer.Ordinal){ [position]=settings };
        Remember(); gpio=xiayiXiang;
    }
    private void Remember()
    {
        if (history.Count>=64) history.RemoveFirst();
        history.AddLast(new State(routes,gpio));
    }
    private void Replace(List<Stm32Hal2Route> next)
    {
        Check(next);
        Remember();
        gpio=next.Where(r=>r.Signal=="GPIO" && r.Alternate==null && gpio.ContainsKey(r.Position))
            .ToDictionary(r=>r.Position,r=>gpio[r.Position],StringComparer.Ordinal);
        routes=next;
    }
    public void Assign(Stm32Hal2Route route)
    {
        ArgumentNullException.ThrowIfNull(route);
        if (routes.Contains(route)) return;
        var xiayiXiang = routes.Where(r=>r.Position!=route.Position).ToList(); xiayiXiang.Add(route); Replace(xiayiXiang);
    }
    public bool Remove(string position)
    {
        var xiayiXiang=routes.Where(r=>r.Position!=position).ToList();
        if (xiayiXiang.Count==routes.Count) return false;
        Replace(xiayiXiang); return true;
    }
    public bool Undo()
    {
        if (history.Last is not {} last) return false;
        routes=last.Value.Routes; gpio=last.Value.Gpio; history.RemoveLast(); return true;
    }
    private static string FullPath(string path,bool read=false)
    {
        var full=Path.GetFullPath(path);
        if (!Path.GetExtension(full).Equals(".stmx",StringComparison.OrdinalIgnoreCase) && !(read && Path.GetExtension(full).Equals(".stm2mx",StringComparison.OrdinalIgnoreCase)))
            throw new InvalidDataException("请使用 STM32 工程扩展名 .stmx。旧 .stm2mx 仅可读取。");
        return full;
    }
    private static Document dqwd(string path, out byte[] digest)
    {

        using var fs=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.Read);
        Stm32ProjectFileFormat.Require(path,Stm32ProjectFormat.Hal2);
        if (fs.Length>MaxBytes) throw new InvalidDataException("HAL2 引脚工程过大。");
        try
        {
            digest=SHA256.HashData(fs); fs.Position=0;
            var zhi=JsonSerializer.Deserialize<Document>(fs,Json);
            if(zhi?.Format!=Format || zhi.Routes is null || zhi.Routes.Length>1024)
                throw new InvalidDataException("不是支持的 SECubemx HAL2 引脚工程。");
            return zhi;
        }
        catch(JsonException yichang){throw new InvalidDataException("HAL2 引脚工程格式错误。",yichang);}
    }
    public void Save(string path) => SaveTo(path,bindEditor:true);

    // A generated project contains the current configuration, but exporting it must
    // not change the file identity/digest guarding the open editor's own project.
    internal void WriteSnapshot(string path) => SaveTo(path,bindEditor:false);

    private void SaveTo(string path,bool bindEditor)
    {
        var full=FullPath(path);
        string canonical=OperatingSystem.IsWindows()?full.ToUpperInvariant():full;
        string mutexName="SECubemx.HAL2.Save."+Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(canonical)));
        using var menkong=new Mutex(false,mutexName);
        bool entered;
        try{entered=menkong.WaitOne(TimeSpan.FromSeconds(2));}catch(AbandonedMutexException){entered=true;}
        if(!entered)throw new IOException("另一窗口正在保存此工程。请稍后重试或另存为。");
        try
        {
            bool same=bindEditor&&string.Equals(savedPath,full,OperatingSystem.IsWindows()?StringComparison.OrdinalIgnoreCase:StringComparison.Ordinal);
            bool exists=File.Exists(full);
            if(exists&&!same)throw new InvalidDataException("目标已是另一个工程。请选择未使用的文件名另存为；不会覆盖已有工程。");
            if(!exists&&same)throw new InvalidDataException("原工程已在外部移动或删除。请选择新文件名另存为，或重新打开工程。");
            using var guard=exists?new FileStream(full,FileMode.Open,FileAccess.Read,FileShare.Read|FileShare.Delete):null;
            if(guard!=null && (guard.Length>MaxBytes||savedDigest is null||!SHA256.HashData(guard).AsSpan().SequenceEqual(savedDigest)))
                throw new InvalidDataException("磁盘上的工程已被另一窗口或程序修改。你的编辑仍在当前窗口；请另存为新文件，或重新打开磁盘版本。");
            var wendang=new Document(Format,Entry.Id,OrderCode,Context,Entry.Package,Entry.DieName,fingerprint,routes.ToArray(),gpio);
            byte[] zijie=JsonSerializer.SerializeToUtf8Bytes(wendang,Json);
            if(zijie.Length>MaxBytes)throw new InvalidDataException("HAL2 引脚工程超过可读取大小。");
            string tmp=Path.Combine(Path.GetDirectoryName(full)!,"."+Guid.NewGuid().ToString("N")+".tmp");
            try
            {
                using(var fs=new FileStream(tmp,FileMode.CreateNew,FileAccess.Write,FileShare.None)){fs.Write(zijie);fs.Flush(true);}
                // Windows MoveFileEx cannot replace this still-open file; keep the named writer mutex held.
                guard?.Dispose();
                File.Move(tmp,full,exists);
                if(bindEditor){savedPath=full;savedDigest=SHA256.HashData(zijie);}
            }
            finally{if(File.Exists(tmp))File.Delete(tmp);}
        }
        finally{menkong.ReleaseMutex();}
    }

    public static Stm32Hal2PinConfiguration Load(Stm32Hal2Catalog catalog, string path)
    {
        string full=FullPath(path,true);
        var wendang=dqwd(full,out var zhaiyao);
        var qijian=catalog.ResolveEntry(wendang.Device)
            ?? throw new InvalidDataException("当前目录不包含工程指定的器件和数据包版本。");
        var jieguo=Create(catalog,qijian,wendang.OrderCode,wendang.Context);
        if(wendang.Package!=qijian.Package || wendang.Die!=qijian.DieName || wendang.DescriptorFingerprint!=jieguo.fingerprint)
            throw new InvalidDataException("工程记录的封装、数据包或描述指纹不匹配。");
        jieguo.Check(wendang.Routes); jieguo.routes=wendang.Routes.ToList();
        if (wendang.Gpio is {} shezhi)
        {
            if(shezhi.Count>wendang.Routes.Length) throw new InvalidDataException("GPIO 设置与工程引脚数量不一致。");
            foreach(var peidui in shezhi) jieguo.SetGpio(peidui.Key,peidui.Value);
            jieguo.history.Clear();
        }
        jieguo.savedPath=full;jieguo.savedDigest=zhaiyao;
        return jieguo;
    }
}
