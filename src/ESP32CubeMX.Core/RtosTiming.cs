using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace ESP32CubeMX.Core;

public sealed record TaskTimingResult(string Name,int Core,long PeriodUs,long DeadlineUs,long ExecutionUs,long? ResponseUs,double Utilization,string State,string Detail);
public sealed record TraceMeasurement(string Task,long Count,long MaxExecutionUs,long MaxResponseUs,long MaxJitterUs,long DeadlineMisses,long StackWatermark);
public sealed record TraceFileResult(string Sha256,IReadOnlyList<TraceMeasurement> Tasks);

public static class RtosTiming
{
    public static IEnumerable<Diagnostic> Validate(ProjectConfig project)
    {
        int tickHz=project.Kconfig.TryGetValue("CONFIG_FREERTOS_HZ",out string? hezi)&&int.TryParse(hezi,out int n)&&n>0?n:100;
        foreach(var renwu in project.Tasks)
        {
            if(renwu.PeriodMs<0||renwu.DeadlineMs<0||renwu.WorstExecutionUs<0||renwu.BlockingUs<0||renwu.ReleaseJitterUs<0||renwu.PeriodMs>3600000||renwu.DeadlineMs>3600000)
                yield return new("错误",$"任务 {renwu.Name} 的时序参数超出范围。","RTOS 时序");
            if(renwu.PeriodMs==0&&(renwu.DeadlineMs>0||renwu.WorstExecutionUs>0))yield return new("错误",$"任务 {renwu.Name} 配置时序时需要执行周期。","RTOS 时序");
            if(renwu.PeriodMs>0&&(long)renwu.PeriodMs*tickHz%1000!=0)
                yield return new("警告",$"任务 {renwu.Name} 周期与 {tickHz} Hz RTOS tick 不整除，实际定时向上取整，请检查截止时间及 SDK tick 配置。","RTOS 时序");
        }
        if(project.Verification.InterruptBudgetUs<0)yield return new("错误","中断干扰预算不能为负数。","RTOS 时序");
    }

    public static IReadOnlyList<TaskTimingResult> Analyze(ProjectConfig project)
    {
        var renwuJi=project.Tasks.Where(t=>t.PeriodMs>0).ToArray();
        int cores=ChipCatalog.Get(project.Target).CoreCount;
        var jieguoJi=new List<TaskTimingResult>();
        foreach(var renwu in renwuJi)
        {
            long zhouqi=(long)renwu.PeriodMs*1000,jiezhiShike=(long)(renwu.DeadlineMs>0?renwu.DeadlineMs:renwu.PeriodMs)*1000;
            long execution=renwu.WorstExecutionUs;
            int core=cores==1?0:renwu.Core;
            double utilization=(double)execution/zhouqi;
            var conflicts=renwuJi.Where(t=>!ReferenceEquals(t,renwu)&&(cores==1||t.Core<0||t.Core==core)&&t.Priority>=renwu.Priority).ToArray();
            bool unmodeled=project.Tasks.Any(t=>!ReferenceEquals(t,renwu)&&t.PeriodMs<=0&&t.Priority>=renwu.Priority&&(cores==1||t.Core<0||t.Core==core));
            bool unknown=execution<=0||core<0||jiezhiShike>zhouqi||unmodeled||conflicts.Any(t=>t.WorstExecutionUs<=0||cores>1&&t.Core<0);
            if(unknown)
            {
                jieguoJi.Add(new(renwu.Name,core,zhouqi,jiezhiShike,execution,null,utilization,"待测","需确认 WCET、固定核亲和性、同核干扰任务及不大于周期的截止时间。"));continue;
            }
            long jixian=execution+renwu.BlockingUs+project.Verification.InterruptBudgetUs;
            long xiangying=jixian;
            bool stable=false;
            for(int xunhuanSuoyin=0;xunhuanSuoyin<100;xunhuanSuoyin++)
            {
                long xiayiXiang=jixian;
                foreach(var qitaXiang in conflicts)
                {
                    long interval=(long)qitaXiang.PeriodMs*1000;
                    long occurrences=(xiangying+qitaXiang.ReleaseJitterUs+interval-1)/interval;
                    if(occurrences>1000000){xiayiXiang=jiezhiShike+1;break;}
                    xiayiXiang+=occurrences*qitaXiang.WorstExecutionUs;
                    if(xiayiXiang>jiezhiShike+zhouqi){break;}
                }
                if(xiayiXiang==xiangying){stable=true;break;}
                xiangying=xiayiXiang;
                if(xiangying>jiezhiShike)break;
            }
            bool feasible=stable&&xiangying<=jiezhiShike;
            jieguoJi.Add(new(renwu.Name,core,zhouqi,jiezhiShike,execution,xiangying,utilization,feasible?"估算可调度":"可能超期",
                "固定优先级、周期性任务模型，同优先级按最坏干扰估计；阻塞和中断预算由用户提供。"));
        }
        return jieguoJi;
    }

