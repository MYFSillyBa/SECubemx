using System.Globalization;
using System.Text.Json;
using ESP32CubeMX.Core;

internal static class WitnessCorpus
{
    // --witness is the historical, report-only audit. --witness-strict is a release/CI gate.
    public static int Run(Stm32OfficialDatabase db,string root,string report,bool strict=false)
    {
        var files=Directory.GetFiles(root,"*.ioc",SearchOption.AllDirectories).Where(f=>!f.EndsWith("-seed.ioc",StringComparison.OrdinalIgnoreCase)).Order(StringComparer.Ordinal).ToArray();
        int count=0,ok=0,bad=0,unknown=0,errors=0,unidentified=0,noComparisons=0;var rows=new List<object>();
        foreach(var file in files){
            string? reference=null,template=null;
            try{
                var raw=File.ReadAllText(file);var fields=Stm32ClockReadback.Fields(raw);reference=Stm32IocDocument.IdentifyReference(fields);
                var entry=db.Entries.FirstOrDefault(e=>e.ReferenceName==reference);
                if(entry==null){
                    unidentified++;
                    if(strict)rows.Add(new{file,reference,error="Unrecognized or absent MCU reference"});
                    continue;
                }
                var dev=db.LoadDevice(entry);template=dev.ClockTree;
                var read=Stm32NativeClock.InspectFields(db,dev,raw);
                var fresh=Stm32NativeClock.InspectFields(db,dev,"Mcu.UserName="+reference+"\n");
                var missing=new List<string>();var mismatch=new Dictionary<string,string>();var differsFromFresh=new Dictionary<string,string>();
                int matching=0;
                foreach(var (k,v) in fields.Where(pair=>pair.Key.StartsWith("RCC.",StringComparison.OrdinalIgnoreCase)&&pair.Key.Contains("Freq",StringComparison.OrdinalIgnoreCase)&&!pair.Key.EndsWith(".Ext",StringComparison.OrdinalIgnoreCase))){
                    if(!decimal.TryParse(v,NumberStyles.Float,CultureInfo.InvariantCulture,out var expected))continue;
                    var key=k[4..];if(!read.TryGetValue(key,out var actual)){unknown++;missing.Add(key);continue;}
                    if(Math.Abs(actual-expected)<=1){matching++;ok++;}else{bad++;mismatch[key]=$"{expected} <> {actual}";}
                    if(fresh.TryGetValue(key,out var native)&&Math.Abs(native-expected)>1)differsFromFresh[key]=$"{expected} <> {native}";
                }
                if(matching+mismatch.Count+missing.Count==0)noComparisons++;
                count++;
                Console.WriteLine($"{template} {reference}: {matching} matching, {mismatch.Count} difference, {missing.Count} unknown (raw clock controls)");
                rows.Add(new{file,reference,template,matching,mismatch,missing,differsFromFresh});
            }catch(Exception ex)when(ex is not OutOfMemoryException){
                errors++;rows.Add(new{file,reference,template,error=ex.Message});
            }
        }
        File.WriteAllText(report,JsonSerializer.Serialize(rows,new JsonSerializerOptions{WriteIndented=true}));
        Console.WriteLine($"Witness {count} snapshots, fields within ±1 Hz {ok}, mismatch {bad}, missing {unknown}, errors {errors}, unknown devices {unidentified}, snapshots without comparable fields {noComparisons}. Evaluation does not use derived witness outputs to select a mux.");
        return strict&&(files.Length==0||count==0||ok==0||bad!=0||unknown!=0||errors!=0||unidentified!=0||noComparisons!=0)?1:0;
    }
}
