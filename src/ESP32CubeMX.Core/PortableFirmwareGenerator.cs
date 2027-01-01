using System.Globalization;
using System.Text;

namespace ESP32CubeMX.Core;

public static class PortableFirmwareGenerator
{
    private static string Integer(int n)=>n==int.MinValue?"INT32_MIN":n.ToString(CultureInfo.InvariantCulture);
    private static string Macro(string name)=>name;

    public static Dictionary<string,string> RenderPortable(ProjectConfig project)
    {
        var chengxu=project.Firmware??throw new InvalidOperationException("没有业务程序。");
        var shuchu=new Dictionary<string,string>();
        var toubu=new StringBuilder("""
            #pragma once
            #include <stdint.h>
            #include <stdbool.h>
            #include <stddef.h>
            /* Status / 状态: 0=OK, -1=I/O failure, -2=timeout, -3=invalid/busy. */
            typedef struct {
                int device;
                uint8_t address, width, read_mask, write_mask;
                bool big_endian, readable, writable;
            } mx_logic_register_t;
            const mx_logic_register_t *mx_logic_register(int index, int device, bool write);
            int mx_port_read(int device, int reg, int32_t *value);
            int mx_port_write(int device, int reg, int32_t value);
            void mx_logic_reset(void);
            void mx_logic_poll(uint32_t now_ms);
            bool mx_logic_variable(const char *name, int32_t *value);
            """+"\n");
        for(int i=0;i<project.BoardDevices.Count;i++)toubu.AppendLine($"#define MX_DEVICE_{Macro(project.BoardDevices[i].Name)} {i}");
        for(int i=0;i<chengxu.Registers.Count;i++)toubu.AppendLine($"#define MX_REG_{Macro(chengxu.Registers[i].Name)} {i}");
        if(chengxu.ExtensionCode.Length>0)toubu.AppendLine("void mx_logic_extension(uint32_t now_ms);");
        shuchu["mx_logic_port.h"]=toubu.ToString();
        var daima=new StringBuilder("#include \"mx_logic_port.h\"\n#include <limits.h>\n#include <string.h>\n\n");
        if(chengxu.Registers.Count>0)
        {
            daima.AppendLine("static const mx_logic_register_t registers[] = {");
            foreach(var reg in chengxu.Registers)daima.AppendLine($"    {{ MX_DEVICE_{reg.Device}, {reg.Address}, {reg.Width}, {reg.SpiReadMask}, {reg.SpiWriteMask}, {(reg.BigEndian?"true":"false")}, {(reg.Access!="WO"?"true":"false")}, {(reg.Access!="RO"?"true":"false")} }},");
            daima.AppendLine("};\nconst mx_logic_register_t *mx_logic_register(int index, int device, bool write)\n{\n    if (index < 0 || (size_t)index >= sizeof(registers)/sizeof(registers[0])) return NULL;\n    const mx_logic_register_t *r = &registers[index];\n    return r->device == device && (write ? r->writable : r->readable) ? r : NULL;\n}");
        }
        else daima.AppendLine("const mx_logic_register_t *mx_logic_register(int index, int device, bool write)\n{ (void)index; (void)device; (void)write; return NULL; }");
        foreach(var variable in chengxu.Variables)daima.AppendLine($"static int32_t v_{variable.Key} = {Integer(variable.Value)};");
        daima.AppendLine("bool mx_logic_variable(const char *name, int32_t *value)\n{\n    if (name == NULL || value == NULL) return false;");
        foreach(var variable in chengxu.Variables)daima.AppendLine($"    if (strcmp(name, \"{variable.Key}\") == 0) {{ *value = v_{variable.Key}; return true; }}");
        daima.AppendLine("    return false;\n}");
        if(chengxu.Jobs.SelectMany(j=>FirmwareProgramRules.Walk(j.Steps)).Any(s=>s.Op=="Calc"))
            daima.AppendLine("""
                static int32_t clamp64(int64_t n) { return n < INT32_MIN ? INT32_MIN : n > INT32_MAX ? INT32_MAX : (int32_t)n; }
                static int32_t calculate(int op, int32_t a, int32_t b)
                {
                    switch (op) {
                    case 0: return clamp64((int64_t)a + b);
                    case 1: return clamp64((int64_t)a - b);
                    case 2: return clamp64((int64_t)a * b);
                    case 3: return b == 0 ? 0 : clamp64((int64_t)a / b);
                    case 4: return b == 0 ? 0 : (int32_t)((int64_t)a % b);
                    case 5: return a < b ? a : b;
                    case 6: return a > b ? a : b;
                    case 7: return a & b;
                    case 8: return a | b;
                    case 9: return a ^ b;
                    case 10: return (int32_t)((uint32_t)a << ((uint32_t)b & 31u));
                    case 11: return (int32_t)((uint32_t)a >> ((uint32_t)b & 31u));
                    default: return 0;
                    }
                }
                """);
        string Operand(string value)=>FirmwareProgramRules.Literal(value,out int shuzi)?Integer(shuzi):"v_"+value;
        int serial=0;
        void Steps(IEnumerable<FirmwareStep> steps,int depth)
        {
            string indent=new(' ',depth*4);
            foreach(var buzhou in steps)
            {
                string a=Operand(buzhou.A),b=Operand(buzhou.B),variable="v_"+buzhou.Variable;
                string reg=buzhou.Register.Length==0?"-1":"MX_REG_"+buzhou.Register;
                string qijian="MX_DEVICE_"+buzhou.Device;
                string jieguo=buzhou.Status.Length>0?"v_"+buzhou.Status:"";
                switch(buzhou.Op)
                {
                    case "Set":daima.AppendLine($"{indent}{variable} = {a};");break;
                    case "Calc":daima.AppendLine($"{indent}{variable} = calculate({Array.IndexOf(FirmwareProgramRules.Operators,buzhou.Operator)}, {a}, {b});");break;
                    case "Read":
                        int biaoshi=serial++;
                        daima.AppendLine($"{indent}{{ int32_t value_{biaoshi} = 0; int status_{biaoshi} = mx_port_read({qijian}, {reg}, &value_{biaoshi});");
                        daima.AppendLine($"{indent}    if (status_{biaoshi} == 0) {variable} = value_{biaoshi};");
                        if(jieguo.Length>0)daima.AppendLine($"{indent}    {jieguo} = status_{biaoshi};");
                        daima.AppendLine(indent+"}");break;
                    case "Write":
                        daima.AppendLine($"{indent}{(jieguo.Length>0?jieguo+" = ":"(void)")}mx_port_write({qijian}, {reg}, {a});");break;
                    case "If":
                        string comparison=buzhou.Operator switch{"Eq"=>"==","Ne"=>"!=","Lt"=>"<","Le"=>"<=","Gt"=>">",_=>">="};
                        daima.AppendLine($"{indent}if ({a} {comparison} {b}) {{");Steps(buzhou.Then,depth+1);
                        if(buzhou.Else.Count>0){daima.AppendLine(indent+"} else {");Steps(buzhou.Else,depth+1);}
                        daima.AppendLine(indent+"}");break;
                    case "Repeat":
                        int loop=serial++;
                        daima.AppendLine($"{indent}for (unsigned i_{loop} = 0; i_{loop} < {buzhou.Count}u; ++i_{loop}) {{");
                        Steps(buzhou.Then,depth+1);daima.AppendLine(indent+"}");break;
                }
            }
        }
        foreach(var job in chengxu.Jobs)
        {
            daima.AppendLine($"static uint32_t due_{job.Name};\nstatic bool ready_{job.Name};\nstatic void job_{job.Name}(void)\n{{");
            Steps(job.Steps,1);daima.AppendLine("}");
        }
        daima.AppendLine("void mx_logic_reset(void)\n{");
        foreach(var variable in chengxu.Variables)daima.AppendLine($"    v_{variable.Key} = {Integer(variable.Value)};");
        foreach(var job in chengxu.Jobs)daima.AppendLine($"    due_{job.Name} = 0; ready_{job.Name} = false;");
        daima.AppendLine("}\nvoid mx_logic_poll(uint32_t now_ms)\n{\n    (void)now_ms;");
        foreach(var job in chengxu.Jobs.OrderByDescending(j=>j.Priority).ThenBy(j=>j.Name,StringComparer.Ordinal))
        {
            string mingcheng=job.Name;
            daima.AppendLine($"    if (!ready_{mingcheng}) {{ due_{mingcheng} = now_ms; ready_{mingcheng} = true; }}");
            daima.AppendLine($"    if ((int32_t)(now_ms - due_{mingcheng}) >= 0) {{ job_{mingcheng}(); due_{mingcheng} += {job.PeriodMs}u; if ((int32_t)(now_ms - due_{mingcheng}) >= 0) due_{mingcheng} = now_ms + {job.PeriodMs}u; }}");
        }
        if(chengxu.ExtensionCode.Length>0)daima.AppendLine("    mx_logic_extension(now_ms);");
        daima.AppendLine("}\n");
        shuchu["mx_logic.c"]=daima.ToString();
        if(chengxu.ExtensionCode.Length>0)shuchu["mx_logic_extension.c"]="#include \"mx_logic_port.h\"\n"+chengxu.ExtensionCode.TrimEnd()+"\n";
        return shuchu;
    }

