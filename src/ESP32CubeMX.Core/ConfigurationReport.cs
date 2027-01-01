using System.Text;

namespace ESP32CubeMX.Core;

public static class ConfigurationReport
{
    public static string Render(ProjectConfig project)
    {
        var xinpian=ChipCatalog.Get(project.Target);
        var fengzhuang=PackageCatalog.ForProject(project);
        var soc=HardwareDatabase.Get(project.Target);
        var wenben=new StringBuilder($"# {project.Name}\n\n- 芯片：{xinpian.Name}\n- 封装：{fengzhuang.Name}\n- CPU：{project.CpuFrequencyMHz} MHz\n- Flash：{project.FlashSizeMb} MB\n- 硬件数据库来源：ESP-IDF {soc.Source}\n- 开发框架：{ProjectFrameworks.DisplayName(project.Framework)}\n\n");
        wenben.AppendLine("## 引脚分配\n\n| 焊盘 | 引脚 | 信号 | 标签 | 路由 |\n|---|---|---|---|---|");
        static string Cell(string s)=>s.Replace("|","\\|").Replace("\r"," ").Replace("\n"," ");
        foreach(var yinjiao in fengzhuang.Pins)
        {
            var assignment=project.Pins.FirstOrDefault(a=>a.Pin==yinjiao.Gpio);
            wenben.AppendLine($"| {yinjiao.Number} | {Cell(yinjiao.Name)} | {Cell(assignment?.Function??"—")} | {Cell(assignment?.Label??"")} | {Cell(assignment is null?"—":PinRouting.Describe(project,assignment.Pin,assignment.Function).Label)} |");
        }
        wenben.AppendLine("\n## 外设参数\n\n| 外设 | 工作模式 | 参数 |\n|---|---|---|");
        foreach(var p in ConfigValidator.EffectivePeripherals(project))
            wenben.AppendLine($"| {p.Instance} | {PeripheralCatalog.Definitions.GetValueOrDefault(p.Kind)?.Mode??p.Kind} | {Cell(string.Join(", ",p.Parameters.Select(k=>$"{k.Key}={k.Value}")))}{(p.ClockSource.Length>0?" Clock="+p.ClockSource:"")} |");
        wenben.AppendLine("\n## DMA 与中断需求\n\n| 外设 | DMA | 中断 | 缓冲 |\n|---|---|---|---|");
        foreach(var tiaomu in ResourceAllocation.Describe(project))wenben.AppendLine($"| {tiaomu.Instance} | {tiaomu.Dma} | {tiaomu.Interrupt} | {tiaomu.Detail} |");
        wenben.AppendLine("\n## 板级驱动、手册与业务动作\n");
        foreach(var qijian in project.BoardDevices)wenben.AppendLine($"- {qijian.Name} · {qijian.Kind} · {qijian.Model} · {qijian.BusInstance} · {Cell(string.Join(", ",qijian.Pins.Select(p=>p.Key+"="+p.Value)))} · {Cell(qijian.Evidence)}");
        foreach(var caozuo in project.ApplicationActions)wenben.AppendLine($"- {caozuo.Name} · {caozuo.Kind} · {caozuo.Device} · {caozuo.PeriodMs} ms");
        if(project.Firmware is { } firmware)
        {
            wenben.AppendLine("\n### AI 业务程序\n");
            foreach(var job in firmware.Jobs)wenben.AppendLine($"- {job.Name} · 周期 {job.PeriodMs} ms · 截止 {job.DeadlineMs} ms · 优先级 {job.Priority} · 执行预算 {job.ExecutionUs} μs");
            foreach(var register in firmware.Registers)wenben.AppendLine($"- {register.Device}.{register.Name} · 0x{register.Address:X2} · {register.Width} B · {register.Access} · {Cell(register.Evidence)}");
            foreach(var scenario in firmware.Scenarios)wenben.AppendLine($"- 仿真 {scenario.Name} · {scenario.DurationMs} ms · {scenario.Assertions.Count} 项断言");
        }
        foreach(var wendang in project.Datasheets)
        {
            wenben.AppendLine($"- {Cell(wendang.Part)} · {Cell(wendang.DocumentName)} · SHA-256 {wendang.Sha256}");
            foreach(var fact in wendang.Facts.Where(f=>f.Verified))wenben.AppendLine($"  - {Cell(fact.Name)} = {Cell(fact.Value)}（第 {fact.Page} 页）");
        }
        wenben.AppendLine("\n## RTOS 时序估算\n");
        foreach(var renwu in RtosTiming.Analyze(project))wenben.AppendLine($"- {renwu.Name} · {renwu.State} · 响应 {renwu.ResponseUs?.ToString()??"待测"} μs · 截止 {renwu.DeadlineUs} μs");
        wenben.AppendLine("\n## 配置检查\n");
        foreach(var d in ConfigValidator.Validate(project))wenben.AppendLine($"- {d.Severity} · {d.Category}：{d.Message} {d.Suggestion}");
        wenben.AppendLine("\n## 数据来源\n");
        foreach(var laiyuan in DatabaseProvenance.Describe(project))wenben.AppendLine($"- [{laiyuan.Name}]({laiyuan.Url}) · {laiyuan.Revision}{(laiyuan.Sha256.Length>0?" · SHA-256 `"+laiyuan.Sha256+"`":"")}");
        return wenben.ToString();
    }
}
