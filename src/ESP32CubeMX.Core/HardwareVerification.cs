using System.Diagnostics;
using System.Globalization;
using System.IO.Ports;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace ESP32CubeMX.Core;

public sealed record HardwareTestResult(string Name,string Kind,bool Passed,double ElapsedMs,string Detail);
public sealed record HardwareTestReport(string Target,string Project,string Port,DateTimeOffset CapturedAt,IReadOnlyList<HardwareTestResult> Tests,IReadOnlyList<TraceMeasurement> Timing)
{
    public bool Passed=>Tests.Count>0&&Tests.All(t=>t.Passed);
}
public interface IHardwareTestTransport:IDisposable
{
    string Description {get;}
    Task<string> ExchangeAsync(string request,string prefix,int timeoutMs,CancellationToken token);
}

public sealed class SerialHardwareTransport: IHardwareTestTransport
{
    private readonly SerialPort serial;
    public string Description=>serial.PortName;
    public SerialHardwareTransport(string port,int baud)
    {
        if(!SerialPort.GetPortNames().Contains(port,StringComparer.OrdinalIgnoreCase))throw new ArgumentException("请选择当前已连接的串口。");
        serial=new SerialPort(port,baud,Parity.None,8,StopBits.One){ReadTimeout=100,WriteTimeout=1000,NewLine="\n",DtrEnable=false,RtsEnable=false};
        serial.Open();
    }
    public async Task<string> ExchangeAsync(string request,string prefix,int timeoutMs,CancellationToken token)
    {
        return await Task.Run(()=>{
            token.ThrowIfCancellationRequested();
            serial.WriteLine(request);
            var yiyongShijian=Stopwatch.StartNew();
            while(yiyongShijian.ElapsedMilliseconds<timeoutMs)
            {
                token.ThrowIfCancellationRequested();
                try
                {
                    string hangWenben=serial.ReadLine().Trim();
                    if(hangWenben.StartsWith(prefix,StringComparison.Ordinal))return hangWenben[prefix.Length..];
                }
                catch(TimeoutException){}
            }
            throw new TimeoutException("目标固件未在规定时间返回匹配的测试帧。");
        },token);
    }
    public void Dispose()=>serial.Dispose();
}