    private const string Conversion="""
        static int32_t decode_register(const uint8_t *data, const mx_logic_register_t *r)
        {
            uint32_t value = 0;
            for (unsigned i = 0; i < r->width; ++i)
                value = (value << 8) | data[r->big_endian ? i : r->width - 1u - i];
            return (int32_t)value;
        }
        static void encode_register(uint8_t *data, const mx_logic_register_t *r, int32_t value)
        {
            uint32_t u = (uint32_t)value;
            for (unsigned i = 0; i < r->width; ++i) {
                data[r->big_endian ? r->width - 1u - i : i] = (uint8_t)u; u >>= 8;
            }
        }
        """;

    public static string RenderEspPort(ProjectConfig project)
    {
        var daima=new StringBuilder("#include \"mx_logic_port.h\"\n#include \"esp32mx.h\"\n#include \"esp32mx_board.h\"\n#include \"esp_err.h\"\n#include \"esp_timer.h\"\n#include \"freertos/FreeRTOS.h\"\n#include \"freertos/task.h\"\n");
        bool jicunqiZongxian=project.BoardDevices.Any(d=>d.Kind is "I2CRegister" or "SPI");
        if(jicunqiZongxian)daima.AppendLine(Conversion);
        string Handle(BoardDeviceConfig d)=>"mx_"+d.BusInstance.ToLowerInvariant()+(d.BusDevice.Length>0?"_dev_"+d.BusDevice:d.Kind=="I2CRegister"?"_device":"");
        daima.AppendLine("int mx_port_read(int device, int reg, int32_t *value)\n{\n    if (value == NULL) return -3;\n    const mx_logic_register_t *r = mx_logic_register(reg, device, false);\n    if (reg >= 0 && r == NULL) return -3;\n    switch (device) {");
        foreach(var d in project.BoardDevices)
        {
            string name="board_"+d.Name;
            string body=d.Kind switch
            {
                "Button"=>$"if (reg >= 0) return -3; *value = {name}_pressed(); return 0;",
                "Analog"=>$"if (reg >= 0) return -3; int raw; if ({name}_read(&raw) != ESP_OK) return -1; *value = raw; return 0;",
                "Mux4051" when d.Pins.ContainsKey("Common")=>$"if (reg >= 0) return -3; int raw; if ({name}_read(&raw) != ESP_OK) return -1; *value = raw; return 0;",
                "UART"=>$"if (reg >= 0) return -3; uint8_t data; if ({name}_read(&data, 1, 0) != 1) return -2; *value = data; return 0;",
                "I2CRegister"=>$"if (!r) return -3; uint8_t data[4]; esp_err_t e = i2c_master_transmit_receive({Handle(d)}, &r->address, 1, data, r->width, 20); if (e != ESP_OK) return e == ESP_ERR_TIMEOUT ? -2 : -1; *value = decode_register(data, r); return 0;",
                "SPI"=>$"uint8_t tx[5]={{0}}, rx[5]={{0}}; if (r) tx[0] = r->address | r->read_mask; if ({name}_transfer(tx, rx, r ? r->width + 1u : 1) != ESP_OK) return -1; *value = r ? decode_register(rx + 1, r) : rx[0]; return 0;",
                _=>"return -3;"
            };
            daima.AppendLine($"    case MX_DEVICE_{d.Name}: {{ {body} }}");
        }
        daima.AppendLine("    default: return -3;\n    }\n}\nint mx_port_write(int device, int reg, int32_t value)\n{\n    (void)value;\n    const mx_logic_register_t *r = mx_logic_register(reg, device, true);\n    if (reg >= 0 && r == NULL) return -3;\n    switch (device) {");
        foreach(var d in project.BoardDevices)
        {
            string name="board_"+d.Name;
            string body=d.Kind switch
            {
                "LED"=>$"return reg < 0 && {name}_set(value != 0) == ESP_OK ? 0 : -1;",
                "Mux4051"=>$"if (reg >= 0 || value < 0 || value > 7) return -3; return {name}_select((uint8_t)value) == ESP_OK ? 0 : -1;",
                "UART"=>$"if (reg >= 0 || value < 0 || value > 255) return -3; uint8_t data = (uint8_t)value; return {name}_write(&data, 1) == 1 ? 0 : -1;",
                "I2CRegister"=>$"if (!r) return -3; uint8_t data[5] = {{r->address}}; encode_register(data + 1, r, value); esp_err_t e = i2c_master_transmit({Handle(d)}, data, r->width + 1u, 20); return e == ESP_OK ? 0 : e == ESP_ERR_TIMEOUT ? -2 : -1;",
                "SPI"=>$"uint8_t data[5]={{0}}; if(r) {{ data[0] = r->address | r->write_mask; encode_register(data + 1, r, value); }} else {{ if (value < 0 || value > 255) return -3; data[0] = (uint8_t)value; }} return {name}_transfer(data, NULL, r ? r->width + 1u : 1) == ESP_OK ? 0 : -1;",
                _=>"return -3;"
            };
            daima.AppendLine($"    case MX_DEVICE_{d.Name}: {{ {body} }}");
        }
        daima.AppendLine("""
                default: return -3;
                }
            }
            static void mx_logic_worker(void *arg)
            {
                (void)arg;
                mx_logic_reset();
                for (;;) {
                    mx_logic_poll((uint32_t)(esp_timer_get_time()/1000));
                    vTaskDelay(1);
                }
            }
            esp_err_t esp32mx_logic_start(void)
            {
                return xTaskCreate(mx_logic_worker, "mx_logic", 4096, NULL, 5, NULL) == pdPASS ? ESP_OK : ESP_ERR_NO_MEM;
            }
            """);
        return daima.ToString();
    }
}
