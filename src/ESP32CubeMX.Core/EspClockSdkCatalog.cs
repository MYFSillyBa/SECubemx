using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace ESP32CubeMX.Core;

public sealed record EspClockSdkField(string Id,string Group,string Label,string Value,string Hint,string Unit);

/// <summary>Boot-time clock controls, expressed exclusively as public ESP-IDF Kconfig
/// inputs. No direct register writes or assignments to derived speed symbols.</summary>
public static class EspClockSdkCatalog
{
    public const string Calibration="CONFIG_RTC_CLK_CAL_CYCLES", Retry="CONFIG_RTC_XTAL_CAL_RETRY",
        Flash="CONFIG_ESPTOOLPY_FLASHFREQ", Ram="CONFIG_SPIRAM_SPEED";
    private static readonly string[] Ids=[Calibration,Retry,Flash,Ram];
    private sealed record Spec(string Id,string Group,string Label,string Unit,int Min,int Max,int Default,int[]? Choices,string Note)
    {
        public string Hint => (Choices is null ? $"可填 {Min}–{Max}" : $"可填 {string.Join(" / ",Choices.Order())}")+
            $" {Unit}；留空使用 SDK 默认 {Default} {Unit}。{Note}";
        public bool Accepts(int n)=>Choices?.Contains(n)??(n>=Min&&n<=Max);
    }
    private static bool sfxzx(string id)=>id==Flash||id==Ram;
    private static bool Bool(ProjectConfig p,string key)=>p.Kconfig.GetValueOrDefault("CONFIG_"+key)=="y";
    private static bool Matches(string id,string key)=>sfxzx(id)?Regex.IsMatch(key,"^"+id+@"_\d+M$"):key==id;
    private static int? Selected(ProjectConfig p,string id)
    {
        foreach(var kv in p.Kconfig)
            if(kv.Value=="y"&&Matches(id,kv.Key)&&int.TryParse(kv.Key.AsSpan(id.Length+1,kv.Key.Length-id.Length-2),out int n))return n;
        return null;
    }

    // Only read the active target's three fixed paths. In an unselected project we
    // use production-target snapshots. A selected but incomplete SDK fails closed.
    private static readonly System.Collections.Concurrent.ConcurrentDictionary<string,(long stamp,long bytes,string body)> Cache=new();
    private static string Read(string root,params string[] segments)
    {
        if(root.Length==0)return "";
        try{
            string lujing=segments.Aggregate(root,Path.Combine);
            var f=new FileInfo(lujing);
            if(!f.Exists||f.Length>1_000_000)return "";
            long stamp=f.LastWriteTimeUtc.Ticks,len=f.Length;
            if(Cache.TryGetValue(lujing,out var tiaomu)&&tiaomu.stamp==stamp&&tiaomu.bytes==len)return tiaomu.body;
            string body=File.ReadAllText(lujing);
            if(Cache.Count>300)Cache.Clear();
            Cache[lujing]=(stamp,len,body);return body;
        }
        catch(IOException){return "";}catch(UnauthorizedAccessException){return "";}catch(ArgumentException){return "";}
    }
    private static string Block(string body,string type,string id)
    {
        string until=type=="choice"?@"(?=^[ \t]*endchoice(?:\s|$))":@"(?=^[ \t]*(?:config|choice|endchoice|endmenu|menu|if|endif)\b|\z)";
        return Regex.Match(body,@"(?ms)^[ \t]*"+type+" "+id+@"[ \t]*\r?\n.*?"+until).Value;
    }
    private static int[] Members(string block,string id)=>Regex.Matches(block,@"(?m)^[ \t]*config "+id+@"_(\d+)M[ \t]*\r?$")
        .Select(m=>int.Parse(m.Groups[1].Value,CultureInfo.InvariantCulture)).Distinct().Order().ToArray();
    private static bool RevisionZero(ProjectConfig p)=>Bool(p,"ESP32P4_REV_MIN_0")||
        (Bool(p,"ESP32P4_SELECTS_REV_LESS_V3")&&!Bool(p,"ESP32P4_REV_MIN_1")&&!Bool(p,"ESP32P4_REV_MIN_100"));
    private static bool OctFlash(ProjectConfig p)=>PackageCatalog.ForProject(p).OctalFlashRequired||Bool(p,"ESPTOOLPY_OCT_FLASH");
    private static bool OctRam(ProjectConfig p)=>PackageCatalog.ForProject(p).OctalMemoryRequired||p.OctalMemory;
    private static bool StrFlash(ProjectConfig p)=>!OctFlash(p)||(!PackageCatalog.ForProject(p).OctalFlashRequired&&Bool(p,"ESPTOOLPY_FLASH_SAMPLE_MODE_STR"));
    private static int[] FlashSnapshot(string t)=>t switch{
        "esp32" or "esp32s2" or "esp32c3"=>[20,26,40,80],"esp32c2"=>[15,20,30,60],"esp32h2"=>[16,32,64],
        "esp32s3" or "esp32c5" or "esp32c61" or "esp32p4"=>[20,40,80,120],"esp32c6" or "esp32s31"=>[20,40,80],_=>[]};
    private static int[] RamSnapshot(string t)=>t switch{
        "esp32"=>[40,80],"esp32s2"=>[20,40,80],"esp32s3" or "esp32c5" or "esp32c61"=>[40,80,120],
        "esp32p4"=>[20,80,200,250],"esp32s31"=>[40,100,200,250],_=>[]};

