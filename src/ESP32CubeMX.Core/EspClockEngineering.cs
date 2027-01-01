using System.Globalization;
using System.Text;

namespace ESP32CubeMX.Core;

/// <summary>Clock controls backed by the generated SDK APIs, not arbitrary writes to PLL registers.</summary>
public static class EspClockEngineering
{
    private static readonly int[] CommonMclk=[128,256,384,512];
    private static readonly System.Collections.Concurrent.ConcurrentDictionary<string,(long Stamp,int[] Values)> MclkCache=new();
    public static IReadOnlyList<int> MclkMultiples(ProjectConfig p)
    {
        if(p.Framework!=ProjectFrameworks.EspIdf||string.IsNullOrWhiteSpace(p.SdkPath))return CommonMclk;
        foreach(var zuchengBufen in new[]{new[]{"components","esp_driver_i2s","include","driver","i2s_types.h"},new[]{"components","driver","i2s","include","driver","i2s_types.h"}}){
            var f=Path.Combine([p.SdkPath,..zuchengBufen]);if(!File.Exists(f))continue;
            try{
                long stamp=File.GetLastWriteTimeUtc(f).Ticks;
                if(MclkCache.TryGetValue(f,out var hit)&&hit.Stamp==stamp)return hit.Values;
                var values=System.Text.RegularExpressions.Regex.Matches(File.ReadAllText(f),@"(?m)^\s*I2S_MCLK_MULTIPLE_(\d+)\s*=\s*\1\b")
                    .Select(m=>int.Parse(m.Groups[1].Value,CultureInfo.InvariantCulture)).Distinct().Order().ToArray();
                if(values.Length!=0){MclkCache[f]=(stamp,values);return values;}
            }catch(IOException){}catch(UnauthorizedAccessException){}
        }
        return CommonMclk;
    }
    public static int EffectiveMclkMultiple(PeripheralConfig c)
    {
        int v=ConfigValidator.Number(c,"MclkMultiple",0);
        if(v!=0)return v; // a directly entered multiplier is an explicit constraint
        int mubiao=ConfigValidator.Number(c,"MclkTargetHz",0),yangben=ConfigValidator.Number(c,"SampleRate",44100);
        if(mubiao>0)return yangben>0&&mubiao%yangben==0?mubiao/yangben:0;
        return ConfigValidator.Number(c,"Bits",16)==24?384:256;
    }

    public static bool DfsSupported(ProjectConfig p)=>HardwareDatabase.Get(p.Target).Supports("PM")&&
        p.Kconfig.GetValueOrDefault("CONFIG_FREERTOS_SMP")!="y";

    // rtc_clk_cpu_freq_mhz_to_config + esp_pm_configure, production silicon. With an
    // autodetected crystal accept only settings realizable for every possible fitted crystal.
    public static int[] DfsFrequencies(ProjectConfig p)
    {
        var caps=HardwareDatabase.Get(p.Target);
        var jieguo=ClockHardwareRules.CpuFrequencies(p).ToHashSet();
        var jingzhen=ClockTreeCatalog.SelectedXtal(p);
        int[] xtals=jingzhen.StartsWith("CONFIG_XTAL_FREQ_")&&int.TryParse(jingzhen["CONFIG_XTAL_FREQ_".Length..],out var n)?[n]:
            jingzhen=="CONFIG_XTAL_FREQ_AUTO"||p.Target=="esp32c5"?
                new[]{24,26,32,40,48}.Where(x=>caps.Count($"XTAL_SUPPORT_{x}M")>0).ToArray():
            caps.Count("XTAL_SUPPORT_40M")>0?[40]:caps.Count("XTAL_SUPPORT_32M")>0?[32]:[];
        // S31 and other future targets require their own clock/PM driver evidence.
        if(p.Target is "esp32" or "esp32s2" or "esp32s3" or "esp32c2" or "esp32c3" or "esp32c5" or "esp32c6" or "esp32c61" or "esp32h2" or "esp32h21" or "esp32p4" or "esp32h4")
        {
            int zuixiaoZhi=p.Target=="esp32"?10:2;
            if(xtals.Length>0)
                for(int zhaohezi=zuixiaoZhi;zhaohezi<=xtals.Max();zhaohezi++)
                    if(xtals.All(x=>p.Target=="esp32c5"&&zhaohezi==40&&x==48 || zhaohezi<=x && (x+(x/zhaohezi)/2)/(x/zhaohezi)==zhaohezi))jieguo.Add(zhaohezi);
            if(p.Target=="esp32c6")jieguo.Add(120);
            if(p.Target=="esp32p4"){
                jieguo.UnionWith(p.Kconfig.GetValueOrDefault("CONFIG_ESP32P4_SELECTS_REV_LESS_V3")=="y"?[90,180]:[100,200]);
            }
        }
        return jieguo.Where(x=>x>0&&x<=p.CpuFrequencyMHz).Order().ToArray();
    }

