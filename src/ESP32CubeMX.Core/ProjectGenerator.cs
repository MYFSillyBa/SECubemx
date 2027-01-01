using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace ESP32CubeMX.Core;

public static class ProjectGenerator
{
    public static void Generate(ProjectConfig project, string directory)
        => ExecutePlan(project,Plan(project,directory));

    /// <summary>Inspect proposed writes, retained user code, removals and conflicts without writing anything.</summary>
    public static GenerationPlan Plan(ProjectConfig project,string directory)
    {
        ArgumentNullException.ThrowIfNull(project);
        string json=JsonSerializer.Serialize(project,ProjectStore.Json);
        GenerationPlan plan;
        try{plan=new(Path.TrimEndingDirectorySeparator(Path.GetFullPath(directory)),json);}
        catch(Exception error) when(ExpectedGenerationError(error)){plan=new(directory,json);plan.Conflict("输出目录",error);return plan;}
        // Work on a detached configuration so preview cannot commit a change to the caller's project.
        try { BuildPlan(JsonSerializer.Deserialize<ProjectConfig>(json,ProjectStore.Json)!,plan); }
        catch(Exception error) when(ExpectedGenerationError(error)){plan.Conflict("工程 / 输出目录",error);}
        return plan;
    }

    private static bool ExpectedGenerationError(Exception error)
        =>error is IOException or InvalidDataException or UnauthorizedAccessException or ArgumentException or JsonException or InvalidOperationException or NotSupportedException;

    private static byte[]? ReadOriginal(string root,string relative)
    {
        string path=OutputPath(root,relative);
        try
        {
            var shuxing=File.GetAttributes(path);
            if(shuxing.HasFlag(FileAttributes.Directory))throw new IOException($"目标路径是目录而不是文件：{relative}");
            if(shuxing.HasFlag(FileAttributes.ReparsePoint))throw new IOException($"生成路径含有文件链接：{relative}");
            return File.ReadAllBytes(path);
        }
        catch(Exception error) when(error is FileNotFoundException or DirectoryNotFoundException){return null;}
    }

    private static string? Decode(byte[]? original)
    {
        if(original is null)return null;
        using var reader=new StreamReader(new MemoryStream(original,writable:false),Encoding.UTF8,detectEncodingFromByteOrderMarks:true);
        return reader.ReadToEnd();
    }

    private static void BuildPlan(ProjectConfig project,GenerationPlan plan)
    {
        var cuowuJi=ConfigValidator.Validate(project).Where(d=>d.Severity=="错误").ToArray();
        if(cuowuJi.Length>0)throw new InvalidOperationException(string.Join("\n",cuowuJi.Select(d=>d.Message)));
        string directory=plan.Directory;
        CheckRoot(directory);
        const string manifestPath=".esp32mx-generated.json", projectPath="project.espmx";
        const string cachePath=".esp32mx/sdkconfig", defaultsPath="sdkconfig.defaults";
        byte[]? Read(string relative)
        {
            if(plan.Originals.TryGetValue(relative,out var original))return original;
            original=ReadOriginal(directory,relative);plan.Originals.Add(relative,original);return original;
        }
        void Retain(string relative,string reason,byte[]? old,GenerationOperation operation=GenerationOperation.Preserve)
            =>plan.Add(relative,operation,reason,old?.LongLength,old?.LongLength);
        void Write(string relative,string text,byte[]? old,string reason,GenerationOperation operation=GenerationOperation.Update)
        {
            plan.Writes.Add(relative,text);
            plan.Add(relative,old is null?GenerationOperation.Create:operation,reason,old?.LongLength,Encoding.UTF8.GetByteCount(text));
        }
        void Delete(string relative,byte[] old,string reason)
        {
            plan.Deletes.Add(relative);plan.Add(relative,GenerationOperation.Delete,reason,old.LongLength,null);
        }
        var oldManifest=Read(manifestPath);
        var oldProject=Read(projectPath);
        if(oldProject is not null)
        {
            if(oldManifest is null){plan.Conflict(projectPath,new IOException("目录中存在其他工程的 project.espmx，请选择新的输出目录。"));return;}
            // Read the same bytes we record; do not make a second disk read of project.espmx.
            var versionedProject=ProjectStore.LoadVersioned(Path.Combine(directory,projectPath));
            if(versionedProject.Fingerprint!=Convert.ToHexString(SHA256.HashData(oldProject)))
                throw new IOException("预检期间原工程发生变化，请重新预检。");
            if(versionedProject.Project.Target!=project.Target)
            {plan.Conflict(projectPath,new IOException("目标芯片已更换，请选择新的输出目录，避免旧目标构建缓存冲突。"));return;}
        }
        var shangyiZhi=oldManifest is not null
            ?JsonSerializer.Deserialize<Dictionary<string,string>>(Decode(oldManifest)!)??[]
            :new Dictionary<string,string>();
        var wenjianJi=Render(project);
        var comparer=OperatingSystem.IsWindows()?StringComparer.OrdinalIgnoreCase:StringComparer.Ordinal;
        var canon=new HashSet<string>(comparer);
        foreach(var relative in shangyiZhi.Keys)
        {
            try
            {
                string path=OutputPath(directory,relative);
                string normal=Path.GetRelativePath(directory,path).Replace(Path.DirectorySeparatorChar,'/');
                if(relative!=normal||!canon.Add(path)||new[]{manifestPath,projectPath,cachePath}.Contains(relative,comparer)||
                    wenjianJi.Keys.Any(name=>comparer.Equals(name,relative)&&name!=relative))
                    throw new IOException("生成清单含有重复、保留或非标准路径，请检查原清单或选择新目录。");
                if(shangyiZhi[relative] is null)throw new IOException("生成清单中文件指纹无效。");
            }
            catch(Exception error) when(ExpectedGenerationError(error)){plan.Conflict(relative,error);}
        }
        if(!plan.CanExecute)return;
        byte[]? defaultsBytes=Read(defaultsPath);
        bool defaultsChanged=shangyiZhi.TryGetValue(defaultsPath,out string? oldDefaults)&&oldDefaults!=Hash(wenjianJi[defaultsPath])&&
            (defaultsBytes is null||DefaultsValues(Decode(defaultsBytes)!)!=DefaultsValues(wenjianJi[defaultsPath]));
        var xiayiXiang=new Dictionary<string,string>();
        foreach(var (relative,contents) in wenjianJi)
        {
            try
            {
                byte[]? bytes=Read(relative);string? old=Decode(bytes);string generated=contents;
                var muban=new UserCodeMerger(contents);
                shangyiZhi.TryGetValue(relative,out string? known);
                bool merged=false;
                if(old is not null&&old!=contents)
                {
                    var yiyouXiang=new UserCodeMerger(old);
                    bool owned=known is not null&&Matches(old,yiyouXiang,known);
                    bool sameSkeleton=oldManifest is not null&&muban.HasBlocks&&yiyouXiang.HasBlocks&&muban.Skeleton==yiyouXiang.Skeleton;
                    if(muban.HasBlocks&&(owned||sameSkeleton)){generated=muban.Merge(yiyouXiang);merged=yiyouXiang.HasBlocks;}
                    else if(owned||oldManifest is not null&&sfjbmb(relative,old))generated=contents;
                    else if(IsEditableFile(relative))
                    {
                        if(known is not null)xiayiXiang[relative]=known;
                        Retain(relative,"用户文件有自定义修改，整份原文件保留。",bytes);continue;
                    }
                    else throw new IOException($"文件已存在或生成区被手动修改，已保留：{relative}。请迁移自定义代码到 USER CODE 区块或使用新目录。");
                }
                if(!IsEditableFile(relative)||muban.HasBlocks)xiayiXiang[relative]=muban.HasBlocks?"user-v1:"+Hash(muban.Skeleton):Hash(contents);
                if(old!=generated)Write(relative,generated,bytes,merged?"更新生成区，合并并保留原 USER CODE。":"按当前工程配置输出。",merged?GenerationOperation.MergeUserCode:GenerationOperation.Update);
                else Retain(relative,merged?"保留原 USER CODE，文件无需改写。":"文件内容一致，无需改写。",bytes,merged?GenerationOperation.Preserve:GenerationOperation.Unchanged);
            }
            catch(Exception error) when(ExpectedGenerationError(error)){plan.Conflict(relative,error);}
        }
        foreach(var (relative,known) in shangyiZhi.Where(pair=>!wenjianJi.ContainsKey(pair.Key)))
        {
            try
            {
                byte[]? bytes=Read(relative);if(bytes is null)continue;
                if(IsEditableFile(relative)){Retain(relative,"配置不再使用此用户文件，原文件保留。",bytes);continue;}
                string old=Decode(bytes)!;var sections=new UserCodeMerger(old);
                if(Matches(old,sections,known)&&!sections.HasContent)Delete(relative,bytes,"当前配置不再生成此文件，且原生成文件未被用户修改。");
                else {xiayiXiang[relative]=known;Retain(relative,"当前配置不再生成此文件，但存在用户修改，保留原文件。",bytes);}
            }
            catch(Exception error) when(ExpectedGenerationError(error)){plan.Conflict(relative,error);}
        }
        // ESP-IDF defaults are re-evaluated by the next build using an app-owned config.
        // Delete only when our managed defaults changed, keeping external sdkconfig files untouched.
        try
        {
            if(defaultsChanged&&Read(cachePath) is byte[] cache)
                Delete(cachePath,cache,"受管理的默认配置已变化；仅清理 SECubemx 的内部 SDK 配置缓存。");
        }
        catch(Exception error) when(ExpectedGenerationError(error)){plan.Conflict(cachePath,error);}
        void Metadata(string relative,string contents,byte[]? original,string reason)
        {
            if(original is not null&&original.AsSpan().SequenceEqual(Encoding.UTF8.GetBytes(contents)))
                Retain(relative,"内容一致，无需改写。",original,GenerationOperation.Unchanged);
            else Write(relative,contents,original,reason);
        }
        Metadata(manifestPath,JsonSerializer.Serialize(xiayiXiang,ProjectStore.Json),oldManifest,"更新本次生成文件的所有权及内容校验记录。");
        Metadata(projectPath,JsonSerializer.Serialize(project,ProjectStore.Json),oldProject,"保存本次生成所用的工程配置。");
    }