    private static List<Spec> Specs(ProjectConfig p)
    {
        var specs=new List<Spec>();
        bool pio=p.Framework==ProjectFrameworks.PlatformIO;
        if(!pio&&p.Framework!=ProjectFrameworks.EspIdf)return specs;
        string gen=pio?"":p.SdkPath?.Trim()??"", t=p.Target;
        string? banben=pio?ProjectFrameworks.PlatformIoIdfVersion:gen.Length!=0?SdkRunner.ReadVersion(gen):t=="esp32s31"?"v6.1.1":"v5.5.4";
        if(!IdfVersionSupport.IsSupported(banben)||!IdfVersionSupport.SupportsTarget(banben,t))return specs;
        bool live=gen.Length!=0;
        string shishiShizhong=Read(gen,"components","esp_hw_support","port",t,"Kconfig.rtc");
        string yiXuanxiang=ClockTreeCatalog.SelectedRtc(p);
        string laiyuan=yiXuanxiang==ClockTreeCatalog.Automatic?"RTC_CLK_SRC_INT_RC":yiXuanxiang.Replace("CONFIG_","",StringComparison.Ordinal);
        bool internalRc=laiyuan=="RTC_CLK_SRC_INT_RC";
        string cal=Block(shishiShizhong,"config","RTC_CLK_CAL_CYCLES");
        bool pptj(string condition)=>condition.Split("||",StringSplitOptions.TrimEntries).Contains(laiyuan);
        var rng=Regex.Matches(cal,@"(?m)^\s*range (\d+) (\d+) if ([^\r\n#]+)").FirstOrDefault(m=>pptj(m.Groups[3].Value));
        var def=Regex.Matches(cal,@"(?m)^\s*default (\d+) if ([^\r\n#]+)").FirstOrDefault(m=>pptj(m.Groups[2].Value));
        if(!live||rng!=null&&def!=null)
            specs.Add(new(Calibration,"RTC","慢时钟校准周期","周期",
                rng!=null?int.Parse(rng.Groups[1].Value):0,rng!=null?int.Parse(rng.Groups[2].Value):internalRc?32766:t=="esp32"?27000:8190,
                def!=null?int.Parse(def.Groups[1].Value):internalRc?t=="esp32s2"?576:1024:3000,null,
                "0 表示不做启动校准；增加周期可提高精度，也会增加启动时间。"));
        if(laiyuan=="RTC_CLK_SRC_EXT_CRYS"&&(t=="esp32"||t=="esp32s2")&&(!live||Block(shishiShizhong,"config","RTC_XTAL_CAL_RETRY").Length>0))
            specs.Add(new(Retry,"RTC","32 kHz 晶振校准重试","次",0,int.MaxValue,t=="esp32"?1:3,null,"按外晶振实测选择；重试过多会延长启动。"));

        string ff=Read(gen,"components","spi_flash",t,"Kconfig.flash_freq");
        bool jiuBuju=live&&ff.Length==0;
        if(jiuBuju)ff=Read(gen,"components","esptool_py","Kconfig.projbuild");
        string shancunQukuai=Block(ff,"choice","ESPTOOLPY_FLASHFREQ");
        int[] flash=FlashSnapshot(t);
        if(live)flash=flash.Intersect(Members(shancunQukuai,"ESPTOOLPY_FLASHFREQ")).ToArray();
        if(t=="esp32s3"&&(!OctFlash(p)&&Bool(p,"SPI_FLASH_HPM_DIS")||!StrFlash(p)&&!Bool(p,"IDF_EXPERIMENTAL_FEATURES")))
            flash=flash.Where(n=>n!=120).ToArray();
        if(t=="esp32p4"){
            bool exp=live?Block(shancunQukuai,"config","ESPTOOLPY_FLASHFREQ_120M").Contains("depends on IDF_EXPERIMENTAL_FEATURES"):
                !IdfVersionSupport.TryParse(banben,out var v)||v.Major<6;
            flash=flash.Where(n=>n<80||!RevisionZero(p)&&(n!=120||!exp||Bool(p,"IDF_EXPERIMENTAL_FEATURES"))).ToArray();
        }
        if(t=="esp32"&&p.EnablePsram)flash=flash.Where(n=>n>=40).ToArray();
        int shancunMoren=t switch{"esp32"=>40,"esp32c2"=>60,"esp32h2"=>64,"esp32p4" when RevisionZero(p)=>40,_=>80};
        if(flash.Length>0)
            specs.Add(new(Flash,"MSPI","Flash 总线频率","MHz",0,0,flash.Contains(shancunMoren)?shancunMoren:flash[0],flash,
                "选择芯片与板上 Flash 共同支持的频率；这是运行时钟，不等同于镜像头的启动频率。"));

        if(!p.EnablePsram)return specs;
        string ramBlock=Block(Read(gen,"components","esp_psram",t,"Kconfig.spiram"),"choice","SPIRAM_SPEED");
        int[] ram=RamSnapshot(t);
        if(live)ram=ram.Intersect(Members(ramBlock,"SPIRAM_SPEED")).ToArray();
        if(t=="esp32"&&(Selected(p,Flash)??shancunMoren)!=80)ram=ram.Where(n=>n!=80).ToArray();
        if(t=="esp32s3"&&OctRam(p)&&!Bool(p,"IDF_EXPERIMENTAL_FEATURES"))ram=ram.Where(n=>n!=120).ToArray();
        if(t=="esp32p4"&&Bool(p,"ESP32P4_SELECTS_REV_LESS_V3"))ram=ram.Where(n=>n!=250).ToArray();
        // S2's Kconfig lists 26M but esp_psram_impl_quad.c routes it to PSRAM_CACHE_S20M.
        // Never represent a real 26 MHz memory bus unless a verified driver actually implements it.
        if(ram.Length>0){int d=t is "esp32p4" or "esp32s31"?200:40;
            specs.Add(new(Ram,"MSPI","PSRAM 总线频率","MHz",0,0,ram.Contains(d)?d:ram[0],ram,
                "需与板上 PSRAM、总线模式及 Flash 频率兼容；仅在启用 PSRAM 时生效。"));}
        return specs;
    }

