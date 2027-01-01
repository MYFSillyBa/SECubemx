using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

namespace ESP32CubeMX.Core;

/// <summary>Standalone, offline HAL generator. An IOC is input, not a command script.
/// Only configurations with an implemented hardware/SDK renderer can be emitted.</summary>
public static partial class Stm32NativeProjectGenerator
{
    private static readonly StringComparer Eq = StringComparer.OrdinalIgnoreCase;
    private static readonly UTF8Encoding Utf8 = new(false);
    private const string ManifestPath = ".secubemx-native/manifest.json";
    private sealed record Spec(string Reference, string Family, string Define, string Startup, string Cpu,
        string Flags, int FlashK, uint RamBase, int RamK);
    // Deliberately bounded target/linker profiles, not a guessed mapping for all chips.
    // SRAM excludes CCM/backup RAM; H7 uses the AXI SRAM bank, not DTCM.
    private static readonly Spec[] Devices =
    [
        new("STM32F103C8Tx","F1","STM32F103xB","stm32f103xb","Cortex-M3","-mcpu=cortex-m3 -mthumb",64,0x20000000,20),
        new("STM32F103RBTx","F1","STM32F103xB","stm32f103xb","Cortex-M3","-mcpu=cortex-m3 -mthumb",128,0x20000000,20),
        new("STM32F407VGTx","F4","STM32F407xx","stm32f407xx","Cortex-M4","-mcpu=cortex-m4 -mthumb -mfpu=fpv4-sp-d16 -mfloat-abi=hard",1024,0x20000000,128),
        new("STM32F407ZGTx","F4","STM32F407xx","stm32f407xx","Cortex-M4","-mcpu=cortex-m4 -mthumb -mfpu=fpv4-sp-d16 -mfloat-abi=hard",1024,0x20000000,128),
        new("STM32F407VETx","F4","STM32F407xx","stm32f407xx","Cortex-M4","-mcpu=cortex-m4 -mthumb -mfpu=fpv4-sp-d16 -mfloat-abi=hard",512,0x20000000,128),
        new("STM32H723VGTx","H7","STM32H723xx","stm32h723xx","Cortex-M7","-mcpu=cortex-m7 -mthumb -mfpu=fpv5-d16 -mfloat-abi=hard",1024,0x24000000,320),
        new("STM32H723ZGTx","H7","STM32H723xx","stm32h723xx","Cortex-M7","-mcpu=cortex-m7 -mthumb -mfpu=fpv5-d16 -mfloat-abi=hard",1024,0x24000000,320),
        new("STM32H743ZITx","H7","STM32H743xx","stm32h743xx","Cortex-M7","-mcpu=cortex-m7 -mthumb -mfpu=fpv5-d16 -mfloat-abi=hard",2048,0x24000000,512),
        new("STM32H743VITx","H7","STM32H743xx","stm32h743xx","Cortex-M7","-mcpu=cortex-m7 -mthumb -mfpu=fpv5-d16 -mfloat-abi=hard",2048,0x24000000,512),
        new("STM32G474RETx","G4","STM32G474xx","stm32g474xx","Cortex-M4","-mcpu=cortex-m4 -mthumb -mfpu=fpv4-sp-d16 -mfloat-abi=hard",512,0x20000000,128),
        new("STM32G071RBTx","G0","STM32G071xx","stm32g071xx","Cortex-M0+","-mcpu=cortex-m0plus -mthumb",128,0x20000000,36),
        new("STM32L476RGTx","L4","STM32L476xx","stm32l476xx","Cortex-M4","-mcpu=cortex-m4 -mthumb -mfpu=fpv4-sp-d16 -mfloat-abi=hard",1024,0x20000000,96)
    ];
    public static IReadOnlyList<string> SupportedReferenceNames => Devices.Select(s=>s.Reference).ToArray();

    public static Task<Stm32OfficialRun> GenerateAsync(Stm32OfficialDatabase db, Stm32OfficialProject project,
        string output, Action<string>? progress = null, CancellationToken cancellationToken = default)
        => Task.Run(() => Generate(db, project, output, progress, cancellationToken));