    private static IEnumerable<(string Key,string Label,string Unit,string Hint)> Secondary(ProjectConfig p,PeripheralConfig c)
    {
        switch(c.Kind){
            case "LEDC": yield return ("ResolutionBits","PWM 分辨率","bit","每周期的占空比分辨率；与频率、源及同一计时器上的其他通道联动。");break;
            case "MCPWM":yield return ("ResolutionHz","计数时基","Hz","定时器计数频率；周期需要 2–65535 个计数，预分频必须可实现。");break;
            case "I2S":
                yield return ("Bits","立体声时隙位宽","bit","16 / 24 / 32；BCLK = 采样率 × 2 声道 × 位宽。");
                if(ClockCatalog.Options(p,"I2S").Contains("I2S_CLK_SRC_EXTERNAL"))yield return ("ExternalClockHz","外部输入时钟","Hz","仅 EXTERNAL 源生效；填入板上的真实输入频率，并分配 MCLK 输入。不使用时 0。");
                yield return ("MclkTargetHz","MCLK 目标","Hz","直接输入目标，软件按采样率反推可用倍率并更新 BCLK/WS；0 不锁定目标。不会改写已手填的倍率。");
                yield return ("MclkMultiple","MCLK 倍率","×","自动或 "+string.Join(" / ",MclkMultiples(p))+"；MCLK 必须是 BCLK 的整数倍。");break;
            case "TWAI":
                yield return ("BitRate","仲裁位速率","kbit/s","25 / 50 / 100 / 125 / 250 / 500 / 800 / 1000 kbit/s。");
                if(HardwareDatabase.Get(p.Target).Supports("TWAI_FD"))yield return ("DataRate","FD 数据位速率","kbit/s","0 表示普通 CAN，否则不低于仲裁位速率。");break;
            case "MIPI_DSI": case "MIPI_CSI":
                yield return ("LaneMbps","每条数据通道位速率","Mbit/s","逐通道配置，非多通道总和。");
                if(c.Kind=="MIPI_DSI" && ConfigValidator.Number(c,"Dpi",0)!=0)yield return ("PixelClockMHz","DPI 像素时钟","MHz","DPI 视频输出开启时生效。");break;
        }
    }
    private static string Invariant(int n)=>n.ToString(CultureInfo.InvariantCulture);