    public static IReadOnlyList<EspClockSdkField> Fields(ProjectConfig p)=>Specs(p).Select(s=>new EspClockSdkField(s.Id,s.Group,s.Label,
        sfxzx(s.Id)?Selected(p,s.Id)?.ToString(CultureInfo.InvariantCulture)??"":p.Kconfig.GetValueOrDefault(s.Id)??"",s.Hint,s.Unit)).ToArray();

    /// <summary>Expose only our explicit overrides that have become unavailable. This
    /// lets the user reset a stale value without discarding any unrelated Kconfig.</summary>
    public static IReadOnlyList<EspClockSdkField> InactiveOverrides(ProjectConfig p)
    {
        var live=Specs(p).Select(s=>s.Id).ToHashSet(StringComparer.Ordinal);
        var hangJi=new List<EspClockSdkField>();
        foreach(string biaoshi in Ids.Where(id=>!live.Contains(id))){
            var tiaomuJi=p.Kconfig.Where(k=>Matches(biaoshi,k.Key)&&(!sfxzx(biaoshi)||k.Value!="n")).ToArray();
            if(tiaomuJi.Length==0)continue;
            string biaoqian=biaoshi switch{Flash=>"Flash 总线频率",Ram=>"PSRAM 总线频率",Retry=>"32 kHz 晶振校准重试",_=>"慢时钟校准周期"};
            string val=sfxzx(biaoshi)&&tiaomuJi.Length==1&&tiaomuJi[0].Value=="y"?tiaomuJi[0].Key[(biaoshi.Length+1)..^1]:
                string.Join("；",tiaomuJi.Select(k=>sfxzx(biaoshi)?k.Key+"="+k.Value:k.Value));
            hangJi.Add(new(biaoshi,"待恢复",biaoqian,val,"当前芯片或启用条件下无效；清空恢复 SDK 默认，不影响其他配置。",sfxzx(biaoshi)?"MHz":biaoshi==Retry?"次":"周期"));
        }
        return hangJi;
    }