    private static Stm32OfficialRun Generate(Stm32OfficialDatabase db, Stm32OfficialProject project, string output,
        Action<string>? progress, CancellationToken token)
    {
        try
        {
            ArgumentNullException.ThrowIfNull(db); ArgumentNullException.ThrowIfNull(project);
            token.ThrowIfCancellationRequested();
            if (string.IsNullOrWhiteSpace(project.VerifiedIoc) ||
                !string.Equals(project.VerifiedFingerprint, Stm32OfficialProjectStore.Fingerprint(project), StringComparison.Ordinal))
                throw Bad("The IOC must be validated for the current revision by the native configuration engine before generation.");
            var qijian = db.LoadDevice(project.DeviceId);
            var guige = Devices.FirstOrDefault(s=>Eq.Equals(s.Reference,qijian.Entry.ReferenceName))
                ?? throw Bad($"No verified standalone generator profile for {qijian.Entry.ReferenceName}; no files were generated.");
            if (!Eq.Equals(project.ReferenceName, qijian.Entry.ReferenceName) ||
                !Stm32IocDocument.MatchesReference(Stm32IocDocument.Parse(project.VerifiedIoc),qijian.Entry.ReferenceName))
                throw Bad("The IOC device does not match the selected part.");
            if (project.TrustZoneMode is not null || !string.IsNullOrWhiteSpace(project.ContextProjectName))
                throw Bad("Secure/multi-context projects do not have a standalone generator profile.");
            if (project.Toolchain is not ("CMake" or "MDK-ARM"))
                throw Bad("This native generator emits CMake/GCC or Keil MDK-ARM; this toolchain is not implemented.");
            if (project.Toolchain=="CMake" && !Eq.Equals(project.Compiler,"GCC"))
                throw Bad("CMake native generation currently supports GCC, not ST Arm Clang.");
            if (project.LibraryCopyMode is not ("copy all" or "copy only" or "copy as reference"))
                throw Bad("Unknown library copy mode; choose copy all, copy only or copy as reference.");
            if (project.Actions.Any(a=>a.Kind is Stm32OfficialActionKind.Driver or Stm32OfficialActionKind.PackEnable or
                Stm32OfficialActionKind.Context or Stm32OfficialActionKind.ContextProject or Stm32OfficialActionKind.UserConstant
                or Stm32OfficialActionKind.DmaAdd or Stm32OfficialActionKind.DmaFlow or Stm32OfficialActionKind.DmaParameter or
                Stm32OfficialActionKind.NvicFreeRtos or Stm32OfficialActionKind.NvicHandler))
                throw Bad("Native generator cannot emit this driver, pack, context, custom constant, DMA or interrupt customization.");
            var iocGongcheng = Stm32IocDocument.Parse(project.VerifiedIoc);
            if(IsModern(guige))CheckModernScope(guige,project,iocGongcheng);
            jcbzcioc(iocGongcheng);
            var kaifabao = czkfb(guige, project.FirmwarePath);
            var mingcheng = Stm32ProjectGenerator.SafeName(project.Name);
            if (mingcheng.Length>96 || !Regex.IsMatch(mingcheng,@"^[A-Za-z_][A-Za-z0-9_]*$"))
                throw Bad("Use an ASCII C identifier for the generated project name.");
            progress?.Invoke("Preparing native HAL sources and build files...");
            var generated = new Dictionary<string,byte[]>(Eq);
            void Text(string path,string data)=>generated.Add(path,Utf8.GetBytes(data));
            var moxing = dqmx(guige, qijian, iocGongcheng, project.VerifiedIoc);
            if(moxing.F1NoDebug && project.ConfirmedPeripheralModes is not null && project.ConfirmedPeripheralModes.TryGetValue("SYS",out var sysModes) &&
                sysModes.Any(m=>m is not ("No_Debug" or "SysTick")))
                throw Bad("F1 SYS No Debug conflicts with another confirmed SYS mode.");
            var coreIp = new HashSet<string>(["RCC","PWR","SYS","NVIC","DEBUG","GPIO"],Eq);
            foreach (var mode in project.ConfirmedPeripheralModes ?? new(Eq))
                if ((mode.Value?.Length??0)>0 && !coreIp.Contains(mode.Key) && !moxing.Uarts.Any(u=>Eq.Equals(u.Instance,mode.Key)) && !moxing.Buses.Any(b=>Eq.Equals(b.Instance,mode.Key))
                    && !(guige.Family=="H7"&&mode.Key=="MEMORYMAP"&&mode.Value!.SequenceEqual(new[]{"CurAppReg"},StringComparer.Ordinal)
                        && Read(iocGongcheng,"VP_MEMORYMAP_VS_MEMORYMAP.Mode")=="CurAppReg"))
                    throw Bad($"Confirmed mode on '{mode.Key}' is not implemented by native generation.");
            foreach (var mode in project.ConfirmedPeripheralModes ?? new(Eq))
            {
                if(moxing.Uarts.Any(u=>Eq.Equals(u.Instance,mode.Key)) && (mode.Value??[]).Any(v=>v!="Asynchronous"))
                    throw Bad($"Unsupported confirmed UART mode on '{mode.Key}'.");
                var zongxian=moxing.Buses.FirstOrDefault(b=>Eq.Equals(b.Instance,mode.Key));
                if(zongxian is not null && (mode.Value??[]).Any(v=>v!=(zongxian.Kind=="SPI"?"Full_Duplex_Master":"I2C")))
                    throw Bad($"Unsupported confirmed {zongxian.Kind} mode on '{mode.Key}'.");
            }
            var laiyuanWenjianjihe = new List<string>();
            void Source(string path,string data){Text(path,data);laiyuanWenjianjihe.Add(path);}
            foreach (var peidui in schal(guige, moxing, mingcheng, project.SplitPeripheralFiles))
            {
                if (peidui.Key.EndsWith(".c",StringComparison.Ordinal)) Source(peidui.Key,peidui.Value);
                else Text(peidui.Key,peidui.Value);
            }
            var qianzhui = Prefix(guige);
            var kaifabaoBuju = hqkfbbj(guige,kaifabao);
            Text($"Core/Inc/{qianzhui}_hal_conf.h",RenderHalConf(kaifabaoBuju, guige, moxing));
            var halLaiyuanjihe = SourceNames(kaifabaoBuju, guige, moxing.Modules);
            bool yinyong = project.LibraryCopyMode=="copy as reference";
            string sdkFile(string relative)
            {
                var safe = aqlj(kaifabao,relative); RefuseReparse(safe);
                if (!File.Exists(safe)) throw Bad($"Missing SDK file '{relative}'.");
                if (yinyong) return safe.Replace('\\','/');
                if (!generated.ContainsKey(relative))generated.Add(relative,File.ReadAllBytes(safe));
                return relative;
            }
            string devFolder = kaifabaoBuju.DeviceRelative;
            string halWenjianjia = kaifabaoBuju.HalRelative;
            string cmsis = kaifabaoBuju.CmsisRelative;
            var includes=new[]{ "Core/Inc", $"{halWenjianjia}/Inc", $"{cmsis}/Include", $"{devFolder}/Include" };
            if (yinyong)
                includes=includes.Select(p=>p=="Core/Inc"?p:aqlj(kaifabao,p).Replace('\\','/')).ToArray();
            else if(project.LibraryCopyMode=="copy all")
            {
                // Full installed library trees, not the entire SDK's projects/examples/BSP;
                // docs are not required to compile. Preserve source, binary libraries and
                // license files byte-exactly, and use the existing manifest for every copy.
                long libraryBytes=0;int libraryFiles=0;
                var ignoredDirs=new HashSet<string>(["docs","_htmresc",".git",".svn"],Eq);
                foreach(var rel in new[]{halWenjianjia,cmsis})
                {
                    var qidian=aqlj(kaifabao,rel);RefuseReparse(qidian);
                    var daichuliXiang=new Stack<string>();daichuliXiang.Push(qidian);
                    while(daichuliXiang.Count!=0)
                    {
                        token.ThrowIfCancellationRequested();
                        foreach(var file in Directory.EnumerateFileSystemEntries(daichuliXiang.Pop()))
                        {
                            token.ThrowIfCancellationRequested();
                            var attr=File.GetAttributes(file);
                            if((attr&FileAttributes.ReparsePoint)!=0)throw Bad("Linked SDK library file or directory is not safe to copy.");
                            if((attr&FileAttributes.Directory)!=0)
                            {
                                if(!ignoredDirs.Contains(Path.GetFileName(file)))daichuliXiang.Push(file);
                                continue;
                            }
                            var path=Path.GetRelativePath(kaifabao,file).Replace('\\','/');
                            checked{libraryBytes+=new FileInfo(file).Length;libraryFiles++;}
                            // Manifest rollback uses in-memory data; bound its memory requirements.
                            if(libraryBytes>512L*1024*1024||libraryFiles>20000)
                                throw Bad("Full SDK library copy exceeds the safe 512 MiB / 20000 file budget; choose copy only or copy as reference.");
                            sdkFile(path);
                        }
                    }
                }
            }
            else
            {
                // Keep license notices and original headers intact; copy selected sources only.
                foreach (var rel in new[]{ $"{halWenjianjia}/Inc", $"{cmsis}/Include", $"{devFolder}/Include" })
                    foreach (var file in Directory.EnumerateFiles(aqlj(kaifabao,rel),"*",new EnumerationOptions{RecurseSubdirectories=true,AttributesToSkip=FileAttributes.ReparsePoint}))
                    {
                        token.ThrowIfCancellationRequested();
                        var path=Path.GetRelativePath(kaifabao,file).Replace('\\','/');
                        if (path.EndsWith(".h",StringComparison.OrdinalIgnoreCase) || path.EndsWith(".txt",StringComparison.OrdinalIgnoreCase)
                            || path.EndsWith(".md",StringComparison.OrdinalIgnoreCase)) sdkFile(path);
                    }
                foreach (var rel in new[]{halWenjianjia,cmsis,devFolder})
                    foreach(var license in Directory.EnumerateFiles(aqlj(kaifabao,rel),"LICENSE*",SearchOption.TopDirectoryOnly))
                        sdkFile(Path.GetRelativePath(kaifabao,license).Replace('\\','/'));
            }
            var system = $"{devFolder}/Source/Templates/system_{qianzhui}.c";
            if(guige.Family=="H7" && File.Exists(aqlj(kaifabao,$"{devFolder}/Source/Templates/system_{qianzhui}_singlecore.c")))
                system=$"{devFolder}/Source/Templates/system_{qianzhui}_singlecore.c";
            var xitongWenjian = sdkFile(system);
            string startup = sdkFile($"{devFolder}/Source/Templates/{(project.Toolchain=="CMake"?"gcc":"arm")}/startup_{guige.Startup}.s");
            laiyuanWenjianjihe.Add(xitongWenjian);
            laiyuanWenjianjihe.AddRange(halLaiyuanjihe.Select(sdkFile));
            laiyuanWenjianjihe.Add(startup);
            if (project.Toolchain=="CMake")
            {
                Text("CMakeLists.txt",scyscmake(guige,mingcheng,laiyuanWenjianjihe,includes));
                Text("cmake/gcc-arm-none-eabi.cmake",NativeToolchain);
                Text("memory.ld",scljjb(guige));
            }
            else Text(mingcheng+".uvprojx",scyskeil(guige,mingcheng,laiyuanWenjianjihe,includes,moxing));
            Text(mingcheng+".ioc",project.VerifiedIoc);
            Text(mingcheng+".stmx",JsonSerializer.Serialize(project,new JsonSerializerOptions{
                WriteIndented=true,Converters={new JsonStringEnumConverter()}
            }));
            Text("README.md",RenderNativeReadme(guige, project, mingcheng, moxing, kaifabao));
            token.ThrowIfCancellationRequested();
            progress?.Invoke("Checking generated files and user-code protection...");
            ApplySafe(output,generated,token);
            return new(true,project.VerifiedIoc,
                $"SECubemx native HAL generation: {guige.Reference}, {project.Toolchain}; {generated.Count} managed files. No STM32CubeMX/Java process used."+(moxing.F1NoDebug?" Warning: SYS No Debug disables JTAG/SWD in the generated firmware; select Serial Wire to retain debugging.":""),[],Path.GetFullPath(output));
        }
        catch (OperationCanceledException)
        { return new(false,"","",["Native generation cancelled."]); }
        catch (Exception yichang) when(yichang is IOException or InvalidDataException or UnauthorizedAccessException or InvalidOperationException or ArgumentException or JsonException)
        { return new(false,"","",[yichang.Message]); }
    }