    public static TraceFileResult ReadTrace(string path)
    {
        var hangJi=new List<TraceMeasurement>();
        using var shujuliu=File.OpenRead(path);
        string haxi=Convert.ToHexString(SHA256.HashData(shujuliu)).ToLowerInvariant();
        shujuliu.Position=0;
        using var duquqi=new StreamReader(shujuliu);
        string? toubu=duquqi.ReadLine();
        if(toubu?.Trim()!="Task,Count,MaxExecutionUs,MaxResponseUs,MaxJitterUs,DeadlineMisses,StackWatermark")
            throw new InvalidDataException("时序 CSV 列应为 Task,Count,MaxExecutionUs,MaxResponseUs,MaxJitterUs,DeadlineMisses,StackWatermark。");
        int hangShuzi=1;
        while(duquqi.ReadLine() is string hangWenben)
        {
            hangShuzi++;
            if(string.IsNullOrWhiteSpace(hangWenben))continue;
            string[] ziduanJi=hangWenben.Split(',',StringSplitOptions.TrimEntries);
            long[] counts=new long[5];
            bool youxiao=ziduanJi.Length==7&&ziduanJi[0].Length>0;
            for(int xunhuanSuoyin=0;youxiao&&xunhuanSuoyin<counts.Length;xunhuanSuoyin++)
                youxiao=long.TryParse(ziduanJi[xunhuanSuoyin+1],NumberStyles.Integer,CultureInfo.InvariantCulture,out counts[xunhuanSuoyin])&&counts[xunhuanSuoyin]>=0;
            if(!youxiao||!uint.TryParse(ziduanJi[6],NumberStyles.Integer,CultureInfo.InvariantCulture,out uint watermark))
                throw new InvalidDataException($"时序 CSV 第 {hangShuzi} 行无效：需要任务名、五个非负计数和一个 32 位无符号栈水位。");
            hangJi.Add(new(ziduanJi[0],counts[0],counts[1],counts[2],counts[3],counts[4],watermark));
        }
        if(hangJi.Count==0)throw new InvalidDataException("时序 CSV 没有采样记录。");
        return new(haxi,hangJi);
    }

