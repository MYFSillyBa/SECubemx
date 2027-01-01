using System.Globalization;
using System.Reflection;
using System.Xml.Linq;

namespace ESP32CubeMX.Core;

public static partial class Stm32NativeProjectGenerator
{
    private const string NativeToolchain="""
        set(CMAKE_SYSTEM_NAME Generic)
        set(CMAKE_SYSTEM_PROCESSOR arm)
        set(CMAKE_TRY_COMPILE_TARGET_TYPE STATIC_LIBRARY)
        set(CMAKE_C_COMPILER arm-none-eabi-gcc)
        set(CMAKE_ASM_COMPILER arm-none-eabi-gcc)
        """;
    private static string CmakeQuote(string path)
        => "\""+path.Replace('\\','/').Replace("\"","\\\"").Replace(";","\\;").Replace("$","\\$")+"\"";
    private static string scyscmake(Spec spec,string name,IEnumerable<string> sources,IEnumerable<string> includes)
    {
        string wenjianJi=string.Join("\n  ",sources.Select(CmakeQuote));
        string inc=string.Join("\n  ",includes.Select(CmakeQuote));
        return $$"""
            cmake_minimum_required(VERSION 3.20)
            project({{name}} LANGUAGES C ASM)
            set(CMAKE_C_STANDARD 11)
            set(CMAKE_C_STANDARD_REQUIRED ON)
            add_executable({{name}}.elf
              {{wenjianJi}}
            )
            target_include_directories({{name}}.elf PRIVATE
              {{inc}}
            )
            target_compile_definitions({{name}}.elf PRIVATE USE_HAL_DRIVER {{spec.Define}})
            target_compile_options({{name}}.elf PRIVATE {{spec.Flags}} -ffunction-sections -fdata-sections -Os)
            target_link_options({{name}}.elf PRIVATE {{spec.Flags}}
              "-T${CMAKE_CURRENT_SOURCE_DIR}/memory.ld"
              -Wl,--gc-sections "-Wl,-Map=${CMAKE_CURRENT_BINARY_DIR}/{{name}}.map"
              --specs=nano.specs --specs=nosys.specs)
            set_property(TARGET {{name}}.elf APPEND PROPERTY LINK_DEPENDS "${CMAKE_CURRENT_SOURCE_DIR}/memory.ld")
            find_program(ARM_OBJCOPY arm-none-eabi-objcopy REQUIRED)
            add_custom_command(TARGET {{name}}.elf POST_BUILD
              COMMAND "${ARM_OBJCOPY}" -O binary "$<TARGET_FILE:{{name}}.elf>" "${CMAKE_CURRENT_BINARY_DIR}/{{name}}.bin"
              COMMAND "${ARM_OBJCOPY}" -O ihex "$<TARGET_FILE:{{name}}.elf>" "${CMAKE_CURRENT_BINARY_DIR}/{{name}}.hex"
              VERBATIM)
            """;
    }
    private static string scljjb(Spec spec)=>$$"""
        /* SECubemx standalone device linker profile. Flash and main SRAM only. */
        ENTRY(Reset_Handler)
        MEMORY {
          FLASH (rx) : ORIGIN = 0x08000000, LENGTH = {{spec.FlashK}}K
          RAM (xrw) : ORIGIN = 0x{{spec.RamBase:X8}}, LENGTH = {{spec.RamK}}K
        }
        _estack = ORIGIN(RAM) + LENGTH(RAM);
        _Min_Heap_Size = 0x200;
        _Min_Stack_Size = 0x400;
        SECTIONS {
          .isr_vector : { . = ALIGN(4); KEEP(*(.isr_vector)); . = ALIGN(4); } > FLASH
          .text : { . = ALIGN(4); *(.text .text*) *(.rodata .rodata*) *(.glue_7*) KEEP(*(.init)) KEEP(*(.fini)) . = ALIGN(4); _etext = .; } > FLASH
          .ARM.extab : { *(.ARM.extab* .gnu.linkonce.armextab.*) } > FLASH
          .ARM.exidx : { __exidx_start = .; *(.ARM.exidx*) __exidx_end = .; } > FLASH
          .preinit_array : { PROVIDE_HIDDEN(__preinit_array_start = .); KEEP(*(.preinit_array*)) PROVIDE_HIDDEN(__preinit_array_end = .); } > FLASH
          .init_array : { PROVIDE_HIDDEN(__init_array_start = .); KEEP(*(SORT(.init_array.*))) KEEP(*(.init_array*)) PROVIDE_HIDDEN(__init_array_end = .); } > FLASH
          .fini_array : { PROVIDE_HIDDEN(__fini_array_start = .); KEEP(*(SORT(.fini_array.*))) KEEP(*(.fini_array*)) PROVIDE_HIDDEN(__fini_array_end = .); } > FLASH
          .data : { . = ALIGN(4); _sdata = .; *(.data .data*) . = ALIGN(4); _edata = .; } > RAM AT > FLASH
          _sidata = LOADADDR(.data);
          .bss (NOLOAD) : { . = ALIGN(4); _sbss = .; __bss_start__ = .; *(.bss .bss*) *(COMMON) . = ALIGN(4); _ebss = .; __bss_end__ = .; } > RAM
          ._user_heap_stack (NOLOAD) : {
            . = ALIGN(8); PROVIDE(end = .); PROVIDE(_end = .);
            . += _Min_Heap_Size; . += _Min_Stack_Size; . = ALIGN(8);
          } > RAM
        }
        """;
    private static string scyskeil(Spec spec,string name,IEnumerable<string> sources,IEnumerable<string> includes,Model model)
    {
        using var shujuliu=Assembly.GetExecutingAssembly().GetManifestResourceStream("ESP32CubeMX.Core.Templates.stm32_keil.uvprojx")
            ??throw Bad("Keil XML base template missing.");
        using var duquqi=new StreamReader(shujuliu);
        XDocument wendang=XDocument.Parse(duquqi.ReadToEnd());
        var mubiao=wendang.Root!.Element("Targets")!.Element("Target")!;
        void Set(XElement container,string key,string value)
        {
            var node=container.Element(key);if(node is null)container.Add(new XElement(key,value));else node.Value=value;
        }
        string Hex(uint n)=>"0x"+n.ToString("X",CultureInfo.InvariantCulture);
        string Win(string path)=>path.Replace('/','\\');
        Set(mubiao,"TargetName",name);Set(mubiao,"uAC6","1");
        var xuanxiang=mubiao.Element("TargetOption")!;
        var gongtongXiang=xuanxiang.Element("TargetCommonOption")!;
        Set(gongtongXiang,"OutputDirectory","build_keil\\");Set(gongtongXiang,"OutputName",name);Set(gongtongXiang,"ListingPath",".\\build_keil\\");
        Set(gongtongXiang,"Device",spec.Reference);Set(gongtongXiang,"Vendor","STMicroelectronics");Set(gongtongXiang,"CreateHexFile","1");
        string fpu=spec.Family is "F1" or "G0"?"":spec.Family is "F4" or "G4" or "L4"?" FPU2":" FPU3";
        Set(gongtongXiang,"Cpu",$"IRAM({Hex(spec.RamBase)}-{Hex(spec.RamBase+(uint)spec.RamK*1024-1)}) IROM(0x08000000-{Hex(0x08000000u+(uint)spec.FlashK*1024-1)}) CLOCK({model.Clock.Hclk}) CPUTYPE(\"{spec.Cpu}\"){fpu}");
        var arm=xuanxiang.Element("TargetArmAds")!;
        var armMisc=arm.Element("ArmAdsMisc")!;
        Set(armMisc,"AdsCpuType","\""+spec.Cpu+"\"");
        var mem=armMisc.Element("OnChipMemories");
        if(mem is not null)
        {
            void Memory(string key,uint addr,uint size)
            {
                var node=mem.Element(key);if(node is null)return;
                Set(node,"StartAddress",Hex(addr));Set(node,"Size",Hex(size));
            }
            Memory("IRAM",spec.RamBase,(uint)spec.RamK*1024);
            Memory("IROM",0x08000000,(uint)spec.FlashK*1024);
            // OCR regions must agree with linker/target memory; clear stale Discovery regions.
            foreach(var node in mem.Elements().Where(e=>e.Name.LocalName.StartsWith("OCR_RVCT",StringComparison.Ordinal)))
            {Set(node,"StartAddress","0x0");Set(node,"Size","0x0");}
            Memory("OCR_RVCT4",0x08000000,(uint)spec.FlashK*1024);
            Memory("OCR_RVCT9",spec.RamBase,(uint)spec.RamK*1024);
        }
        var compiler=arm.Element("Cads")!.Element("VariousControls")!;
        Set(compiler,"Define","USE_HAL_DRIVER,"+spec.Define); Set(compiler,"MiscControls","-std=c11");
        Set(compiler,"IncludePath",string.Join(";",includes.Select(Win)));
        var linker=arm.Element("LDads");
        if(linker is not null){Set(linker,"umfTarg","1");Set(linker,"ScatterFile","");}
        var fenzuJi=mubiao.Element("Groups")!;fenzuJi.RemoveNodes();
        foreach(var grouping in sources.GroupBy(path=>path.Contains("Core/Src/",StringComparison.OrdinalIgnoreCase)?"Core":path.Contains("_HAL_Driver/",StringComparison.OrdinalIgnoreCase)?"HAL":"CMSIS"))
        {
            var fenzu=new XElement("Group",new XElement("GroupName",grouping.Key),
                new XElement("Files",grouping.Select(path=>new XElement("File",new XElement("FileName",Path.GetFileName(path)),new XElement("FileType",path.EndsWith(".s",StringComparison.OrdinalIgnoreCase)?2:1),new XElement("FilePath",Win(path))))));
            fenzuJi.Add(fenzu);
        }
        // No stale Discovery BSP, Pack component auto-injection or RTE source.
        wendang.Root.Element("RTE")?.Remove();
        wendang.Root.Add(new XElement("RTE",new XElement("apis"),new XElement("components"),new XElement("files")));
        return "<?xml version=\"1.0\" encoding=\"UTF-8\"?>\n"+wendang.Root+"\n";
    }
    private static string RenderNativeReadme(Spec spec,Stm32OfficialProject p,string name,Model model,string sdk)
    {
        var build=p.Toolchain=="CMake"?
            $$"""
            From a command prompt with GNU Arm Embedded GCC, CMake and Ninja:
            ~~~powershell
            cmake -S . -B build -G Ninja -DCMAKE_TOOLCHAIN_FILE=cmake/gcc-arm-none-eabi.cmake
            cmake --build build
            ~~~
            Output: build/{{name}}.elf, .hex and .bin.
            """ :
            $"Open {name}.uvprojx in Keil uVision with the matching device family pack and Arm Compiler 6. Build before use.";
        return $$"""
            # {{name}}
            Generated with SECubemx standalone C# HAL renderer. No STM32CubeMX or Java process is needed.
            Device: {{spec.Reference}} ({{spec.Define}}), {{spec.FlashK}} KiB Flash, {{spec.RamK}} KiB main SRAM.
            SYSCLK={{model.Clock.Sys}} Hz, HCLK={{model.Clock.Hclk}} Hz, PCLK1={{model.Clock.Apb1}} Hz, PCLK2={{model.Clock.Apb2}} Hz.
            SDK: {{Path.GetFileName(sdk)}}, library mode: {{p.LibraryCopyMode}}.
            {{build}}
            {{(model.F1NoDebug?"WARNING: This verified SYS No Debug selection disables JTAG and SWD when firmware runs. Select Serial Wire before generating if SWD debugging is needed.":"")}}

            The renderer currently supports the bounded device/clock/GPIO/asynchronous UART/basic SPI/I2C configurations explicitly accepted during generation.
            Unsupported settings stop generation, rather than producing incomplete initialization or using CubeMX as a fallback.
            Original SDK source/header licensing notices are retained. The generated .ioc is the confirmed configuration snapshot.
            Edit application code only within USER CODE markers; outside-marker edits and unmanaged files are protected.
            Use a new output directory if the generated file set changes. Keep independent backups before regeneration.
            The generated project is not a hardware/board wiring validation. No flashing or hardware testing was performed.
            """;
    }
}