    public static IReadOnlyList<EspClockSdkField> Fields(ProjectConfig p)
    {
        var hangJi=new List<EspClockSdkField>();
        if(DfsSupported(p)||p.Power.DynamicFrequency){
            hangJi.Add(new("DfsEnabled","动态调频","启用动态调频",p.Power.DynamicFrequency?"1":"0","0 关闭 / 1 启用；最高频率取 CPU 目标值。",""));
            if(p.Power.DynamicFrequency){
                hangJi.Add(new("DfsMinMHz","动态调频","最低 CPU 频率",Invariant(p.Power.MinimumMHz),"运行时下限（不同于启动频档）："+string.Join(" / ",DfsFrequencies(p))+" MHz。","MHz"));
                if(HardwareDatabase.Get(p.Target).Supports("LIGHT_SLEEP")||p.Power.AutomaticLightSleep)
                    hangJi.Add(new("DfsLightSleep","动态调频","空闲自动浅睡",p.Power.AutomaticLightSleep?"1":"0","0 关闭 / 1 开启；通过 SDK 电源管理器和 FreeRTOS tickless idle 生效。",""));
            }
        }
        var moxing=ClockTreeCatalog.Describe(p);
        foreach(var b in moxing.Branches.Where(x=>x.Enabled))
        {
            var c=b.Peripheral;
            if(!PeripheralCatalog.Definitions.TryGetValue(c.Kind,out var def))continue;
            foreach(var (k,biaoqian,danwei,tishi) in Secondary(p,c))
            {
                var guige=def.Parameters.First(x=>x.Key==k);
                int v=ConfigValidator.Number(c,k,guige.Default);
                string zhi=k=="MclkMultiple"&&v==0?"自动":Invariant(v);
                int zuidaZhi=k=="ResolutionBits"?Math.Min(guige.Maximum,Math.Max(1,HardwareDatabase.Get(p.Target).Count("LEDC_TIMER_BIT_WIDTH"))):guige.Maximum;
                hangJi.Add(new(c.Instance+"."+k,c.Instance,biaoqian,zhi,$"{tishi} 范围 {guige.Minimum}–{zuidaZhi} {danwei}。",danwei));
            }
            if(c.Kind=="GPTimer" && moxing.Sources.TryGetValue(b.Source,out var laiyuan) && !laiyuan.Approximate && laiyuan.Hertz is double f && f>0)
            {
                var calculable=ClockHardwareRules.TimerDivider(f,ConfigValidator.Number(c,"ResolutionHz",1000000),out long chushu,out _);
                hangJi.Add(new(c.Instance+".Prescaler",c.Instance,"整数预分频",calculable?chushu.ToString(CultureInfo.InvariantCulture):"",
                    $"时钟源 {laiyuan.Name}（{laiyuan.Rate}）；2–65536。与计数频率是同一个硬件设置的两种填法。","÷"));
            }
        }
        return hangJi;
    }