    private static void CheckRoot(string root)
    {
        // A selected root must not be redirected after a plan was inspected.
        for(string? path=root;path is not null;path=Path.GetDirectoryName(path))
        {
            try
            {
                var attributes=File.GetAttributes(path);
                if(attributes.HasFlag(FileAttributes.ReparsePoint))
                    throw new IOException("输出目录或上级路径含有文件链接，请选择实际目录。");
                if(!attributes.HasFlag(FileAttributes.Directory))
                    throw new IOException("输出目录或上级路径是文件，请选择其他目录。");
            }
            catch(Exception error) when(error is FileNotFoundException or DirectoryNotFoundException){}
        }
    }

    private static bool SameBytes(byte[]? a,byte[]? b)=>a is null?b is null:b is not null&&a.AsSpan().SequenceEqual(b);

    /// <summary>Execute exactly the confirmed proposal, rejecting stale inputs and never writing a conflicted plan.</summary>
    public static void ExecutePlan(ProjectConfig project,GenerationPlan plan)
    {
        ArgumentNullException.ThrowIfNull(plan);
        if(plan.Failure is not null)throw plan.Failure;
        if(JsonSerializer.Serialize(project,ProjectStore.Json)!=plan.ProjectJson)
            throw new IOException("工程配置已变化，请重新预检。未写入文件。");
        CheckRoot(plan.Directory);
        // Recheck SDK-derived rendering as well as every file read by the plan before the first write.
        var fresh=Plan(project,plan.Directory);
        if(!fresh.CanExecute||fresh.Originals.Count!=plan.Originals.Count||fresh.Writes.Count!=plan.Writes.Count||
            !fresh.Writes.All(pair=>plan.Writes.TryGetValue(pair.Key,out var text)&&text==pair.Value)||
            !fresh.Deletes.SequenceEqual(plan.Deletes)||
            !fresh.Originals.All(pair=>plan.Originals.TryGetValue(pair.Key,out var bytes)&&SameBytes(pair.Value,bytes)))
            throw new IOException("预检所依赖的文件或 SDK 配置已变化，请重新预检。未写入文件。");
        var changed=new List<(string relative,byte[]? now)>();
        void Verify(string relative)
        {
            if(!SameBytes(plan.Originals[relative],ReadOriginal(plan.Directory,relative)))
                throw new IOException($"生成前文件又发生变化：{relative}。请重新预检。");
        }
        try
        {
            foreach(var (relative,text) in plan.Writes)
            {
                Verify(relative);
                string path=OutputPath(plan.Directory,relative);
                Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                string tmp=path+"."+Guid.NewGuid().ToString("N")+".tmp";
                try
                {
                    File.WriteAllText(tmp,text);
                    Verify(relative);
                    File.Move(tmp,path,overwrite:plan.Originals[relative] is not null);
                    changed.Add((relative,Encoding.UTF8.GetBytes(text)));
                }
                finally{if(File.Exists(tmp))File.Delete(tmp);}
            }
            foreach(string relative in plan.Deletes)
            {
                Verify(relative);File.Delete(OutputPath(plan.Directory,relative));changed.Add((relative,null));
            }
        }
        catch
        {
            // Do not revert a later external edit while rolling back already-written files.
            foreach(var (relative,now) in changed.AsEnumerable().Reverse())
            {
                try
                {
                    if(!SameBytes(now,ReadOriginal(plan.Directory,relative)))continue;
                    string path=OutputPath(plan.Directory,relative);
                    if(plan.Originals[relative] is byte[] bytes)File.WriteAllBytes(path,bytes);else File.Delete(path);
                }
                catch(IOException){/* Preserve the external state and report the original execution failure. */}
                catch(UnauthorizedAccessException){/* Do not overwrite inaccessible files. */}
            }
            throw;
        }
    }


    private static bool Matches(string contents,UserCodeMerger sections,string known)=>known.StartsWith("user-v1:",StringComparison.Ordinal)?known=="user-v1:"+Hash(sections.Skeleton):known==Hash(contents);

    private static string OutputPath(string root,string relative)
    {
        CheckRoot(root);
        string lujing=Path.GetFullPath(Path.Combine(root,relative));
        string qianzhui=Path.EndsInDirectorySeparator(root)?root:root+Path.DirectorySeparatorChar;
        var bijiao=OperatingSystem.IsWindows()?StringComparison.OrdinalIgnoreCase:StringComparison.Ordinal;
        if(Path.IsPathRooted(relative)||!lujing.StartsWith(qianzhui,bijiao)||string.Equals(lujing,root,bijiao))
            throw new IOException("生成清单含有无效路径。");
        for(string? fuji=lujing;fuji is not null&&!string.Equals(fuji,root,bijiao);fuji=Path.GetDirectoryName(fuji))
        {
            try
            {
                var shuxing=File.GetAttributes(fuji);
                if(shuxing.HasFlag(FileAttributes.ReparsePoint))throw new IOException($"生成路径含有文件链接：{relative}");
                if(!string.Equals(fuji,lujing,bijiao)&&!shuxing.HasFlag(FileAttributes.Directory))
                    throw new IOException($"生成文件的上级路径不是目录：{relative}");
            }
            catch(Exception error) when(error is FileNotFoundException or DirectoryNotFoundException){}
        }
        return lujing;
    }