    private static InvalidDataException Bad(string message)=>new(message);
    private static string Prefix(Spec spec)=>"stm32"+spec.Family.ToLowerInvariant()+"xx";
    private static void jcbzcioc(IReadOnlyDictionary<string,string> values)
    {
        if (values.Any(p=>(p.Key.StartsWith("Dma.",StringComparison.OrdinalIgnoreCase) &&
                (p.Key.Contains("Request",StringComparison.OrdinalIgnoreCase)||p.Key.Contains("Instance",StringComparison.OrdinalIgnoreCase)) &&
                !string.IsNullOrWhiteSpace(p.Value)) ||
                (p.Key.StartsWith("Mcu.ThirdParty",StringComparison.OrdinalIgnoreCase) && p.Value is not ("" or "0"))))
            throw Bad("DMA/third-party components are not implemented by this native HAL renderer.");
        var coreIrqs=new HashSet<string>(["NonMaskableInt","HardFault","MemoryManagement","BusFault","UsageFault","SVCall","DebugMonitor","PendSV","SysTick"],Eq);
        foreach(var (k,v) in values.Where(p=>p.Key.StartsWith("NVIC.",StringComparison.OrdinalIgnoreCase) && p.Key.EndsWith("_IRQn",StringComparison.OrdinalIgnoreCase)))
            if(!coreIrqs.Contains(k[5..^5]) && v.StartsWith("true:",StringComparison.OrdinalIgnoreCase))
                throw Bad($"Native generator does not yet emit enabled IRQ '{k}'.");
        var fenzu=Read(values,"NVIC.PriorityGroup");
        if(fenzu is not (null or "" or "NVIC_PRIORITYGROUP_4")) throw Bad("Non-default NVIC priority grouping is unsupported.");
    }