public static class HardwareVerification
{
    public static readonly string[] TestKinds=["Ping","GpioRead","GpioLoopback","AdcRange","ProtocolRecovery","I2cRecovery","Timing","ResetReason","RebootRecovery"];
    public static string Fingerprint(ProjectConfig project)=>Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(project,ProjectStore.Json)))).ToLowerInvariant()[..16];

    public static IEnumerable<Diagnostic> Validate(ProjectConfig project)
    {
        var peizhi=project.Verification;
        if(!peizhi.EnableTargetAgent)yield break;
        var waishe=ConfigValidator.EffectivePeripherals(project).FirstOrDefault(p=>p.Instance==peizhi.TestUart&&p.Kind=="UART");
        bool fasongXinhao=project.Pins.Any(p=>p.Function==peizhi.TestUart+"_TX"),jieshouXinhao=project.Pins.Any(p=>p.Function==peizhi.TestUart+"_RX");
        if(waishe is null||!fasongXinhao||!jieshouXinhao||ConfigValidator.Number(waishe,"DmaMode",0)!=0||ConfigValidator.Number(waishe,"Rs485",0)!=0||ConfigValidator.Number(waishe,"Parity",0)!=0||ConfigValidator.Number(waishe,"DataBits",8)!=8||ConfigValidator.Number(waishe,"StopBits",1)!=1)
            yield return new("错误","在环测试需要已配置普通 UART 的 TX、RX，使用 8N1、无 DMA 和无 RS485 模式。","硬件在环");
        foreach(int yinjiao in peizhi.WritableTestPins.Distinct())
            if(!project.Pins.Any(p=>p.Pin==yinjiao&&p.Function is "GPIO_Output" or "GPIO_InputOutput" or "GPIO_OpenDrain"))
                yield return new("错误",$"测试输出 GPIO{yinjiao} 没有配置为可写 GPIO。","硬件在环");
        if(project.ApplicationActions.Any(a=>a.Kind=="UartEcho"&&project.BoardDevices.Any(d=>d.Name==a.Device&&d.BusInstance==peizhi.TestUart)))
            yield return new("错误","业务 UART 回显与在环测试代理不能同时占用同一个串口。","硬件在环");
        foreach(var test in peizhi.HardwareTests)
        {
            if(!TestKinds.Contains(test.Kind)||string.IsNullOrWhiteSpace(test.Name)||test.Iterations is <1 or >10000||test.TimeoutMs is <50 or >30000||test.Minimum>test.Maximum)
                yield return new("错误",$"测试 {test.Name} 的类型、重复次数、超时或范围无效。","硬件在环");
            if(test.Kind=="RebootRecovery"&&!peizhi.AllowResetTest)yield return new("错误","复位恢复测试需要明确启用目标复位。","硬件在环");
            if(test.Kind=="I2cRecovery"&&(test.Value is <8 or >119||test.OutputPin is <8 or >119||test.OutputPin==test.Value||
                !ConfigValidator.EffectivePeripherals(project).Any(p=>p.Instance=="I2C"+test.Pin&&p.Kind=="I2C"&&ConfigValidator.Number(p,"Role",0)==0)))
                yield return new("错误",$"测试 {test.Name} 需要 I2C 主机号、实际从机地址及独立空闲地址（7 位十进制 8–119）。","硬件在环");
            if(test.Kind=="GpioLoopback"&&(!peizhi.WritableTestPins.Contains(test.OutputPin)||test.OutputPin==test.Pin||!project.Pins.Any(p=>p.Pin==test.Pin&&p.Function is "GPIO_Input" or "GPIO_InputOutput" or "GPIO_Interrupt")))
                yield return new("错误",$"测试 {test.Name} 需要获准输出和独立输入引脚。","硬件在环");
            if(test.Kind=="GpioRead"&&!project.Pins.Any(p=>p.Pin==test.Pin&&p.Function is "GPIO_Input" or "GPIO_InputOutput" or "GPIO_Interrupt" or "GPIO_OpenDrain"))
                yield return new("错误",$"测试 {test.Name} 引用的 GPIO 未配置输入。","硬件在环");
            if(test.Kind=="AdcRange"&&!project.Pins.Any(p=>p.Pin==test.Pin&&p.Function.StartsWith("ADC")&&!ConfigValidator.EffectivePeripherals(project).Any(b=>b.Instance==p.Function.Split('_')[0]&&ConfigValidator.Number(b,"Continuous",0)==1)))
                yield return new("错误",$"测试 {test.Name} 需要一次性 ADC 采样引脚。","硬件在环");
        }
    }

    public static int BaudRate(ProjectConfig project)=>ConfigValidator.Number(ConfigValidator.EffectivePeripherals(project).Single(p=>p.Instance==project.Verification.TestUart),"BaudRate",115200);

    public static async Task<HardwareTestReport> RunAsync(ProjectConfig project,IHardwareTestTransport transport,Action<string>? progress=null,CancellationToken token=default)
    {
        if(!project.Verification.EnableTargetAgent)throw new InvalidOperationException("请先启用测试代理并编译烧录测试固件。");
        var cuowuJi=Validate(project).Where(d=>d.Severity=="错误").ToArray();
        if(cuowuJi.Length>0)throw new InvalidOperationException(string.Join("\n",cuowuJi.Select(d=>d.Message)));
        async Task<string> Command(string command,int timeout,bool restore=false)
        {
            string biaoshi=Guid.NewGuid().ToString("N")[..12];
            return await transport.ExchangeAsync("MX "+biaoshi+" "+command,"MX "+biaoshi+" ",timeout,restore?CancellationToken.None:token);
        }
        string yuqiZhi=$"OK {project.Target} {project.Name} {Fingerprint(project)}";
        string hello=await Command("HELLO",4000);
        if(hello!=yuqiZhi)throw new IOException("目标身份或工程指纹不匹配，请确认烧录的是本次生成的测试固件。");
        var tests=project.Verification.HardwareTests.Count>0?project.Verification.HardwareTests:new List<HardwareTestCase>{new(){Name="连接检查",Kind="Ping",Iterations=5},new(){Name="协议错误恢复",Kind="ProtocolRecovery"}};
        var jieguoJi=new List<HardwareTestResult>();var traces=new List<TraceMeasurement>();
        foreach(var test in tests)
        {
            token.ThrowIfCancellationRequested();progress?.Invoke("执行 "+test.Name);
            var yiyongShijian=Stopwatch.StartNew();bool pass=true;string xiangqing="";double maximumMs=0;
            try
            {
                for(int xunhuanSuoyin=0;xunhuanSuoyin<test.Iterations;xunhuanSuoyin++)
                {
                    var qidian=Stopwatch.StartNew();string xiangying;
                    switch(test.Kind)
                    {
                        case "Ping":
                            xiangying=await Command("PING",test.TimeoutMs);pass=xiangying=="OK PONG";xiangqing=xiangying;break;
                        case "ProtocolRecovery":
                            xiangying=await Command("INVALID_COMMAND",test.TimeoutMs);
                            pass=xiangying.StartsWith("ERR")&&await Command("PING",test.TimeoutMs)=="OK PONG";xiangqing=xiangying+"；后续 PING "+(pass?"通过":"失败");break;
                        case "I2cRecovery":
                            xiangying=await Command($"I2C_PROBE {test.Pin} {test.Value}",test.TimeoutMs);
                            string nack=await Command($"I2C_PROBE {test.Pin} {test.OutputPin}",test.TimeoutMs);
                            string recovered=await Command($"I2C_PROBE {test.Pin} {test.Value}",test.TimeoutMs);
                            pass=xiangying=="OK"&&nack=="ERR NACK"&&recovered=="OK";xiangqing=$"正常地址 {xiangying} · 空闲地址 {nack} · 再次访问 {recovered}";break;
                        case "GpioRead":
                            xiangying=await Command($"READ {test.Pin}",test.TimeoutMs);pass=xiangying==$"OK {test.Value}";xiangqing=xiangying;break;
                        case "GpioLoopback":
                            int chushiZhi=project.Pins.Single(p=>p.Pin==test.OutputPin).InitialHigh?1:0;
                            try
                            {
                                pass=await Command($"WRITE {test.OutputPin} 0",test.TimeoutMs)=="OK"&&await Command($"READ {test.Pin}",test.TimeoutMs)=="OK 0"&&
                                     await Command($"WRITE {test.OutputPin} 1",test.TimeoutMs)=="OK"&&await Command($"READ {test.Pin}",test.TimeoutMs)=="OK 1";
                                xiangqing=pass?"低、高电平回环均正确。":"输入电平与输出不匹配。";
                            }
                            finally{try{if(await Command($"WRITE {test.OutputPin} {chushiZhi}",test.TimeoutMs,true)!="OK")throw new IOException("目标未确认电平恢复。");}catch(Exception ex){pass=false;xiangqing+=" 恢复初始电平失败："+ex.Message;progress?.Invoke(xiangqing);}}
                            break;
                        case "AdcRange":
                            xiangying=await Command($"ADC {test.Pin}",test.TimeoutMs);
                            pass=xiangying.StartsWith("OK ")&&int.TryParse(xiangying[3..],out int yangben)&&yangben>=test.Minimum&&yangben<=test.Maximum;xiangqing=xiangying;break;
                        case "ResetReason":
                            xiangying=await Command("RESET_REASON",test.TimeoutMs);pass=xiangying.StartsWith("OK ")&&(test.Value<0||xiangying==$"OK {test.Value}");xiangqing=xiangying;break;
                        case "RebootRecovery":
                            xiangying=await Command("REBOOT",test.TimeoutMs);if(xiangying!="OK"){pass=false;xiangqing=xiangying;break;}
                            await Task.Delay(600,token);
                            pass=false;var recovery=Stopwatch.StartNew();
                            while(recovery.ElapsedMilliseconds<test.TimeoutMs)
                            {
                                try{if(await Command("HELLO",Math.Min(500,test.TimeoutMs))==yuqiZhi){pass=true;break;}}catch(TimeoutException){}
                            }
                            xiangqing=pass?$"身份恢复，恢复时间 {recovery.ElapsedMilliseconds+600} ms":"复位后超时";break;
                        case "Timing":
                            xiangying=await Command("TIMING "+test.Value,test.TimeoutMs);
                            string[] zuchengBufen=xiangying.Split(' ',StringSplitOptions.RemoveEmptyEntries);
                            pass=zuchengBufen.Length==8&&zuchengBufen[0]=="OK"&&zuchengBufen.Skip(2).All(v=>long.TryParse(v,out var n)&&n>=0);
                            if(pass)
                            {
                                var t=new TraceMeasurement(zuchengBufen[1],long.Parse(zuchengBufen[2]),long.Parse(zuchengBufen[3]),long.Parse(zuchengBufen[4]),long.Parse(zuchengBufen[5]),long.Parse(zuchengBufen[6]),int.Parse(zuchengBufen[7]));
                                traces.RemoveAll(x=>x.Task==t.Task);traces.Add(t);pass=t.Count>0&&t.DeadlineMisses==0&&(test.Maximum<=0||t.MaxResponseUs<=test.Maximum);
                            }
                            xiangqing=xiangying;break;
                        default:pass=false;xiangqing="不支持的测试类型。";break;
                    }
                    maximumMs=Math.Max(maximumMs,qidian.Elapsed.TotalMilliseconds);
                    if(!pass)break;
                }
            }
            catch(OperationCanceledException) when(token.IsCancellationRequested){throw;}
            catch(Exception ex){pass=false;xiangqing=ex.Message;}
            jieguoJi.Add(new(test.Name,test.Kind,pass,yiyongShijian.Elapsed.TotalMilliseconds,$"{xiangqing} · 单次最长 {maximumMs:0.###} ms"));
            progress?.Invoke((pass?"通过 ":"失败 ")+test.Name+" "+xiangqing);
        }
        return new(project.Target,project.Name,transport.Description,DateTimeOffset.UtcNow,jieguoJi,traces);
    }

    public static string RenderAgent(ProjectConfig project)
    {
        int duankou=int.Parse(project.Verification.TestUart[4..]);
        var daima=new StringBuilder($"""
            #include "esp32mx.h"
            #include "esp_system.h"
            #include "driver/gpio.h"
            #include "driver/uart.h"
            #include "freertos/FreeRTOS.h"
            #include "freertos/task.h"
            #include <stdio.h>
            #include <string.h>
            #include <inttypes.h>
            #define TEST_UART UART_NUM_{duankou}
            """+"\n");
        bool timing=project.Tasks.Any(t=>t.PeriodMs>0);
        if(timing)daima.AppendLine("#include \"esp32mx_timing.h\"");
        daima.AppendLine("""
            static void reply(const char *id, const char *text)
            {
                char buffer[200];
                int n = snprintf(buffer, sizeof(buffer), "MX %s %s\n", id, text);
                if (n > 0 && n < sizeof(buffer)) uart_write_bytes(TEST_UART, buffer, n);
            }
            static bool allowed_read(int pin)
            {
                switch (pin) {
            """);
        foreach(var pin in project.Pins.Where(p=>p.Function is "GPIO_Input" or "GPIO_InputOutput" or "GPIO_Interrupt" or "GPIO_OpenDrain").Select(p=>p.Pin).Distinct())daima.AppendLine($"    case {pin}: return true;");
        daima.AppendLine("    default: return false;\n    }\n}\nstatic bool allowed_write(int pin)\n{\n    switch (pin) {");
        foreach(int pin in project.Verification.WritableTestPins.Distinct())daima.AppendLine($"    case {pin}: return true;");
        daima.AppendLine("    default: return false;\n    }\n}\nstatic esp_err_t adc_read(int pin, int *value)\n{\n    (void)value;\n    switch (pin) {");
        foreach(var pin in project.Pins.Where(p=>p.Function.StartsWith("ADC")&&!ConfigValidator.EffectivePeripherals(project).Any(b=>b.Instance==p.Function.Split('_')[0]&&ConfigValidator.Number(b,"Continuous",0)==1)))
            daima.AppendLine($"    case {pin.Pin}: return adc_oneshot_read(mx_{pin.Function.Split('_')[0].ToLowerInvariant()}, ADC_CHANNEL_{pin.Function.Split("CH")[1]}, value);");
        daima.AppendLine("    default: return ESP_ERR_INVALID_ARG;\n    }\n}");
        var i2cBuses=ConfigValidator.EffectivePeripherals(project).Where(p=>p.Kind=="I2C"&&ConfigValidator.Number(p,"Role",0)==0).ToArray();
        if(i2cBuses.Length>0)
        {
            daima.AppendLine("static esp_err_t probe_i2c(int bus, int address)\n{\n    if (address < 8 || address > 119) return ESP_ERR_INVALID_ARG;\n    switch (bus) {");
            foreach(var zongxian in i2cBuses)daima.AppendLine($"    case {zongxian.Instance[3..]}: return i2c_master_probe(mx_{zongxian.Instance.ToLowerInvariant()}, (uint16_t)address, 100);");
            daima.AppendLine("    default: return ESP_ERR_INVALID_ARG;\n    }\n}");
        }
        daima.AppendLine("""
            static void handle_line(const char *line)
            {
                char id[16], command[32], out[170];
                int pin = -1, value = -1;
                if (sscanf(line, "MX %15s %31s %d %d", id, command, &pin, &value) < 2) return;
            """);
        daima.AppendLine($"    if (strcmp(command, \"HELLO\") == 0) {{ reply(id, \"OK {project.Target} {project.Name} {Fingerprint(project)}\"); return; }}");
        daima.AppendLine("""
                if (strcmp(command, "PING") == 0) { reply(id, "OK PONG"); return; }
                if (strcmp(command, "READ") == 0 && allowed_read(pin)) {
                    snprintf(out, sizeof(out), "OK %d", gpio_get_level(pin)); reply(id, out); return;
                }
                if (strcmp(command, "WRITE") == 0 && allowed_write(pin) && (value == 0 || value == 1)) {
                    reply(id, gpio_set_level(pin, value) == ESP_OK ? "OK" : "ERR GPIO"); return;
                }
                if (strcmp(command, "ADC") == 0 && adc_read(pin, &value) == ESP_OK) {
                    snprintf(out, sizeof(out), "OK %d", value); reply(id, out); return;
                }
                if (strcmp(command, "RESET_REASON") == 0) {
                    snprintf(out, sizeof(out), "OK %d", (int)esp_reset_reason()); reply(id, out); return;
                }
            """);
        if(i2cBuses.Length>0)daima.AppendLine("""
                if (strcmp(command, "I2C_PROBE") == 0) {
                    esp_err_t err = probe_i2c(pin, value);
                    reply(id, err == ESP_OK ? "OK" : err == ESP_ERR_NOT_FOUND ? "ERR NACK" : "ERR I2C");
                    return;
                }
            """);
        if(timing)daima.AppendLine("""
                if (strcmp(command, "TIMING") == 0 && pin >= 0) {
                    mx_task_timing_t m;
                    if (esp32mx_timing_get((size_t)pin, &m)) {
                        snprintf(out, sizeof(out), "OK %s %" PRIu64 " %" PRId64 " %" PRId64 " %" PRId64 " %" PRIu64 " %" PRIu32,
                            esp32mx_timing_name((size_t)pin), m.count, m.max_execution_us, m.max_response_us, m.max_jitter_us, m.deadline_misses, m.stack_watermark);
                        reply(id, out); return;
                    }
                }
            """);
        if(project.Verification.AllowResetTest)daima.AppendLine("    if (strcmp(command, \"REBOOT\") == 0) { reply(id, \"OK\"); uart_wait_tx_done(TEST_UART, pdMS_TO_TICKS(100)); esp_restart(); }");
        daima.AppendLine("""
                reply(id, "ERR UNSUPPORTED");
            }
            static void test_worker(void *arg)
            {
                (void)arg;
                char line[180]; size_t used = 0; bool overflow = false;
                for (;;) {
                    uint8_t value;
                    if (uart_read_bytes(TEST_UART, &value, 1, pdMS_TO_TICKS(20)) != 1) continue;
                    if (value == '\n') { if (!overflow) { line[used] = 0; handle_line(line); } used = 0; overflow = false; }
                    else if (value != '\r' && !overflow) {
                        if (used < sizeof(line) - 1) line[used++] = (char)value;
                        else overflow = true;
                    }
                }
            }
            esp_err_t esp32mx_target_test_start(void)
            {
                return xTaskCreate(test_worker, "mx_test", 4096, NULL, 4, NULL) == pdPASS ? ESP_OK : ESP_ERR_NO_MEM;
            }
            """);
        return daima.ToString();
    }
}