    private static string Hash(string contents) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(contents)));
    private static string DefaultsValues(string contents)=>string.Join('\n',contents.Split('\n').Select(line=>line.Trim()).Where(line=>line.Length>0&&!line.StartsWith('#')));

    public static bool IsEditableFile(string path) => path is "main/main.c" or "main/CMakeLists.txt" or "components/esp32mx_config/ulp/user.c";

    private static bool sfjbmb(string path,string text)
    {
        string? legacy=path switch
        {
            "main/main.c"=>"#include \"esp32mx.h\"\n\nvoid app_main(void)\n{\n    esp32mx_init();\n    // Add application logic here. This file is preserved on regeneration.\n}\n",
            "main/CMakeLists.txt"=>"idf_component_register(SRCS \"main.c\" INCLUDE_DIRS \".\" REQUIRES esp32mx_config)\n",
            "components/esp32mx_config/ulp/user.c"=>"/* User low-power application code. Preserved on regeneration. */\nvoid esp32mx_ulp_step(void)\n{\n    // Add low-power application logic here.\n}\n",
            _=>null
        };
        return legacy is not null && text.Replace("\r\n","\n")==legacy;
    }

    private static string FileHeader(string path,string purpose)
    {
        string protection=IsEditableFile(path)?"User changes are preserved on regeneration. / 重新生成时保留用户修改。":"Generated configuration; update it in ESP32CubeMX. / 自动生成的配置，请通过 ESP32CubeMX 更新。";
        string[] duohangWenben=["Generated by ESP32CubeMX / 由 ESP32CubeMX 生成",$"File / 文件: {Path.GetFileName(path)}",purpose,protection];
        if(Path.GetExtension(path) is ".c" or ".h" or ".S")return "/*\n"+string.Join('\n',duohangWenben.Select(line=>" * "+line))+"\n */\n\n";
        string qianzhui=Path.GetExtension(path)==".ini"?"; ":"# ";
        return string.Join('\n',duohangWenben.Select(line=>qianzhui+line))+"\n\n";
    }

    private const string MainSource="""
        #include "esp32mx.h"

        /* USER CODE BEGIN Includes / 用户头文件 */
        /* USER CODE END Includes */

        /* USER CODE BEGIN Declarations / 用户变量和函数 */
        /* USER CODE END Declarations */

        // ESP-IDF application entry point / ESP-IDF 应用程序入口
        void app_main(void)
        {
            /* USER CODE BEGIN BeforeInit / 初始化前的用户代码 */
            /* USER CODE END BeforeInit */

            // Initialize configured GPIO, peripherals and system services.
            // 初始化 GPIO、外设以及已配置的系统服务。
            esp32mx_init();

            /* USER CODE BEGIN Application / 应用业务代码 */
            // Add your application logic here. / 在此编写业务逻辑。
            /* USER CODE END Application */
        }
        """+"\n";

    public static Dictionary<string, string> Render(ProjectConfig project)
    {
        if (!IdfVersionSupport.TryResolve(project, out var peizhiZiliao, out string banbenCuowu))
            throw new InvalidOperationException(banbenCuowu);
        var waisheJi = ConfigValidator.EffectivePeripherals(project);
        bool zigbee=waisheJi.Any(p=>p.Kind=="Zigbee");
        bool customPartitions=ConfigValidator.EffectivePartitions(project).Count>0;
        var dependencies = new HashSet<string> { "freertos", peizhiZiliao.UsesGranularDriverComponents ? "esp_driver_gpio" : "driver" };
        foreach (var xiangmuXiang in waisheJi)
        {
            if(xiangmuXiang.Kind=="Zigbee"){dependencies.Add("nvs_flash");continue;}
            if(xiangmuXiang.Kind=="ULP"){dependencies.Add("ulp");continue;}
            if(xiangmuXiang.Kind is "H264" or "USBDevice" ||xiangmuXiang.Kind=="USB"&&peizhiZiliao.IsSixOrNewer)continue;
            string? advanced=AdvancedPeripheralGenerator.Component(xiangmuXiang.Kind,peizhiZiliao);
            if(xiangmuXiang.Kind=="SDMMC")dependencies.Add("sdmmc");
            if(xiangmuXiang.Kind=="Ethernet")dependencies.UnionWith(["esp_netif","esp_event"]);
            if(xiangmuXiang.Kind=="Thread")dependencies.UnionWith(["esp_netif","esp_event","nvs_flash","vfs"]);
            if(advanced is not null){dependencies.Add(advanced);continue;}
            if (!peizhiZiliao.UsesGranularDriverComponents)
            {
                if (xiangmuXiang.Kind == "ADC") dependencies.Add("esp_adc");
                continue;
            }
            dependencies.Add(xiangmuXiang.Kind switch
            {
                "UART" => "esp_driver_uart", "I2C" => "esp_driver_i2c", "SPI" => "esp_driver_spi",
                "ADC" => "esp_adc", "LEDC" => "esp_driver_ledc", "GPTimer" => "esp_driver_gptimer",
                _ => throw new InvalidOperationException("外设类型未实现")
            });
        }
        if (project.EnableWifi) dependencies.UnionWith(["esp_wifi","esp_event","esp_netif","nvs_flash"]);
        if (project.EnableBluetooth) dependencies.UnionWith(["bt","nvs_flash"]);
        if(project.EnableNvs)dependencies.Add("nvs_flash");
        if(project.Power.DynamicFrequency)dependencies.Add("esp_pm");
        if(project.Power.MipiLdoChannel>=1)dependencies.Add("esp_hw_support");
        if (project.Framework == ProjectFrameworks.PlatformIO && !ProjectFrameworks.SupportsPlatformIO(project.Target))
            throw new InvalidOperationException("PlatformIO 官方平台暂未提供当前芯片的开发板定义，请改用 ESP-IDF。");
        var wenjianJi = new Dictionary<string,string>
        {
            ["main/main.c"] = MainSource,
            ["main/CMakeLists.txt"] = "idf_component_register(SRCS \"main.c\" INCLUDE_DIRS \".\" REQUIRES esp32mx_config)\n",
            ["CMakeLists.txt"] = project.Framework == ProjectFrameworks.PlatformIO
                ? "cmake_minimum_required(VERSION 3.16)\n" +
                  "include($ENV{IDF_PATH}/tools/cmake/project.cmake)\n" +
                  "project(" + project.Name + ")\n"
                : "cmake_minimum_required(VERSION 3.16)\n" +
                  "set(IDF_TARGET \"" + project.Target + "\" CACHE STRING \"Target chip\")\n" +
                  "file(MAKE_DIRECTORY \"${CMAKE_SOURCE_DIR}/.esp32mx\")\n" +
                  "set(SDKCONFIG \"${CMAKE_SOURCE_DIR}/.esp32mx/sdkconfig\")\n" +
                  "include($ENV{IDF_PATH}/tools/cmake/project.cmake)\n" +
                  "project(" + project.Name + ")\n",
            ["components/esp32mx_config/CMakeLists.txt"] = "idf_component_register(SRCS \"esp32mx.c\" INCLUDE_DIRS \"include\" REQUIRES " + string.Join(' ', dependencies.Order()) + ")\n",
            ["components/esp32mx_config/include/esp32mx.h"] = sctwj(project,waisheJi),
            ["sdkconfig.defaults"] = scmrzjh(project, peizhiZiliao),
            ["components/esp32mx_config/esp32mx.c"] = RenderC(project, waisheJi, peizhiZiliao)
        };
        if(waisheJi.FirstOrDefault(p=>p.Kind=="ULP") is { } ulp)
        {
            bool fsm=PeripheralCatalog.UlpArchitecture(project.Target)=="FSM";
            string laiyuan=fsm?"ulp/main.S":"ulp/main.c";
            wenjianJi["components/esp32mx_config/"+laiyuan]=UlpGenerator.Source(project,ulp);
            if(!fsm)wenjianJi["components/esp32mx_config/ulp/user.c"]="void esp32mx_ulp_step(void)\n{\n    // Add low-power application logic here. / 在此编写低功耗业务逻辑。\n}\n";
            wenjianJi["components/esp32mx_config/CMakeLists.txt"]+=$"\nulp_embed_binary(ulp_esp32mx \"{laiyuan}{(fsm?"":";ulp/user.c")}\" \"esp32mx.c\")\n";
        }
        if (project.Framework == ProjectFrameworks.PlatformIO)
        {
            string board = ProjectFrameworks.PlatformIOBoard(project.Target) ?? throw new InvalidOperationException("当前芯片没有 PlatformIO 开发板映射。");
            var ini = new List<string>
            {
                "[platformio]",
                "src_dir = main",
                "",
                "[env:" + board + "]",
                "platform = " + ProjectFrameworks.PlatformIoPlatform,
                "board = " + board,
                "framework = espidf",
                "monitor_speed = 115200"
            };
            if (customPartitions) ini.Add("board_build.partitions = partitions.csv");
            wenjianJi["platformio.ini"] = string.Join('\n', ini) + "\n";
        }
        if (customPartitions)
            wenjianJi["partitions.csv"] = "# Name, Type, SubType, Offset, Size, Flags\n" + string.Join('\n', ConfigValidator.LayoutPartitions(project).Select(p =>
                $"{p.Partition.Name},{p.Partition.Type},{p.Partition.Subtype},0x{p.Start:x},0x{p.Size:x},{p.Partition.Flags}")) + "\n";
        var zujianJi=project.Components.ToDictionary(c=>c.Name,c=>c.Version);
        if(zigbee){zujianJi.TryAdd("espressif/esp-zigbee-lib","~1.6.0");zujianJi.TryAdd("espressif/esp-zboss-lib","~1.6.0");}
        if(waisheJi.Any(p=>p.Kind=="H264"))zujianJi.TryAdd("espressif/esp_h264","^1.5.2");
        if(waisheJi.Any(p=>p.Kind=="USBDevice"))zujianJi.TryAdd("espressif/esp_tinyusb","^2.0.0");
        if(peizhiZiliao.IsSixOrNewer&&waisheJi.Any(p=>p.Kind=="USB"))zujianJi.TryAdd("espressif/usb","^1.7.0");
        if(zujianJi.Count>0)wenjianJi["components/esp32mx_config/idf_component.yml"]="dependencies:\n"+string.Join('\n',zujianJi.OrderBy(c=>c.Key).Select(c=>$"  {c.Key}: \"{c.Value}\""))+"\n";
        tjgcwjjh(project,wenjianJi);
        foreach(string lujing in wenjianJi.Keys.ToArray())
        {
            string purpose=lujing switch
            {
                "main/main.c"=>"Application entry point and user code / 主程序入口与用户业务代码",
                "main/CMakeLists.txt"=>"Application component build configuration / 应用组件构建配置",
                "components/esp32mx_config/esp32mx.c"=>"Hardware and system initialization / 硬件与系统初始化",
                "components/esp32mx_config/include/esp32mx.h"=>"Public initialization API and peripheral handles / 初始化接口和外设句柄",
                "components/esp32mx_config/ulp/user.c"=>"Low-power application extension / 低功耗用户程序扩展",
                "components/esp32mx_config/ulp/main.c" or "components/esp32mx_config/ulp/main.S"=>"Low-power processor entry point / 低功耗处理器程序入口",
                "sdkconfig.defaults"=>"ESP-IDF project defaults / ESP-IDF 默认工程配置",
                "partitions.csv"=>"Flash partition layout / Flash 分区布局",
                "platformio.ini"=>"PlatformIO project configuration / PlatformIO 工程配置",
                "components/esp32mx_config/idf_component.yml"=>"Managed component dependencies / 组件依赖",
                "components/esp32mx_config/esp32mx_board.c" or "components/esp32mx_config/include/esp32mx_board.h"=>"Board support and device drivers / 板级驱动接口",
                "components/esp32mx_config/esp32mx_app.c"=>"Generated periodic business functions / 自动生成业务功能",
                "components/esp32mx_config/mx_logic.c"=>"Portable application logic / 可移植业务程序",
                "components/esp32mx_config/include/mx_logic_port.h"=>"Portable platform interface / 跨平台设备接口",
                "components/esp32mx_config/mx_logic_port.c"=>"ESP-IDF implementation of device interface / ESP-IDF 设备接口",
                "components/esp32mx_config/mx_logic_extension.c"=>"AI-generated portable C extension / AI 生成的可移植 C 扩展",
                "components/esp32mx_config/esp32mx_hil.c"=>"Opt-in hardware test agent / 可选在环测试代理",
                "components/esp32mx_config/esp32mx_timing.c" or "components/esp32mx_config/include/esp32mx_timing.h"=>"RTOS timing measurements / RTOS 时序测量",
                _=>"Project build configuration / 工程构建配置"
            };
            wenjianJi[lujing]=FileHeader(lujing,purpose)+wenjianJi[lujing];
        }
        wenjianJi["configuration-report.md"]=ConfigurationReport.Render(project);
        return wenjianJi;
    }

    private static void tjgcwjjh(ProjectConfig project,Dictionary<string,string> files)
    {
        const string zujian="components/esp32mx_config/",cmake=zujian+"CMakeLists.txt";
        List<string> laiyuanJi=[];List<string> tiaomu=[];List<string> prototypes=[];
        if(project.BoardDevices.Count>0||project.Firmware is not null)
        {
            var (header,source)=BoardSupport.Render(project);
            files[zujian+"include/esp32mx_board.h"]=header;files[zujian+"esp32mx_board.c"]=source;laiyuanJi.Add("esp32mx_board.c");
        }
        if(project.ApplicationActions.Count>0)
        {
            files[zujian+"esp32mx_app.c"]=BoardSupport.RenderApplication(project);laiyuanJi.Add("esp32mx_app.c");
            tiaomu.Add("ESP_ERROR_CHECK(esp32mx_application_start());");prototypes.Add("esp_err_t esp32mx_application_start(void);");
        }
        if(project.Firmware is not null)
        {
            foreach(var wenjian in PortableFirmwareGenerator.RenderPortable(project))
            {
                files[zujian+(wenjian.Key.EndsWith(".h")?"include/":"")+wenjian.Key]=wenjian.Value;
                if(wenjian.Key.EndsWith(".c"))laiyuanJi.Add(wenjian.Key);
            }
            files[zujian+"mx_logic_port.c"]=PortableFirmwareGenerator.RenderEspPort(project);
            laiyuanJi.Add("mx_logic_port.c");
            prototypes.Add("esp_err_t esp32mx_logic_start(void);");
            tiaomu.Add("ESP_ERROR_CHECK(esp32mx_logic_start());");
        }
        if(project.Tasks.Any(t=>t.PeriodMs>0))
        {
            var (header,source)=RtosTiming.Render(project);files[zujian+"include/esp32mx_timing.h"]=header;files[zujian+"esp32mx_timing.c"]=source;laiyuanJi.Add("esp32mx_timing.c");
        }
        if(project.Verification.EnableTargetAgent)
        {
            files[zujian+"esp32mx_hil.c"]=HardwareVerification.RenderAgent(project);laiyuanJi.Add("esp32mx_hil.c");
            tiaomu.Add("ESP_ERROR_CHECK(esp32mx_target_test_start());");prototypes.Add("esp_err_t esp32mx_target_test_start(void);");
        }
        if(laiyuanJi.Count>0)
        {
            files[cmake]=files[cmake].Replace("SRCS \"esp32mx.c\"","SRCS \"esp32mx.c\" "+string.Join(' ',laiyuanJi.Select(s=>"\""+s+"\"")));
            if(project.ApplicationActions.Count>0||project.Firmware is not null||project.Tasks.Any(t=>t.PeriodMs>0))files[cmake]=files[cmake].Replace(" REQUIRES "," REQUIRES esp_timer ");
        }
        if(tiaomu.Count>0)
        {
            files["main/main.c"]=files["main/main.c"].Replace("#include \"esp32mx.h\"","#include \"esp32mx.h\"\n#include \"esp_err.h\"\n"+string.Join('\n',prototypes)).Replace("    esp32mx_init();","    esp32mx_init();\n    "+string.Join("\n    ",tiaomu));
        }
    }

    // FreeRTOS API headers require FreeRTOS.h before declarations of queues, timers or event groups.
    private static IEnumerable<string> OrderedIncludes(IEnumerable<string> headers)=>
        headers.OrderBy(header=>header!="freertos/FreeRTOS.h");

    private static string sctwj(ProjectConfig project,IReadOnlyList<PeripheralConfig> peripherals)
    {
        var includes = new SortedSet<string>();
        var shengmingJi = new List<string>();
        var yinjiaoMingchengjihe=project.Pins.Where(p=>!string.IsNullOrWhiteSpace(p.Label)).Select(p=>(p.Pin,Name:System.Text.RegularExpressions.Regex.Replace(p.Label.ToUpperInvariant(),"[^A-Z0-9]+","_").Trim('_'))).Where(p=>p.Name.Length>0).ToArray();
        var usedNames=new HashSet<string>(StringComparer.Ordinal);
        foreach(var pin in yinjiaoMingchengjihe.OrderBy(p=>p.Pin))
        {
            string mingcheng=yinjiaoMingchengjihe.Count(p=>p.Name==pin.Name)==1?pin.Name:pin.Name+"_GPIO"+pin.Pin;
            while(!usedNames.Add(mingcheng))mingcheng+="_GPIO"+pin.Pin;
            shengmingJi.Add($"#define ESP32MX_GPIO_{mingcheng} {pin.Pin}");
        }
        foreach (var p in peripherals)
        {
            string biaoshi = p.Instance.ToLowerInvariant();
            switch (p.Kind)
            {
                case "UART": UartDmaGenerator.Header(p,includes,shengmingJi);break;
                case "I2C":
                    if(ConfigValidator.Number(p,"Role",0)==1){includes.Add("driver/i2c_slave.h");shengmingJi.Add($"extern i2c_slave_dev_handle_t mx_{biaoshi};");}
                    else {includes.Add("driver/i2c_master.h"); shengmingJi.Add($"extern i2c_master_bus_handle_t mx_{biaoshi};"); shengmingJi.Add($"extern i2c_master_dev_handle_t mx_{biaoshi}_device;");foreach(var device in p.Devices)shengmingJi.Add($"extern i2c_master_dev_handle_t mx_{biaoshi}_dev_{device.Name};");}
                    break;
                case "SPI":
                    if(ConfigValidator.Number(p,"Role",0)==1)includes.Add("driver/spi_slave.h");
                    else {includes.Add("driver/spi_master.h");shengmingJi.Add($"extern spi_device_handle_t mx_{biaoshi};");foreach(var device in p.Devices)shengmingJi.Add($"extern spi_device_handle_t mx_{biaoshi}_dev_{device.Name};");}
                    break;
                case "ADC":
                    if(ConfigValidator.Number(p,"Continuous",0)==1){includes.Add("esp_adc/adc_continuous.h");shengmingJi.Add($"extern adc_continuous_handle_t mx_{biaoshi};");}
                    else {includes.Add("esp_adc/adc_oneshot.h"); shengmingJi.Add($"extern adc_oneshot_unit_handle_t mx_{biaoshi};");}
                    if(ConfigValidator.Number(p,"Calibration",0)==1){includes.Add("esp_adc/adc_cali.h");foreach(var pin in project.Pins.Where(a=>a.Function.StartsWith(p.Instance+"_CH")))shengmingJi.Add($"extern adc_cali_handle_t mx_{biaoshi}_ch{pin.Function.Split("CH")[1]}_cali;");}
                    break;
                case "GPTimer": includes.Add("driver/gptimer.h"); shengmingJi.Add($"extern gptimer_handle_t mx_{biaoshi};"); break;
                default:
                    AdvancedPeripheralGenerator.Header(p,includes,shengmingJi);
                    if(p.Kind=="Touch")foreach(var pin in project.Pins.Where(a=>a.Function.StartsWith(p.Instance+"_CH")))shengmingJi.Add($"extern touch_channel_handle_t mx_{biaoshi}_ch{pin.Function.Split("CH")[1]};");
                    if(p.Kind=="I2S"&&ConfigValidator.Number(p,"Direction",0)==2)shengmingJi.Add($"extern i2s_chan_handle_t mx_{biaoshi}_rx;");
                    if(p.Kind=="MIPI_DSI"){shengmingJi.Add($"extern esp_lcd_panel_io_handle_t mx_{biaoshi}_dbi;");if(ConfigValidator.Number(p,"Dpi",0)==1)shengmingJi.Add($"extern esp_lcd_panel_handle_t mx_{biaoshi}_dpi;");}
                    break;
            }
        }
        foreach(var xiangmuXiang in project.RtosObjects)
        {
            var (toubu,leixing)=SystemConfiguration.RtosBinding(xiangmuXiang.Kind);
            includes.Add("freertos/FreeRTOS.h");includes.Add(toubu);shengmingJi.Add($"extern {leixing} mx_rtos_{xiangmuXiang.Name};");
            if(xiangmuXiang.Kind=="Timer")shengmingJi.Add($"void esp32mx_timer_{xiangmuXiang.Name}(TimerHandle_t timer);");
        }
        if(project.Power.SleepMode!="None")shengmingJi.Add("void esp32mx_enter_sleep(void);");
        return "#pragma once\n" + string.Join('\n', OrderedIncludes(includes).Select(h => "#include \"" + h + "\"")) +
            "\n#ifdef __cplusplus\nextern \"C\" {\n#endif\nvoid esp32mx_init(void);\nvoid esp32mx_gpio_interrupt(int gpio);\n" +
            string.Join('\n', shengmingJi) + "\n/* USER CODE BEGIN PublicDeclarations / 用户声明 */\n/* USER CODE END PublicDeclarations */\n#ifdef __cplusplus\n}\n#endif\n";
    }

    private static string scmrzjh(ProjectConfig p, IdfVersionProfile profile)
    {
        var peizhi = new Dictionary<string,string>(p.Kconfig)
        {
            [$"CONFIG_ESP_DEFAULT_CPU_FREQ_MHZ_{p.CpuFrequencyMHz}"] = "y",
            [$"CONFIG_ESPTOOLPY_FLASHSIZE_{p.FlashSizeMb}MB"] = "y"
        };
        if(p.Pins.Any(pin=>DedicatedPinFunctions.IsCrystal(pin.Function)))
            peizhi["CONFIG_RTC_CLK_SRC_EXT_CRYS"]="y";
        if(PackageCatalog.ForProject(p).OctalFlashRequired)
        {
            peizhi["CONFIG_ESPTOOLPY_OCT_FLASH"]="y";
            peizhi["CONFIG_ESPTOOLPY_FLASHMODE_OPI"]="y";
            peizhi["CONFIG_ESPTOOLPY_FLASH_SAMPLE_MODE_DTR"]="y";
        }
        if (ConfigValidator.EffectivePartitions(p).Count > 0)
        {
            peizhi["CONFIG_PARTITION_TABLE_CUSTOM"] = "y";
            peizhi["CONFIG_PARTITION_TABLE_CUSTOM_FILENAME"] = "\"partitions.csv\"";
        }
        if (p.EnableBluetooth)
        {
            peizhi["CONFIG_BT_ENABLED"] = "y";
            if(p.Wireless.BluetoothMode=="Classic")
            {
                peizhi["CONFIG_BT_BLUEDROID_ENABLED"]="y";peizhi["CONFIG_BT_NIMBLE_ENABLED"]="n";peizhi["CONFIG_BT_CLASSIC_ENABLED"]="y";peizhi["CONFIG_BT_SPP_ENABLED"]="y";
                if(p.Target=="esp32")peizhi["CONFIG_BTDM_CTRL_MODE_BR_EDR_ONLY"]="y";
            }
            else {peizhi["CONFIG_BT_NIMBLE_ENABLED"] = "y";peizhi["CONFIG_BT_BLUEDROID_ENABLED"]="n";}
        }
        if(ConfigValidator.EffectivePeripherals(p).Any(item=>item.Kind=="IEEE802154"))peizhi["CONFIG_IEEE802154_ENABLED"]="y";
        if(ConfigValidator.EffectivePeripherals(p).Any(item=>item.Kind=="USBDevice"))peizhi["CONFIG_TINYUSB_CDC_ENABLED"]="y";
        var thread=ConfigValidator.EffectivePeripherals(p).FirstOrDefault(item=>item.Kind=="Thread");
        if(thread is not null)
        {
            peizhi["CONFIG_OPENTHREAD_ENABLED"]="y";peizhi["CONFIG_OPENTHREAD_RADIO_NATIVE"]="y";peizhi[ConfigValidator.Number(thread,"FullDevice",1)==1?"CONFIG_OPENTHREAD_FTD":"CONFIG_OPENTHREAD_MTD"]="y";
            peizhi["CONFIG_OPENTHREAD_NETWORK_CHANNEL"]=ConfigValidator.Number(thread,"Channel",15).ToString();peizhi["CONFIG_OPENTHREAD_NETWORK_PANID"]=$"0x{ConfigValidator.Number(thread,"PanId",4660):x4}";
        }
        var zigbee=ConfigValidator.EffectivePeripherals(p).FirstOrDefault(item=>item.Kind=="Zigbee");
        if(zigbee is not null)
        {
            peizhi["CONFIG_ZB_ENABLED"]="y";peizhi[ConfigValidator.Number(zigbee,"Role",0)==0?"CONFIG_ZB_ZED":"CONFIG_ZB_ZCZR"]="y";
            peizhi["CONFIG_MBEDTLS_HARDWARE_AES"]="n";peizhi["CONFIG_MBEDTLS_HARDWARE_MPI"]="n";peizhi["CONFIG_MBEDTLS_HARDWARE_SHA"]="n";peizhi["CONFIG_MBEDTLS_CMAC_C"]="y";peizhi["CONFIG_MBEDTLS_SSL_PROTO_DTLS"]="y";peizhi["CONFIG_MBEDTLS_KEY_EXCHANGE_ECJPAKE"]="y";peizhi["CONFIG_MBEDTLS_ECJPAKE_C"]="y";
        }
        if(ConfigValidator.EffectivePeripherals(p).FirstOrDefault(item=>item.Kind=="ULP") is { } ulp)
        {
            peizhi["CONFIG_ULP_COPROC_ENABLED"]="y";peizhi["CONFIG_ULP_COPROC_TYPE_"+PeripheralCatalog.UlpArchitecture(p.Target)]="y";
            peizhi["CONFIG_ULP_COPROC_RESERVE_MEM"]=ConfigValidator.Number(ulp,"ReserveBytes",4096).ToString();
        }
        if(p.Power.DynamicFrequency)peizhi["CONFIG_PM_ENABLE"]="y";
        if(p.Power.AutomaticLightSleep)peizhi["CONFIG_FREERTOS_USE_TICKLESS_IDLE"]="y";
        if(p.Watchdog.Configure)
        {
            var watchdog=p.Watchdog;
            peizhi["CONFIG_ESP_INT_WDT"]=watchdog.InterruptEnabled?"y":"n";
            if(watchdog.InterruptEnabled)peizhi["CONFIG_ESP_INT_WDT_TIMEOUT_MS"]=watchdog.InterruptTimeoutMs.ToString();
            peizhi["CONFIG_ESP_TASK_WDT_EN"]=watchdog.TaskEnabled?"y":"n";
            peizhi["CONFIG_ESP_TASK_WDT_INIT"]=watchdog.TaskEnabled?"y":"n";
            if(watchdog.TaskEnabled){peizhi["CONFIG_ESP_TASK_WDT_TIMEOUT_S"]=watchdog.TaskTimeoutSeconds.ToString();peizhi["CONFIG_ESP_TASK_WDT_PANIC"]=watchdog.TaskPanic?"y":"n";}
        }
        if(p.EnablePsram)
        {
            peizhi["CONFIG_SPIRAM"]="y";
            if(p.Target=="esp32s3")peizhi[(p.OctalMemory||PackageCatalog.ForProject(p).OctalMemoryRequired)?"CONFIG_SPIRAM_MODE_OCT":"CONFIG_SPIRAM_MODE_QUAD"]="y";
        }
        if (profile.IsSixOrNewer) peizhi["CONFIG_COMPILER_DISABLE_DEFAULT_ERRORS"] = "y";
        return $"# Generated by ESP32CubeMX for ESP-IDF {profile.Version}.\n" + string.Join('\n', peizhi.OrderBy(x => x.Key).Select(x => $"{x.Key}={x.Value}")) + "\n";
    }

    private static string RenderC(ProjectConfig project, IReadOnlyList<PeripheralConfig> peripherals, IdfVersionProfile profile)
    {
        var includes = new SortedSet<string> { "esp32mx.h", "esp_err.h", "driver/gpio.h", "freertos/FreeRTOS.h", "freertos/idf_additions.h", "freertos/task.h", "stdint.h" };
        var shengmingJi = new StringBuilder();
        var initialization = new StringBuilder();
        void Add(string text) => initialization.AppendLine("    " + text);
        int Pin(string instance, string signal) => project.Pins.FirstOrDefault(p => p.Function == instance + "_" + signal)?.Pin ?? -1;
        int Param(PeripheralConfig p, string key, int fallback) => ConfigValidator.Number(p, key, fallback);
        if(project.EnableWifi||peripherals.Any(p=>p.Kind is "Ethernet" or "Thread"))
        {
            includes.UnionWith(["esp_netif.h","esp_event.h"]);Add("ESP_ERROR_CHECK(esp_netif_init());");Add("ESP_ERROR_CHECK(esp_event_loop_create_default());");
        }
        if(project.EnableWifi||project.EnableBluetooth||project.EnableNvs||peripherals.Any(p=>p.Kind is "Thread" or "Zigbee"))
        {
            includes.Add("nvs_flash.h");Add("ESP_ERROR_CHECK(nvs_flash_init());");
        }
        SystemConfiguration.RenderPower(project,profile,includes,shengmingJi,Add);
        var tongyongYinjiao = project.Pins.Where(p => p.Function.StartsWith("GPIO_")).ToArray();
        if (tongyongYinjiao.Any(p => p.Function == "GPIO_Interrupt"))
        {
            shengmingJi.AppendLine("__attribute__((weak)) void esp32mx_gpio_interrupt(int gpio) { (void)gpio; }");
            shengmingJi.AppendLine("static void gpio_isr(void *arg) { esp32mx_gpio_interrupt((int)(intptr_t)arg); }");
            if(project.GpioInterruptPriority>0)includes.Add("esp_intr_alloc.h");
            Add($"ESP_ERROR_CHECK(gpio_install_isr_service({(project.GpioInterruptPriority==0?"0":$"ESP_INTR_FLAG_LEVEL{project.GpioInterruptPriority}")}));");
        }
        else shengmingJi.AppendLine("__attribute__((weak)) void esp32mx_gpio_interrupt(int gpio) { (void)gpio; }");
        foreach (var pin in tongyongYinjiao)
        {
            if(pin.Function.StartsWith("GPIO_RTC_"))
            {
                includes.Add("driver/rtc_io.h");
                string rtcMoshi=pin.Function switch {"GPIO_RTC_Output"=>"OUTPUT_ONLY","GPIO_RTC_InputOutput"=>"INPUT_OUTPUT","GPIO_RTC_OpenDrain"=>"INPUT_OUTPUT_OD",_=>"INPUT_ONLY"};
                Add($"ESP_ERROR_CHECK(rtc_gpio_init({pin.Pin}));");
                if(rtcMoshi!="INPUT_ONLY")Add($"ESP_ERROR_CHECK(rtc_gpio_set_level({pin.Pin}, {(pin.InitialHigh?1:0)}));");
                Add($"ESP_ERROR_CHECK(rtc_gpio_set_direction({pin.Pin}, RTC_GPIO_MODE_{rtcMoshi}));");
                if(ChipCatalog.Get(project.Target).Pins.First(p=>p.Number==pin.Pin).HasPull)
                {
                    Add($"ESP_ERROR_CHECK(rtc_gpio_pullup_{(pin.PullUp?"en":"dis")}({pin.Pin}));");
                    Add($"ESP_ERROR_CHECK(rtc_gpio_pulldown_{(pin.PullDown?"en":"dis")}({pin.Pin}));");
                }
                if(rtcMoshi!="INPUT_ONLY"&&pin.DriveStrength>=0)Add($"ESP_ERROR_CHECK(rtc_gpio_set_drive_capability({pin.Pin}, (gpio_drive_cap_t){pin.DriveStrength}));");
                if(pin.Hold)Add($"ESP_ERROR_CHECK(rtc_gpio_hold_en({pin.Pin}));");
                continue;
            }
            string moshi = pin.Function switch
            {
                "GPIO_Output" => "GPIO_MODE_OUTPUT", "GPIO_OpenDrain" => "GPIO_MODE_INPUT_OUTPUT_OD",
                "GPIO_InputOutput" => "GPIO_MODE_INPUT_OUTPUT", _ => "GPIO_MODE_INPUT"
            };
            string trigger = pin.Function == "GPIO_Interrupt" ? pin.InterruptMode switch {"Rising"=>"GPIO_INTR_POSEDGE","Falling"=>"GPIO_INTR_NEGEDGE","Low"=>"GPIO_INTR_LOW_LEVEL","High"=>"GPIO_INTR_HIGH_LEVEL",_=>"GPIO_INTR_ANYEDGE"} : "GPIO_INTR_DISABLE";
            if (moshi != "GPIO_MODE_INPUT") Add($"ESP_ERROR_CHECK(gpio_set_level({pin.Pin}, {pin.InitialHigh switch {true=>1,false=>0}}));");
            Add($"gpio_config_t gpio_{pin.Pin} = {{ .pin_bit_mask = (1ULL << {pin.Pin}), .mode = {moshi}, .pull_up_en = {Bool(pin.PullUp)}, .pull_down_en = {Bool(pin.PullDown)}, .intr_type = {trigger} }};");
            Add($"ESP_ERROR_CHECK(gpio_config(&gpio_{pin.Pin}));");
            if(moshi!="GPIO_MODE_INPUT" && pin.DriveStrength>=0) Add($"ESP_ERROR_CHECK(gpio_set_drive_capability({pin.Pin}, (gpio_drive_cap_t){pin.DriveStrength}));");
            if(pin.Hold)Add($"ESP_ERROR_CHECK(gpio_hold_en({pin.Pin}));");
            if (pin.Function == "GPIO_Interrupt") Add($"ESP_ERROR_CHECK(gpio_isr_handler_add({pin.Pin}, gpio_isr, (void *)(intptr_t){pin.Pin}));");
        }
        foreach (var p in peripherals.OrderBy(p=>p.Kind switch{"ULP"=>3,"ISP"=>2,"RMTTX" or "RMTRX"=>0,_=>1})
                     .ThenByDescending(p=>p.Kind is "RMTTX" or "RMTRX" ? Param(p,"Dma",0):0))
        {
            string biaoshi = p.Instance.ToLowerInvariant();
            int suoyin = int.Parse(p.Instance[p.Kind.Length..]);
            switch (p.Kind)
            {
                case "UART":
                    includes.Add("driver/uart.h");
                    string jiouJiaoyan = Param(p,"Parity",0) switch { 1 => "UART_PARITY_EVEN", 2 => "UART_PARITY_ODD", _ => "UART_PARITY_DISABLE" };
                    string flow = (Pin(p.Instance,"RTS")>=0,Pin(p.Instance,"CTS")>=0) switch { (true,true)=>"UART_HW_FLOWCTRL_CTS_RTS",(true,false)=>"UART_HW_FLOWCTRL_RTS",(false,true)=>"UART_HW_FLOWCTRL_CTS",_=>"UART_HW_FLOWCTRL_DISABLE" };
                    Add($"uart_config_t {biaoshi}_cfg = {{ .baud_rate = {Param(p,"BaudRate",115200)}, .data_bits = UART_DATA_{Param(p,"DataBits",8)}_BITS, .parity = {jiouJiaoyan}, .stop_bits = UART_STOP_BITS_{Param(p,"StopBits",1)}, .flow_ctrl = {flow}, .rx_flow_ctrl_thresh = 64, .source_clk = {ClockCatalog.Resolve(project,p,"UART_SCLK_DEFAULT")} }};");
                    Add($"ESP_ERROR_CHECK(uart_param_config(UART_NUM_{suoyin}, &{biaoshi}_cfg));");
                    Add($"ESP_ERROR_CHECK(uart_set_pin(UART_NUM_{suoyin}, {Pin(p.Instance,"TX")}, {Pin(p.Instance,"RX")}, {Pin(p.Instance,"RTS")}, {Pin(p.Instance,"CTS")}));");
                    if(Param(p,"DmaMode",0)>0)
                        UartDmaGenerator.Render(p,suoyin,includes,shengmingJi,Add);
                    else
                    {
                        int youxianji=Param(p,"InterruptPriority",0);
                        if(youxianji>0)includes.Add("esp_intr_alloc.h");
                        Add($"ESP_ERROR_CHECK(uart_driver_install(UART_NUM_{suoyin}, {Param(p,"RxBuffer",1024)}, {Param(p,"TxBuffer",0)}, 0, NULL, {(youxianji==0?"0":$"ESP_INTR_FLAG_LEVEL{youxianji}")}));");
                        if(Param(p,"Rs485",0)==1)Add($"ESP_ERROR_CHECK(uart_set_mode(UART_NUM_{suoyin}, UART_MODE_RS485_HALF_DUPLEX));");
                    }
                    break;
                case "I2C":
                    if(Param(p,"Role",0)==1)
                    {
                        includes.Add("driver/i2c_slave.h");shengmingJi.AppendLine($"i2c_slave_dev_handle_t mx_{biaoshi};");
                        Add($"i2c_slave_config_t {biaoshi}_cfg = {{ .i2c_port = {suoyin}, .sda_io_num = {Pin(p.Instance,"SDA")}, .scl_io_num = {Pin(p.Instance,"SCL")}, .clk_source = {ClockCatalog.Resolve(project,p,"I2C_CLK_SRC_DEFAULT")}, .send_buf_depth = {Param(p,"SlaveBuffer",128)}, .slave_addr = {Param(p,"DeviceAddress",80)}, .addr_bit_len = I2C_ADDR_BIT_LEN_7 }};");
                        if(profile.IsSixOrNewer)Add($"{biaoshi}_cfg.receive_buf_depth = {Param(p,"SlaveBuffer",128)};");
                        else {Add("#if CONFIG_I2C_ENABLE_SLAVE_DRIVER_VERSION_2");Add($"{biaoshi}_cfg.receive_buf_depth = {Param(p,"SlaveBuffer",128)};");Add("#endif");}
                        Add($"ESP_ERROR_CHECK(i2c_new_slave_device(&{biaoshi}_cfg, &mx_{biaoshi}));");break;
                    }
                    includes.Add("driver/i2c_master.h");
                    shengmingJi.AppendLine($"i2c_master_bus_handle_t mx_{biaoshi};");
                    shengmingJi.AppendLine($"i2c_master_dev_handle_t mx_{biaoshi}_device;");
                    Add($"i2c_master_bus_config_t {biaoshi}_cfg = {{ .i2c_port = {suoyin}, .sda_io_num = {Pin(p.Instance,"SDA")}, .scl_io_num = {Pin(p.Instance,"SCL")}, .clk_source = {ClockCatalog.Resolve(project,p,"I2C_CLK_SRC_DEFAULT")}, .glitch_ignore_cnt = {Param(p,"GlitchFilter",7)}, .flags.enable_internal_pullup = {Bool(project.Pins.Any(a => a.Function.StartsWith(p.Instance + "_") && a.PullUp))} }};");
                    Add($"ESP_ERROR_CHECK(i2c_new_master_bus(&{biaoshi}_cfg, &mx_{biaoshi}));");
                    Add($"i2c_device_config_t {biaoshi}_device = {{ .dev_addr_length = I2C_ADDR_BIT_LEN_7, .device_address = {Param(p,"DeviceAddress",80)}, .scl_speed_hz = {Param(p,"SpeedHz",100000)} }};");
                    Add($"ESP_ERROR_CHECK(i2c_master_bus_add_device(mx_{biaoshi}, &{biaoshi}_device, &mx_{biaoshi}_device));");
                    foreach(var device in p.Devices)
                    {
                        string dev=biaoshi+"_dev_"+device.Name;shengmingJi.AppendLine($"i2c_master_dev_handle_t mx_{dev};");
                        Add($"i2c_device_config_t {dev}_cfg = {{ .dev_addr_length = I2C_ADDR_BIT_LEN_{(device.TenBitAddress?10:7)}, .device_address = {device.Address}, .scl_speed_hz = {device.SpeedHz} }};");
                        Add($"ESP_ERROR_CHECK(i2c_master_bus_add_device(mx_{biaoshi}, &{dev}_cfg, &mx_{dev}));");
                    }
                    break;
                case "SPI":
                    Add($"spi_bus_config_t {biaoshi}_cfg = {{ .mosi_io_num = {Pin(p.Instance,"MOSI")}, .miso_io_num = {Pin(p.Instance,"MISO")}, .sclk_io_num = {Pin(p.Instance,"SCLK")}, .quadwp_io_num = -1, .quadhd_io_num = -1, .max_transfer_sz = {Param(p,"TransferSize",4096)} }};");
                    if(Param(p,"Role",0)==1)
                    {
                        includes.Add("driver/spi_slave.h");
                        Add($"spi_slave_interface_config_t {biaoshi}_dev = {{ .spics_io_num = {Pin(p.Instance,"CS")}, .mode = {Param(p,"Mode",0)}, .queue_size = {Param(p,"QueueSize",4)} }};");
                        Add($"ESP_ERROR_CHECK(spi_slave_initialize(SPI{suoyin}_HOST, &{biaoshi}_cfg, &{biaoshi}_dev, {(Param(p,"Dma",1)==1?"SPI_DMA_CH_AUTO":"SPI_DMA_DISABLED")}));");break;
                    }
                    includes.Add("driver/spi_master.h");
                    shengmingJi.AppendLine($"spi_device_handle_t mx_{biaoshi};");
                    Add($"ESP_ERROR_CHECK(spi_bus_initialize(SPI{suoyin}_HOST, &{biaoshi}_cfg, {(Param(p,"Dma",1)==1?"SPI_DMA_CH_AUTO":"SPI_DMA_DISABLED")}));");
                    string spiShizhong=p.ClockSource.Length>0?$".clock_source = {ClockCatalog.Resolve(project,p,"SPI_CLK_SRC_DEFAULT")}, ":"";
                    Add($"spi_device_interface_config_t {biaoshi}_dev = {{ {spiShizhong}.clock_speed_hz = {Param(p,"ClockHz",1000000)}, .mode = {Param(p,"Mode",0)}, .spics_io_num = {Pin(p.Instance,"CS")}, .queue_size = {Param(p,"QueueSize",4)} }};");
                    Add($"ESP_ERROR_CHECK(spi_bus_add_device(SPI{suoyin}_HOST, &{biaoshi}_dev, &mx_{biaoshi}));");
                    foreach(var device in p.Devices)
                    {
                        string dev=biaoshi+"_dev_"+device.Name;shengmingJi.AppendLine($"spi_device_handle_t mx_{dev};");
                        Add($"spi_device_interface_config_t {dev}_cfg = {{ {spiShizhong}.clock_speed_hz = {device.SpeedHz}, .mode = {device.Mode}, .spics_io_num = {Pin(p.Instance,"CS"+device.ChipSelect)}, .queue_size = {Param(p,"QueueSize",4)} }};");
                        Add($"ESP_ERROR_CHECK(spi_bus_add_device(SPI{suoyin}_HOST, &{dev}_cfg, &mx_{dev}));");
                    }
                    break;
                case "ADC":
                    string attenuation=Param(p,"Attenuation",3) switch {0=>"ADC_ATTEN_DB_0",1=>"ADC_ATTEN_DB_2_5",2=>"ADC_ATTEN_DB_6",_=>"ADC_ATTEN_DB_12"};
                    if(Param(p,"Calibration",0)==1)
                    {
                        includes.Add("esp_adc/adc_cali.h");includes.Add("esp_adc/adc_cali_scheme.h");
                        foreach(var pin in project.Pins.Where(a=>a.Function.StartsWith(p.Instance+"_CH")))
                        {
                            string channel=pin.Function.Split("CH")[1],cal=biaoshi+"_ch"+channel+"_cali";
                            shengmingJi.AppendLine($"adc_cali_handle_t mx_{cal};");
                            Add("#if ADC_CALI_SCHEME_CURVE_FITTING_SUPPORTED");
                            Add($"adc_cali_curve_fitting_config_t {cal}_cfg = {{ .unit_id = ADC_UNIT_{suoyin}, .chan = ADC_CHANNEL_{channel}, .atten = {attenuation}, .bitwidth = ADC_BITWIDTH_DEFAULT }};");
                            Add($"ESP_ERROR_CHECK(adc_cali_create_scheme_curve_fitting(&{cal}_cfg, &mx_{cal}));");
                            Add("#elif ADC_CALI_SCHEME_LINE_FITTING_SUPPORTED");
                            Add($"adc_cali_line_fitting_config_t {cal}_cfg = {{ .unit_id = ADC_UNIT_{suoyin}, .atten = {attenuation}, .bitwidth = ADC_BITWIDTH_DEFAULT{(project.Target=="esp32"?", .default_vref = 1100":"")} }};");
                            Add($"ESP_ERROR_CHECK(adc_cali_create_scheme_line_fitting(&{cal}_cfg, &mx_{cal}));");
                            Add("#else");Add("#error \"ADC calibration scheme unavailable for this target\"");Add("#endif");
                        }
                    }
                    if(Param(p,"Continuous",0)==1)
                    {
                        includes.Add("esp_adc/adc_continuous.h");includes.Add("soc/soc_caps.h");shengmingJi.AppendLine($"adc_continuous_handle_t mx_{biaoshi};");
                        var tongdaoJi=project.Pins.Where(a=>a.Function.StartsWith(p.Instance+"_CH")).ToArray();
                        Add($"adc_continuous_handle_cfg_t {biaoshi}_handle_cfg = {{ .max_store_buf_size = {Param(p,"PoolBytes",4096)}, .conv_frame_size = {Param(p,"FrameBytes",256)} }};");
                        Add($"ESP_ERROR_CHECK(adc_continuous_new_handle(&{biaoshi}_handle_cfg, &mx_{biaoshi}));");
                        Add($"adc_digi_pattern_config_t {biaoshi}_pattern[] = {{");
                        foreach(var channel in tongdaoJi)Add($"    {{ .atten = {attenuation}, .channel = ADC_CHANNEL_{channel.Function.Split("CH")[1]}, .unit = ADC_UNIT_{suoyin}, .bit_width = SOC_ADC_DIGI_MAX_BITWIDTH }},");
                        Add("};");
                        string geshi=profile.Numeric<new Version(5,5)?$", .format = ADC_DIGI_OUTPUT_FORMAT_TYPE{(project.Target is "esp32" or "esp32s2"?1:2)}":"";
                        Add($"adc_continuous_config_t {biaoshi}_cfg = {{ .pattern_num = {tongdaoJi.Length}, .adc_pattern = {biaoshi}_pattern, .sample_freq_hz = {Param(p,"SampleRate",20000)}, .conv_mode = ADC_CONV_SINGLE_UNIT_{suoyin}{geshi} }};");
                        Add($"ESP_ERROR_CHECK(adc_continuous_config(mx_{biaoshi}, &{biaoshi}_cfg));");
                        Add($"ESP_ERROR_CHECK(adc_continuous_start(mx_{biaoshi}));");break;
                    }
                    includes.Add("esp_adc/adc_oneshot.h");
                    shengmingJi.AppendLine($"adc_oneshot_unit_handle_t mx_{biaoshi};");
                    Add($"adc_oneshot_unit_init_cfg_t {biaoshi}_cfg = {{ .unit_id = ADC_UNIT_{suoyin} }};");
                    Add($"ESP_ERROR_CHECK(adc_oneshot_new_unit(&{biaoshi}_cfg, &mx_{biaoshi}));");
                    Add($"adc_oneshot_chan_cfg_t {biaoshi}_channel = {{ .atten = {attenuation}, .bitwidth = ADC_BITWIDTH_DEFAULT }};");
                    foreach (var pin in project.Pins.Where(a => a.Function.StartsWith(p.Instance + "_CH")))
                        Add($"ESP_ERROR_CHECK(adc_oneshot_config_channel(mx_{biaoshi}, ADC_CHANNEL_{pin.Function.Split("CH")[1]}, &{biaoshi}_channel));");
                    break;
                case "LEDC":
                    includes.Add("driver/ledc.h");
                    int weiJi = Param(p,"ResolutionBits",10), dingshiqi = ConfigValidator.LedcTimer(p);
                    int zhankongbi = (int)(((1L << weiJi) - 1) * Param(p,"DutyPercent",50) / 100);
                    if(peripherals.Where(x=>x.Kind=="LEDC"&&ConfigValidator.LedcTimer(x)==dingshiqi).First()==p)
                    {
                        Add($"ledc_timer_config_t {biaoshi}_timer = {{ .speed_mode = LEDC_LOW_SPEED_MODE, .duty_resolution = (ledc_timer_bit_t){weiJi}, .timer_num = LEDC_TIMER_{dingshiqi}, .freq_hz = {Param(p,"FrequencyHz",1000)}, .clk_cfg = {ClockCatalog.Resolve(project,p,"LEDC_AUTO_CLK")} }};");
                        Add($"ESP_ERROR_CHECK(ledc_timer_config(&{biaoshi}_timer));");
                    }
                    string zhongduanLeixing = profile.IsSixOrNewer ? "" : ".intr_type = LEDC_INTR_DISABLE, ";
                    Add($"ledc_channel_config_t {biaoshi}_channel = {{ .gpio_num = {Pin(p.Instance,"PWM")}, .speed_mode = LEDC_LOW_SPEED_MODE, .channel = LEDC_CHANNEL_{suoyin}, {zhongduanLeixing}.timer_sel = LEDC_TIMER_{dingshiqi}, .duty = {zhankongbi}, .hpoint = 0 }};");
                    Add($"ESP_ERROR_CHECK(ledc_channel_config(&{biaoshi}_channel));");
                    break;
                case "GPTimer":
                    includes.Add("driver/gptimer.h");
                    int resolution = Param(p,"ResolutionHz",1000000);
                    int periodUs = Param(p,"PeriodUs",1000000);
                    shengmingJi.AppendLine($"gptimer_handle_t mx_{biaoshi};");
                    Add($"gptimer_config_t {biaoshi}_cfg = {{ .clk_src = {ClockCatalog.Resolve(project,p,"GPTIMER_CLK_SRC_DEFAULT")}, .direction = GPTIMER_COUNT_UP, .resolution_hz = {resolution}, .intr_priority = {Param(p,"InterruptPriority",0)} }};");
                    Add($"ESP_ERROR_CHECK(gptimer_new_timer(&{biaoshi}_cfg, &mx_{biaoshi}));");
                    Add($"uint32_t {biaoshi}_actual_hz = 0;");
                    Add($"ESP_ERROR_CHECK(gptimer_get_resolution(mx_{biaoshi}, &{biaoshi}_actual_hz));");
                    Add($"uint64_t {biaoshi}_ticks = ((uint64_t){biaoshi}_actual_hz * {periodUs}ULL + 500000ULL) / 1000000ULL;");
                    Add($"gptimer_alarm_config_t {biaoshi}_alarm = {{ .alarm_count = {biaoshi}_ticks ? {biaoshi}_ticks : 1, .reload_count = 0, .flags.auto_reload_on_alarm = {Bool(Param(p,"AutoReload",1)==1)} }};");
                    Add($"ESP_ERROR_CHECK(gptimer_set_alarm_action(mx_{biaoshi}, &{biaoshi}_alarm));");
                    Add($"ESP_ERROR_CHECK(gptimer_enable(mx_{biaoshi}));");
                    Add($"ESP_ERROR_CHECK(gptimer_start(mx_{biaoshi}));");
                    break;
                case "ULP": UlpGenerator.Render(project,p,includes,shengmingJi,Add);break;
                default:
                    AdvancedPeripheralGenerator.Render(project,p,suoyin,profile,includes,shengmingJi,Add);
                    break;
            }
        }
        foreach (var pin in project.Pins.Where(p => !p.Function.StartsWith("GPIO_") && !p.Function.StartsWith("ADC")))
        {
            if (pin.PullUp) Add($"ESP_ERROR_CHECK(gpio_pullup_en({pin.Pin}));");
            if (pin.PullDown) Add($"ESP_ERROR_CHECK(gpio_pulldown_en({pin.Pin}));");
        }
        if (project.EnableWifi)
        {
            includes.UnionWith(["esp_wifi.h","esp_event.h","esp_netif.h"]);
            SystemConfiguration.RenderWifi(project,Add);
        }
        if (project.EnableBluetooth)
            SystemConfiguration.RenderBluetooth(project,profile,includes,shengmingJi,Add);
        SystemConfiguration.RenderRtos(project,includes,shengmingJi,Add);
        int shixuSuoyin=0;
        foreach (var renwu in project.Tasks)
        {
            if(renwu.PeriodMs>0)
            {
                includes.Add("esp32mx_timing.h");includes.Add("esp_timer.h");
                shengmingJi.AppendLine(RtosTiming.RenderTask(renwu,shixuSuoyin++));
            }
            else shengmingJi.AppendLine($"__attribute__((weak)) void mx_task_{renwu.Name}(void *arg) {{ (void)arg; for (;;) vTaskDelay(pdMS_TO_TICKS(1000)); }}");
            Add($"ESP_ERROR_CHECK(xTaskCreatePinnedToCore(mx_task_{renwu.Name}, \"{renwu.Name}\", {renwu.StackSize}, NULL, {renwu.Priority}, NULL, {(renwu.Core < 0 ? "tskNO_AFFINITY" : renwu.Core.ToString())}) == pdPASS ? ESP_OK : ESP_FAIL);");
        }
        return string.Join('\n', OrderedIncludes(includes).Select(header => "#include \"" + header + "\"")) + "\n\n/* USER CODE BEGIN Includes / 用户头文件 */\n/* USER CODE END Includes */\n\n" +
            shengmingJi + "\n/* USER CODE BEGIN Declarations / 用户变量及函数 */\n/* USER CODE END Declarations */\n\nvoid esp32mx_init(void)\n{\n    /* USER CODE BEGIN BeforeInit */\n    /* USER CODE END BeforeInit */\n" + initialization + "    /* USER CODE BEGIN AfterInit */\n    /* USER CODE END AfterInit */\n}\n";
    }

    private static string Bool(bool value) => value ? "1" : "0";
}