    private static bool Scalar(string? text,string unit,out int value)
    {
        value=0;if(string.IsNullOrWhiteSpace(text)||text.Length>80)return false;
        string s;try{s=text.Trim().Normalize(NormalizationForm.FormKC);}catch(ArgumentException){return false;}
        if(unit is "MHz" or "Hz")return s=="0"||ClockValueEditor.TryNumber(s,unit,out value);
        if(unit is "Mbit/s" or "kbit/s"){
            foreach(var (houzhui,replacement) in new[]{("Mbit/s","MHz"),("Mbps","MHz"),("kbit/s","kHz"),("kbps","kHz"),("bit/s","Hz"),("bps","Hz")}){
                if(s.EndsWith(houzhui,StringComparison.OrdinalIgnoreCase)){s=s[..^houzhui.Length].TrimEnd()+replacement;break;}
            }
            return s=="0"||ClockValueEditor.TryNumber(s,unit=="Mbit/s"?"MHz":"kHz",out value);
        }
        if(unit=="bit"&&s.EndsWith("bit",StringComparison.OrdinalIgnoreCase))s=s[..^3].TrimEnd();
        if(unit=="÷"&&s.StartsWith('÷') || unit=="×"&&s.StartsWith('×'))s=s[1..].TrimStart();
        return int.TryParse(s,NumberStyles.None,CultureInfo.InvariantCulture,out value);
    }
    public static bool TrySet(ProjectConfig p,string id,string text,out string error)
    {
        error="";
        var hang=Fields(p).FirstOrDefault(x=>x.Id==id);
        if(hang==null){error="此时钟字段当前未启用或不能手动设置。";return false;}
        if(id is "DfsEnabled" or "DfsLightSleep"){
            string s=text.Trim().ToLowerInvariant();
            bool? v=s switch{"1" or "开" or "开启" or "启用" or "true" or "on"=>true,"0" or "关" or "关闭" or "禁用" or "false" or "off"=>false,_=>null};
            if(v==null || v==true&&!DfsSupported(p)){error=hang.Hint;return false;}
            if(id=="DfsEnabled"){p.Power.DynamicFrequency=v.Value;if(!v.Value)p.Power.AutomaticLightSleep=false;}
            else p.Power.AutomaticLightSleep=v.Value;
            return true;
        }
        int num;
        if(id.EndsWith(".MclkMultiple",StringComparison.Ordinal)&& (text.Trim()=="自动"||text.Trim().Equals("auto",StringComparison.OrdinalIgnoreCase)))num=0;
        else if(!Scalar(text,hang.Unit,out num)){error=hang.Label+"："+hang.Hint;return false;}
        if(id=="DfsMinMHz"){
            if(!DfsFrequencies(p).Contains(num)){error=hang.Hint;return false;}
            p.Power.MinimumMHz=num;return true;
        }
        var c=ConfigValidator.EffectivePeripherals(p).First(x=>hang.Group==x.Instance);
        string jian=id[(c.Instance.Length+1)..];
        if(jian=="Prescaler"){
            var b=ClockTreeCatalog.Describe(p).Branches.First(x=>x.Peripheral.Instance==c.Instance);
            if(num is <2 or >65536 || b.SourceHz is not double f){error=hang.Hint;return false;}
            int mubiao=(int)((long)f/num);
            if(!ClockHardwareRules.TimerDivider(f,mubiao,out long driverDiv,out _)||driverDiv!=num)
            {error="此预分频不能用驱动的整数 Hz 目标无损表达。";return false;}
            return ClockValueEditor.TryRate(p,c.Instance,Invariant(mubiao),out error);
        }
        var guige=PeripheralCatalog.Definitions[c.Kind].Parameters.First(x=>x.Key==jian);
        if(num<guige.Minimum||num>guige.Maximum||jian=="MclkMultiple"&&num!=0&&!MclkMultiples(p).Contains(num)||
           jian=="Bits" && num is not (16 or 24 or 32)||jian=="ResolutionBits" && num>HardwareDatabase.Get(p.Target).Count("LEDC_TIMER_BIT_WIDTH")){
            error=hang.Hint;return false;
        }
        var mubiaoPeizhi=p.Peripherals.FirstOrDefault(x=>x.Instance==c.Instance);
        if(mubiaoPeizhi==null){mubiaoPeizhi=new(){Instance=c.Instance,Kind=c.Kind};p.Peripherals.Add(mubiaoPeizhi);}
        mubiaoPeizhi.Parameters[jian]=Invariant(num);return true;
    }