public sealed record PulseCaptureReport(string Sha256,int Periods,double AverageHz,double MinimumPeriodUs,double MaximumPeriodUs,double JitterUs,double? DutyPercent,bool Passed);
public sealed record FaultRecoveryReport(string Sha256,string Fault,int Trials,int Failed,double MaximumRecoveryMs,bool Passed);

public static class ReliabilityAnalysis
{
    public static PulseCaptureReport AnalyzePulseCsv(string path,double expectedHz,double tolerancePercent,double maximumJitterUs)
    {
        if(!double.IsFinite(expectedHz)||!double.IsFinite(tolerancePercent)||!double.IsFinite(maximumJitterUs)||expectedHz<=0||tolerancePercent<0||maximumJitterUs<0)throw new ArgumentException("频率和容差无效。");
        var duohangWenben=File.ReadAllLines(path);
        if(duohangWenben.Length<4||!duohangWenben[0].Trim().Equals("TimestampUs,Level",StringComparison.OrdinalIgnoreCase))throw new InvalidDataException("输入 CSV 列应为 TimestampUs,Level。");
        var edges=new List<(double Time,int Level)>();
        for(int i=1;i<duohangWenben.Length;i++)
        {
            if(string.IsNullOrWhiteSpace(duohangWenben[i]))continue;
            string[] f=duohangWenben[i].Split(',',StringSplitOptions.TrimEntries);
            if(f.Length!=2||!double.TryParse(f[0],NumberStyles.Float,CultureInfo.InvariantCulture,out double t)||!double.IsFinite(t)
                ||!int.TryParse(f[1],NumberStyles.Integer,CultureInfo.InvariantCulture,out int level)||level is not (0 or 1))
                throw new InvalidDataException($"边沿 CSV 第 {i+1} 行无效：需要时间戳（微秒）和 0 或 1 的电平。");
            edges.Add((t,level));
        }
        if(edges.Zip(edges.Skip(1),(a,b)=>b.Time<=a.Time||a.Level==b.Level).Any(x=>x))
            throw new InvalidDataException("采样时间必须递增，电平边沿必须交替。");
        var rising=edges.Where(e=>e.Level==1).Select(e=>e.Time).ToArray();
        var periods=rising.Zip(rising.Skip(1),(a,b)=>b-a).ToArray();
        if(periods.Length<2)throw new InvalidDataException("至少需要两个完整周期。");
        double average=periods.Average(),hezi=1e6/average,jitter=periods.Max()-periods.Min();
        var high=new List<double>();for(int i=0;i<edges.Count-1;i++)if(edges[i].Level==1&&edges[i].Time>=rising[0]&&edges[i+1].Time<=rising[^1])high.Add(edges[i+1].Time-edges[i].Time);
        string haxi=Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path))).ToLowerInvariant();
        bool pass=Math.Abs(hezi-expectedHz)/expectedHz*100<=tolerancePercent&&jitter<=maximumJitterUs;
        return new(haxi,periods.Length,hezi,periods.Min(),periods.Max(),jitter,high.Count==periods.Length?100*high.Sum()/periods.Sum():null,pass);
    }

    public static IReadOnlyList<FaultRecoveryReport> AnalyzeFaultCsv(string path,double maxRecoveryMs)
    {
        if(!double.IsFinite(maxRecoveryMs)||maxRecoveryMs<=0)throw new ArgumentException("恢复时间预算必须大于零。");
        var duohangWenben=File.ReadAllLines(path);
        if(duohangWenben.Length<2||!duohangWenben[0].Trim().Equals("Fault,InjectedUs,RecoveredUs,Success",StringComparison.OrdinalIgnoreCase))throw new InvalidDataException("输入 CSV 列应为 Fault,InjectedUs,RecoveredUs,Success。");
        var events=new List<(string Fault,double Start,double End,bool Success)>();
        for(int xunhuanSuoyin=1;xunhuanSuoyin<duohangWenben.Length;xunhuanSuoyin++)
        {
            if(string.IsNullOrWhiteSpace(duohangWenben[xunhuanSuoyin]))continue;
            string[] f=duohangWenben[xunhuanSuoyin].Split(',',StringSplitOptions.TrimEntries);
            if(f.Length!=4||f[0].Length==0||!double.TryParse(f[1],NumberStyles.Float,CultureInfo.InvariantCulture,out double start)||!double.IsFinite(start)
                ||!double.TryParse(f[2],NumberStyles.Float,CultureInfo.InvariantCulture,out double end)||!double.IsFinite(end)||end<start||!bool.TryParse(f[3],out bool success))
                throw new InvalidDataException($"故障 CSV 第 {xunhuanSuoyin+1} 行无效：需要故障名、注入和恢复时间（微秒）以及 true/false。");
            events.Add((f[0],start,end,success));
        }
        if(events.Count==0)throw new InvalidDataException("故障 CSV 没有采样记录。");
        string haxi=Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path))).ToLowerInvariant();
        return events.GroupBy(e=>e.Fault).Select(g=>new FaultRecoveryReport(haxi,g.Key,g.Count(),g.Count(e=>!e.Success),g.Max(e=>(e.End-e.Start)/1000),g.All(e=>e.Success&&(e.End-e.Start)/1000<=maxRecoveryMs))).ToArray();
    }
}