    private static string? Read(IReadOnlyDictionary<string,string> v,params string[] keys)
    {
        foreach(var jian in keys)
        {
            var x=Stm32IocDocument.GetValue(v,jian);
            if(!string.IsNullOrWhiteSpace(x))return x.Trim();
        }
        return null;
    }
    private static int dqzs(IReadOnlyDictionary<string,string> v,int min,int max,int fallback,params string[] keys)
    {
        var wenben=Read(v,keys);
        if(wenben is null) return fallback;
        if(!int.TryParse(wenben,NumberStyles.Integer,CultureInfo.InvariantCulture,out int n)||n<min||n>max)
            throw Bad($"Unsupported numeric value '{wenben}' for {keys[0]}.");
        return n;
    }
    private static bool IsOn(string? value)=>value is "1" or "true" or "True" or "ENABLE" or "Enabled";
    private static string Pick(string? value,string fallback,params string[] allowed)
    {
        if (value is null)return fallback;
        if (!allowed.Contains(value,StringComparer.Ordinal))throw Bad($"Unsupported configuration value '{value}'.");
        return value;
    }

    private sealed record SdkLayout(string Root,string CmsisRelative,string DeviceRelative,string HalRelative);
    private static SdkLayout hqkfbbj(Spec spec,string sdk)
        =>new(sdk,"Drivers/CMSIS",$"Drivers/CMSIS/Device/ST/STM32{spec.Family}xx",$"Drivers/STM32{spec.Family}xx_HAL_Driver");
    private static bool sfkfb(Spec spec,string path)
    {
        if(!Directory.Exists(path))return false;
        var l=hqkfbbj(spec,path);
        return File.Exists(Path.Combine(path,l.HalRelative,"Inc",Prefix(spec)+"_hal_conf_template.h"))
            && File.Exists(Path.Combine(path,l.DeviceRelative,"Include",Prefix(spec)+".h"))
            && File.Exists(Path.Combine(path,l.DeviceRelative,"Source/Templates/gcc","startup_"+spec.Startup+".s"))
            && File.Exists(Path.Combine(path,l.CmsisRelative,"Include","core_cm"+(spec.Family switch {"F1"=>"3","F4" or "G4" or "L4"=>"4","G0"=>"0plus",_=>"7"})+".h"));
    }
    private static string czkfb(Spec spec,string explicitPath)
    {
        if(!string.IsNullOrWhiteSpace(explicitPath))
        {
            string p=Path.GetFullPath(explicitPath);
            if(sfkfb(spec,p))return p;
            if(Directory.Exists(p))
            {
                var ziji=xzkfb(spec,p);
                if(ziji is not null)return ziji;
            }
            throw Bad($"The specified STM32Cube{spec.Family} firmware path is not a matching complete SDK.");
        }
        foreach(var env in new[]{$"STM32_CUBE_{spec.Family}_PATH",$"STM32CUBE{spec.Family}_PATH"})
        {
            var lujing=Environment.GetEnvironmentVariable(env);
            if(!string.IsNullOrWhiteSpace(lujing) && sfkfb(spec,lujing))return Path.GetFullPath(lujing);
        }
        foreach(var managed in Stm32SupportPackageManager.GetManagedRoots("Firmware","STM32"+spec.Family))
            if(sfkfb(spec,managed))return managed;
        foreach(var waibuXiang in Stm32SupportPackageManager.GetExternalRoots("Firmware","STM32"+spec.Family))
            if(sfkfb(spec,waibuXiang))return waibuXiang;
        foreach(var gen in new[]{Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),"STM32Cube","Repository"),
                                  @"C:\STM32Cube_FW",@"D:\STM32Cube_FW"})
        {
            var zhaodaoXiang=xzkfb(spec,gen);
            if(zhaodaoXiang is not null)return zhaodaoXiang;
        }
        throw Bad($"A local STM32Cube{spec.Family} firmware SDK is required for native generation. No download or Java fallback was attempted.");
    }
    private static string? xzkfb(Spec s,string root)
    {
        if(!Directory.Exists(root))return null;
        return Directory.EnumerateDirectories(root,$"STM32Cube_FW_{s.Family}_*").Where(p=>sfkfb(s,p))
            .OrderByDescending(p=>Version.TryParse(Path.GetFileName(p).Split("_V").Last(),out var v)?v:new Version(0,0))
            .FirstOrDefault();
    }
    private static IReadOnlyList<string> SourceNames(SdkLayout sdk,Spec spec,IReadOnlySet<string> modules)
    {
        var p=Prefix(spec);var liebiao=new List<string>{$"{sdk.HalRelative}/Src/{p}_hal.c"};
        foreach(var module in modules.Where(m=>m!="HAL").OrderBy(m=>m,StringComparer.Ordinal))
        {
            string n=module.ToLowerInvariant();
            string zhuti=$"{sdk.HalRelative}/Src/{p}_hal_{n}.c";
            if(!File.Exists(aqlj(sdk.Root,zhuti)))throw Bad($"Missing HAL module source: {zhuti}.");
            liebiao.Add(zhuti);
            string ewaiXiang=$"{sdk.HalRelative}/Src/{p}_hal_{n}_ex.c";
            if(File.Exists(aqlj(sdk.Root,ewaiXiang)))liebiao.Add(ewaiXiang);
        }
        return liebiao;
    }

    private sealed class NativeManifest
    {
        public int Schema { get; set; }=1;
        public Dictionary<string,string> Files { get; set; }=new(Eq);
    }
    private sealed record WriteEntry(string Path,byte[]? Before,byte[] After);
    private static string aqlj(string root,string relative)
    {
        if(string.IsNullOrWhiteSpace(relative)||Path.IsPathRooted(relative)||relative.Split('/','\\').Any(x=>x is "" or "." or ".."))
            throw Bad($"Invalid generated relative path '{relative}'.");
        string p=Path.GetFullPath(Path.Combine(root,relative.Replace('/',Path.DirectorySeparatorChar)));
        if(!p.StartsWith(Path.GetFullPath(root).TrimEnd(Path.DirectorySeparatorChar,Path.AltDirectorySeparatorChar)+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase))
            throw Bad("Generated path escaped output.");
        return p;
    }
    private static void RefuseReparse(string path)
    {
        string? p=Path.GetFullPath(path);
        while(p is not null)
        {
            if((Directory.Exists(p)||File.Exists(p)) && (File.GetAttributes(p)&FileAttributes.ReparsePoint)!=0)
                throw Bad($"Refusing to traverse a symbolic link or junction at '{p}'.");
            p=Path.GetDirectoryName(p);
        }
    }
    private static string Digest(byte[] data)=>Convert.ToHexString(SHA256.HashData(data));
    private static bool ManagedUserCode(string relative)=>relative.StartsWith("Core/",StringComparison.OrdinalIgnoreCase)&&
        (relative.EndsWith(".c",StringComparison.OrdinalIgnoreCase)||relative.EndsWith(".h",StringComparison.OrdinalIgnoreCase));
    private static string ManagedHash(string relative,byte[] data)
        => ManagedUserCode(relative)?Digest(Utf8.GetBytes(new UserCodeMerger(Utf8.GetString(data)).Skeleton)):Digest(data);
    private static byte[]? czsdq(string path)=>File.Exists(path)?File.ReadAllBytes(path):null;
    private static bool Same(byte[]? a,byte[]? b)=>a is null?b is null:b is not null&&a.AsSpan().SequenceEqual(b);
    private static void WriteAtomic(string path,byte[] data)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);RefuseReparse(path);
        string tmp=path+".secubemx-"+Guid.NewGuid().ToString("N");
        try { File.WriteAllBytes(tmp,data);File.Move(tmp,path,true); }
        finally { if(File.Exists(tmp))File.Delete(tmp); }
    }
    internal static void ApplySafe(string output,Dictionary<string,byte[]> generated,CancellationToken token)
    {
        if(string.IsNullOrWhiteSpace(output))throw Bad("Output directory is required.");
        string gen=Path.GetFullPath(output);
        RefuseReparse(gen);
        string manifestPath=aqlj(gen,ManifestPath);
        RefuseReparse(manifestPath);
        var manifestBytes=czsdq(manifestPath);
        var jiuXiang=manifestBytes is null?new NativeManifest():
            JsonSerializer.Deserialize<NativeManifest>(manifestBytes)??throw Bad("Invalid native generation manifest.");
        if(jiuXiang.Schema!=1||jiuXiang.Files is null)throw Bad("Unsupported native generation manifest.");
        if(jiuXiang.Files.Keys.Any(k=>!generated.ContainsKey(k)))
            throw Bad("The generated file set changed; choose a new output directory to preserve old files and USER CODE.");
        var xiayiXiang=new NativeManifest();
        var fangan=new List<WriteEntry>();
        foreach(var (xiangduiXiang,shuju) in generated)
        {
            token.ThrowIfCancellationRequested();
            string lujing=aqlj(gen,xiangduiXiang);
            RefuseReparse(lujing);
            if(Directory.Exists(lujing))throw Bad($"Generated file conflicts with directory '{xiangduiXiang}'.");
            byte[]? shangyiZhi=czsdq(lujing);
            byte[] neirong=shuju;
            if(shangyiZhi is not null)
            {
                if(!jiuXiang.Files.TryGetValue(xiangduiXiang,out var haxi))
                    throw Bad($"Refusing to overwrite unmanaged '{xiangduiXiang}'. Generate to a new directory.");
                if(!Eq.Equals(haxi,ManagedHash(xiangduiXiang,shangyiZhi)))
                    throw Bad($"Managed file '{xiangduiXiang}' was modified outside protected USER CODE; refusing to overwrite.");
                if(ManagedUserCode(xiangduiXiang))
                {
                    var fresh=new UserCodeMerger(Utf8.GetString(shuju));
                    var prev=new UserCodeMerger(Utf8.GetString(shangyiZhi));
                    neirong=Utf8.GetBytes(fresh.Merge(prev));
                }
            }
            xiayiXiang.Files.Add(xiangduiXiang,ManagedHash(xiangduiXiang,neirong));
            if(!Same(shangyiZhi,neirong))fangan.Add(new(lujing,shangyiZhi,neirong));
        }
        var nextJson=JsonSerializer.SerializeToUtf8Bytes(xiayiXiang,new JsonSerializerOptions{WriteIndented=true});
        if(!Same(manifestBytes,nextJson))fangan.Add(new(manifestPath,manifestBytes,nextJson));
        // The complete plan is validated before the first write. Keep in-memory backups
        // (including the old manifest and IOC). On failure restore only our own writes.
        var written=new List<WriteEntry>();
        try
        {
            foreach(var entry in fangan)
            {
                token.ThrowIfCancellationRequested();RefuseReparse(entry.Path);
                if(!Same(czsdq(entry.Path),entry.Before))throw Bad("An output file changed while preparing generation.");
                WriteAtomic(entry.Path,entry.After);written.Add(entry);
            }
        }
        catch
        {
            foreach(var entry in written.AsEnumerable().Reverse())
            {
                try
                {
                    if(!Same(czsdq(entry.Path),entry.After))continue;
                    if(entry.Before is null)File.Delete(entry.Path);else WriteAtomic(entry.Path,entry.Before);
                }
                catch(IOException){ /* do not hide the original failure */ }
                catch(UnauthorizedAccessException){ }
            }
            throw;
        }
    }
}