    private static bool Parse(string? text,Spec s,out int n)
    {
        n=0;if(string.IsNullOrWhiteSpace(text)||text.Length>80)return false;
        if(sfxzx(s.Id))return ClockValueEditor.TryNumber(text,s.Unit,out n);
        try {text=text.Trim().Normalize(NormalizationForm.FormKC);}
        catch(ArgumentException){return false;}
        if(text.EndsWith(s.Unit,StringComparison.Ordinal))text=text[..^s.Unit.Length].Trim();
        return int.TryParse(text,NumberStyles.None,CultureInfo.InvariantCulture,out n);
    }
    public static bool TrySet(ProjectConfig p,string id,string text,out string error)
    {
        error="";
        if(!Ids.Contains(id,StringComparer.Ordinal)){error="未知的 ESP-IDF 时钟字段。";return false;}
        bool reset=string.IsNullOrWhiteSpace(text)||ClockValueEditor.IsDefault(text.Trim());
        int n=0;
        if(!reset){
            var s=Specs(p).FirstOrDefault(s=>s.Id==id);
            if(s==null){error="该字段对当前芯片、SDK 或启用条件不可配置。";return false;}
            if(!Parse(text,s,out n)||!s.Accepts(n)){error=s.Label+"："+s.Hint;return false;}
        }
        foreach(var k in p.Kconfig.Keys.Where(k=>Matches(id,k)).ToArray())p.Kconfig.Remove(k);
        if(!reset){if(sfxzx(id))p.Kconfig[id+"_"+n.ToString(CultureInfo.InvariantCulture)+"M"]="y";
            else p.Kconfig[id]=n.ToString(CultureInfo.InvariantCulture);}
        return true;
    }

    public static IEnumerable<string> Validate(ProjectConfig p)
    {
        if(!p.Kconfig.Any(k=>Ids.Any(id=>Matches(id,k.Key))))yield break;
        var specs=Specs(p);
        foreach(string biaoshi in Ids){
            var all=p.Kconfig.Where(k=>Matches(biaoshi,k.Key)).ToArray();
            if(all.Length==0)continue;
            var s=specs.FirstOrDefault(x=>x.Id==biaoshi);
            if(sfxzx(biaoshi)){
                if(all.Any(k=>k.Value is not ("y" or "n")))yield return $"{biaoshi} 选项只能为 y 或 n。";
                var huodongXiang=all.Where(k=>k.Value=="y").ToArray();
                if(huodongXiang.Length>1){yield return $"{biaoshi} 不能同时指定多个时钟频率。";continue;}
                if(huodongXiang.Length==0)continue;
                if(s==null||Selected(p,biaoshi) is not int n||!s.Accepts(n))yield return $"{huodongXiang[0].Key} 不适用于当前芯片、SDK、总线模式或启用条件。";
            }else if(s==null||!int.TryParse(all[0].Value,NumberStyles.None,CultureInfo.InvariantCulture,out int n)||!s.Accepts(n))
                yield return $"{biaoshi} 的值或启用条件无效。"+s?.Hint;
        }
        if(p.EnablePsram&&p.Target is "esp32c5" or "esp32c61")
        {
            int f=Selected(p,Flash)??80,r=Selected(p,Ram)??40;
            // Both modules require timing tuning above 40 MHz. Their expected shared
            // core clocks must agree (mspi_timing_tuning_configs.h, C5 and C61).
            if(f>40&&r>40&&f!=r)
                yield return $"{p.Target} 的 Flash {f} MHz 与 PSRAM {r} MHz 需要不同的 MSPI 核心时钟；不能同时使用。";
        }
        if(p.EnablePsram&&p.Target=="esp32s3"){
            int f=Selected(p,Flash)??80,r=Selected(p,Ram)??40;
            bool f8=OctFlash(p),r8=OctRam(p);
            bool youxiao=f8&&!r8?(f<120&&r<120):
                r8?(f==120)==(r==120):!(f==80&&r==120||f==120&&r==80);
            if(!youxiao)yield return $"ESP32-S3 的 F{(f8?8:4)}R{(r8?8:4)} 板型不支持 Flash {f} MHz / PSRAM {r} MHz 组合；请一起调整两侧频率。";
        }
    }
}