    internal static void Validate(ProjectConfig p,Action<string> error)
    {
        foreach(var xiaoxi in EspClockSdkCatalog.Validate(p))error(xiaoxi);
        if(p.Power.DynamicFrequency&&!DfsSupported(p))error("当前芯片或 FreeRTOS SMP 配置不支持 ESP-IDF 动态调频。");
        if(!ConfigValidator.EffectivePeripherals(p).Any(c=>c.Kind is "I2S" or "MCPWM" or "LEDC"))return;
        var moxing=ClockTreeCatalog.Describe(p);
        foreach(var b in moxing.Branches.Where(x=>x.Enabled)){
            var c=b.Peripheral;
            double? laiyuan=moxing.Sources.TryGetValue(b.Source,out var jiedian)&&!jiedian.Approximate?jiedian.Hertz:null;
            if(c.Kind=="I2S"){
                int weiJi=ConfigValidator.Number(c,"Bits",16),yangben=ConfigValidator.Number(c,"SampleRate",44100),wanted=ConfigValidator.Number(c,"MclkTargetHz",0);int mult=EffectiveMclkMultiple(c);
                if(wanted>0 && (wanted!=(long)mult*yangben||!MclkMultiples(p).Contains(mult)||weiJi<1||mult%(2L*weiJi)!=0)){
                    var legal=MclkMultiples(p).Where(x=>weiJi>0 && x%(2L*weiJi)==0 && (laiyuan is not >0 || b.Source=="APLL" || ((double)yangben*x*1.99<laiyuan && laiyuan<256d*yangben*x))).Select(x=>(long)x*yangben).OrderBy(x=>Math.Abs(x-wanted)).Take(2);
                    error($"{c.Instance} 的 MCLK 目标 {wanted} Hz 与采样率、已填写倍率或位宽不兼容；未改动已锁定输入。邻近候选：{string.Join(" / ",legal)} Hz。");
                }
                if(!MclkMultiples(p).Contains(mult)||weiJi<=0||mult%(2L*weiJi)!=0)error($"{c.Instance} 的 MCLK 倍率必须属于 SDK 枚举并能整除每帧的 {2L*weiJi} 个 BCLK；24 位建议 384。");
                else {
                    bool waibuXiang=c.ClockSource=="I2S_CLK_SRC_EXTERNAL";
                    if(waibuXiang){
                        laiyuan=ConfigValidator.Number(c,"ExternalClockHz",0);
                        if(laiyuan<=0||!p.Pins.Any(x=>x.Function==c.Instance+"_MCLK"))
                            error($"{c.Instance} 选择外部时钟时必须分配 MCLK 输入，并填写板上真实的外部时钟频率。");
                    }
                    double mclk=(double)mult*ConfigValidator.Number(c,"SampleRate",44100);
                    if(laiyuan is >0 && mclk>0 && b.Source!="APLL" && (laiyuan.Value<=mclk*(waibuXiang?0.99:1.99) || laiyuan.Value/mclk>=256))
                        error($"{c.Instance} 的 MCLK 无法由所选源产生：检查输入、采样率和倍频。");
                }
            }else if(c.Kind=="LEDC" && laiyuan is >0 && c.ClockSource.Length>0 && !TryLedc((long)laiyuan.Value,ConfigValidator.Number(c,"FrequencyHz",1000),ConfigValidator.Number(c,"ResolutionBits",10),out _,out _)){
                error($"{c.Instance} 当前时钟源不能同时满足 PWM 频率和位数（LEDC 的 8 位小数分频越界）。");
            }else if(c.Kind=="MCPWM"){
                int hezi=ConfigValidator.Number(c,"FrequencyHz",1000),r=ConfigValidator.Number(c,"ResolutionHz",1000000);
                if(hezi<=0||r<=0)continue;
                long ticks=r/hezi;
                if(ConfigValidator.Number(c,"Complementary",0)==1 && ticks is >=2 and <=65535){
                    long dead=((long)ConfigValidator.Number(c,"DeadTimeTicks",1)*r+999999)/1000000;
                    long compare=Math.Clamp(ticks*ConfigValidator.Number(c,"DutyPercent",50)/100,1,ticks-1);
                    if(dead>=65536||dead>=Math.Min(compare,ticks-compare))error($"{c.Instance} 的死区量化为 {dead} tick，达到计数上限或已覆盖有效脉宽。");
                }
                if(ticks is <2 or >65535)error($"{c.Instance} 的周期需要 2–65535 个计数值；请修改计数时基或 PWM 频率。");
                if(c.Parameters.ContainsKey("ResolutionHz") && laiyuan is >0 && !McpwmExact((long)laiyuan,r))
                    error($"{c.Instance} 的 {r} Hz 不能由所选源和驱动的两级预分频准确生成。");
            }
        }
    }
    internal static bool TryLedc(long source,int rate,int bits,out long encoded,out double actual)
    {
        encoded=0;actual=0;
        if(source<=0||rate<=0||bits is <1 or >20)return false;
        long periods=1L<<bits, denom=rate*periods;
        encoded=(source*256L+denom/2)/denom;
        if(encoded is <256 or >0x3ffff)return false;
        actual=source*256.0/(encoded*periods);return true;
    }
    private static bool McpwmExact(long source,int resolution){
        long d=source/2/resolution;
        if(d is >=1 and <=256)return source==2*d*resolution;
        for(int g=1;g<=256;g++){long t=source/g/resolution;if(t is >=1 and <=256 && source==(long)g*t*resolution)return true;}
        return false;
    }
}