    public static (string Header,string Source) Render(ProjectConfig project)
    {
        var periodic=project.Tasks.Where(t=>t.PeriodMs>0).ToArray();
        string header="""
            #pragma once
            #include <stdint.h>
            #include <stddef.h>
            #include <stdbool.h>
            typedef struct {
                uint64_t count;
                int64_t max_execution_us;
                int64_t max_response_us;
                int64_t max_jitter_us;
                uint64_t deadline_misses;
                uint32_t stack_watermark;
            } mx_task_timing_t;
            void esp32mx_timing_record(size_t index, int64_t release, int64_t start, int64_t finish, uint32_t stack_watermark);
            bool esp32mx_timing_get(size_t index, mx_task_timing_t *out);
            const char *esp32mx_timing_name(size_t index);
            size_t esp32mx_timing_count(void);
            """+"\n";
        var code=new StringBuilder("#include \"esp32mx_timing.h\"\n#include \"freertos/FreeRTOS.h\"\n#include \"freertos/task.h\"\n\n");
        code.AppendLine($"static mx_task_timing_t metrics[{Math.Max(1,periodic.Length)}];");
        code.AppendLine("static portMUX_TYPE metrics_lock = portMUX_INITIALIZER_UNLOCKED;");
        code.AppendLine("static const char *names[] = { "+string.Join(", ",periodic.Length>0?periodic.Select(t=>"\""+t.Name+"\""):["\"\""])+" };");
        code.AppendLine("static const int64_t deadlines[] = { "+string.Join(", ",periodic.Length>0?periodic.Select(t=>((long)(t.DeadlineMs>0?t.DeadlineMs:t.PeriodMs)*1000).ToString()):["0"])+" };");
        code.AppendLine($"size_t esp32mx_timing_count(void) {{ return {periodic.Length}; }}");
        code.AppendLine("""
            const char *esp32mx_timing_name(size_t index) { return index < esp32mx_timing_count() ? names[index] : NULL; }
            bool esp32mx_timing_get(size_t index, mx_task_timing_t *out)
            {
                if (index >= esp32mx_timing_count() || out == NULL) return false;
                taskENTER_CRITICAL(&metrics_lock); *out = metrics[index]; taskEXIT_CRITICAL(&metrics_lock);
                return true;
            }
            void esp32mx_timing_record(size_t index, int64_t release, int64_t start, int64_t finish, uint32_t stack_watermark)
            {
                if (index >= esp32mx_timing_count()) return;
                int64_t execution = finish - start, response = finish - release, jitter = start - release;
                if (jitter < 0) jitter = -jitter;
                taskENTER_CRITICAL(&metrics_lock);
                mx_task_timing_t *m = &metrics[index];
                m->count++;
                if (execution > m->max_execution_us) m->max_execution_us = execution;
                if (response > m->max_response_us) m->max_response_us = response;
                if (jitter > m->max_jitter_us) m->max_jitter_us = jitter;
                if (response > deadlines[index]) m->deadline_misses++;
                if (m->count == 1 || stack_watermark < m->stack_watermark) m->stack_watermark = stack_watermark;
                taskEXIT_CRITICAL(&metrics_lock);
            }
            """);
        return (header,code.ToString());
    }

    public static string RenderTask(TaskConfig task,int index)=>$$"""
        __attribute__((weak)) void mx_task_{{task.Name}}_step(void *arg) { (void)arg; }
        void mx_task_{{task.Name}}(void *arg)
        {
            TickType_t last = xTaskGetTickCount();
            const TickType_t period = (TickType_t)((UINT64_C({{task.PeriodMs}}) * configTICK_RATE_HZ + 999) / 1000);
            /* Match the tick-rounded vTaskDelayUntil schedule; carry fractional microseconds at rates such as 333 Hz. */
            const uint64_t period_numerator = (uint64_t)period * UINT64_C(1000000);
            const int64_t period_us = (int64_t)(period_numerator / configTICK_RATE_HZ);
            const uint32_t period_fraction = (uint32_t)(period_numerator % configTICK_RATE_HZ);
            uint32_t fraction = 0;
            int64_t release = esp_timer_get_time();
            for (;;) {
                int64_t start = esp_timer_get_time();
                mx_task_{{task.Name}}_step(arg);
                esp32mx_timing_record({{index}}, release, start, esp_timer_get_time(), uxTaskGetStackHighWaterMark(NULL));
                release += period_us;
                fraction += period_fraction;
                if (fraction >= configTICK_RATE_HZ) { ++release; fraction -= configTICK_RATE_HZ; }
                vTaskDelayUntil(&last, period);
            }
        }
        """;
}
