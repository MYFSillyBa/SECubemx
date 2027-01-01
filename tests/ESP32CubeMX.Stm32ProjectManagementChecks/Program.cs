using System.Text;
using ESP32CubeMX.Core;

if(args.Length!=4)throw new ArgumentException("Supply three real classic F103 IOC fixtures (full, used, reference) and a new output folder.");
var dbPath=Stm32OfficialDatabase.DiscoverInstallation()??throw new Exception("Install the official STM32 database first.");
var db=Stm32OfficialDatabase.Open(dbPath);
var engine=new Stm32NativeEngine(db);
string output=Path.GetFullPath(args[3]);Directory.CreateDirectory(output);
int checks=0;
void Check(bool b,string label){if(!b)throw new InvalidOperationException("FAIL "+label); Console.WriteLine("PASS "+label);checks++;}
string[] modes=["copy all","copy only","copy as reference"];
for(int i=0;i<3;i++){
    string source=Path.GetFullPath(args[i]);byte[] original=File.ReadAllBytes(source);
    var o=Stm32IocDocument.Parse(File.ReadAllText(source));var p=Stm32OfficialProjectStore.ImportIoc(source,db);
    Check(p.Name==o["ProjectManager.ProjectName"]&&p.Toolchain=="CMake"&&p.Compiler=="GCC"
      &&p.SplitPeripheralFiles==(i!=0)&&p.LibraryCopyMode==modes[i],modes[i]+": actual import settings");
    var r=engine.Confirm(p);Check(r.Succeeded&&r.Project?.ValidationSource=="Native",modes[i]+": confirmed");p=r.Project!;
    var a=Stm32IocDocument.Parse(p.VerifiedIoc);
    Check(o.All(k=>a.GetValueOrDefault(k.Key)==k.Value),modes[i]+": every original official IOC key/value preserved");
    string folder=Path.Combine(output,p.Name+"-generated");var gen=await engine.GenerateAsync(p,folder);
    Check(gen.Succeeded,modes[i]+": generation "+string.Join(";",gen.Errors));
    string main=Path.Combine(folder,"Core/Src/main.c"),gp=Path.Combine(folder,"Core/Src/gpio.c"),up=Path.Combine(folder,"Core/Src/usart1.c");
    Check(File.Exists(gp)==p.SplitPeripheralFiles&&File.Exists(up)==p.SplitPeripheralFiles,modes[i]+": requested split layout");
    string gpio=File.ReadAllText(p.SplitPeripheralFiles?gp:main),uart=File.ReadAllText(p.SplitPeripheralFiles?up:main);
    Check(gpio.Contains("GPIO_PIN_13")&&gpio.Contains("GPIO_PIN_RESET")&&gpio.Contains("GPIO_MODE_OUTPUT_PP")
        &&gpio.Contains("GPIO_PIN_9")&&gpio.Contains("GPIO_MODE_AF_PP")&&gpio.Contains("GPIO_PIN_10")&&gpio.Contains("GPIO_MODE_INPUT")
        && File.ReadAllText(Path.Combine(folder,"Core/Inc/main.h")).Contains("#define STATUS_LED_Pin GPIO_PIN_13"),modes[i]+": official LED/GPIO/USART pin behavior");
    Check(uart.Contains("BaudRate = 57600;")&&uart.Contains("UART_WORDLENGTH_8B")&&uart.Contains("UART_STOPBITS_1")
        &&uart.Contains("UART_PARITY_NONE")&&uart.Contains("UART_MODE_TX_RX"),modes[i]+": UART values agree");
    string reg=File.ReadAllText(main);
    Check(reg.Contains("RCC_PLLSOURCE_HSI_DIV2")&&reg.Contains("RCC_PLL_MUL12")&&reg.Contains("RCC_HCLK_DIV2")&&reg.Contains("FLASH_LATENCY_1"),modes[i]+": official RCC settings emitted");
    string hal=Path.Combine(folder,"Drivers/STM32F1xx_HAL_Driver");
    Check(Directory.Exists(hal)==(i!=2)&&File.Exists(Path.Combine(hal,"Src/stm32f1xx_hal_spi.c"))==(i==0),modes[i]+": physical library-copy policy");
    if(i!=2) Check(File.Exists(Path.Combine(hal,"LICENSE.txt")),modes[i]+": SDK license retained");
    Check(File.ReadAllBytes(source).AsSpan().SequenceEqual(original),modes[i]+": source remains byte-identical after generation");
    if(i==0){
        File.WriteAllText(main,reg.Replace("/* USER CODE END 2 */","volatile int saved_user_value=37; (void)saved_user_value;\n  /* USER CODE END 2 */"),new UTF8Encoding(false));
        gen=await engine.GenerateAsync(p,folder);
        Check(gen.Succeeded&&File.ReadAllText(main).Contains("saved_user_value=37"),"copy all: regenerates without losing protected user block");
        var user=File.ReadAllBytes(main);
        Check(File.ReadAllBytes(source).AsSpan().SequenceEqual(original),"copy all: source IOC unaffected by regeneration");
        Stm32OfficialProjectStore.ApplyProjectManagement(p,"F103UserEdited","CMake","GCC",p.FirmwarePath,true,"copy as reference");
        r=engine.Confirm(p);Check(r.Succeeded,"edited project management confirmed");p=r.Project!;
        var updated=Stm32IocDocument.Parse(p.VerifiedIoc);
        Check(updated["ProjectManager.ProjectName"]=="F103UserEdited"&&updated["ProjectManager.ProjectFileName"]=="F103UserEdited.ioc"
          &&updated["ProjectManager.CoupleFile"]=="true"&&updated["ProjectManager.LibraryCopy"]=="2","edited settings written into native IOC");
        string exported=Path.Combine(output,"F103UserEdited.ioc");
        Stm32OfficialIocStore.SaveVerified(exported,p);var back=Stm32OfficialProjectStore.ImportIoc(exported,db);
        Check(back.Name==p.Name&&back.LibraryCopyMode==p.LibraryCopyMode&&back.SplitPeripheralFiles&&back.Toolchain=="CMake","edited IOC reimports with saved options");
        Check(File.ReadAllBytes(source).AsSpan().SequenceEqual(original)&&File.ReadAllBytes(main).AsSpan().SequenceEqual(user),"export does not overwrite original or generated user source");
    }
}
Console.WriteLine($"{checks} STM32 project-management real fixture checks passed. {output}");
