using System.Text;
using System.Text.Json;
using ESP32CubeMX.Core;

// Optional disk round-trip for every exposed family / peripheral instance. Never flashes hardware.
// A missing v6.1.x toolchain is represented as version metadata only; this does not constitute an SDK build.
internal static class EspCatalogMatrix
{
    internal static int Run(string directory,string idf55,string? idf61)
    {
        string root=Path.GetFullPath(directory);
        if(Directory.Exists(root)&&Directory.EnumerateFileSystemEntries(root).Any())throw new IOException("Choose an empty output directory.");
        Directory.CreateDirectory(root);
        if(!File.Exists(Path.Combine(idf55,"tools","idf.py")))throw new ArgumentException("ESP-IDF 5.5.x directory not found.");
        bool fixture=idf61 is null;
        if(idf61 is null)
        {
            idf61=Path.Combine(root,"version-fixture","v6.1.1");
            Directory.CreateDirectory(Path.Combine(idf61,"tools","cmake"));
            File.WriteAllText(Path.Combine(idf61,"tools","idf.py"),"# version-only test fixture; not executable");
            File.WriteAllText(Path.Combine(idf61,"tools","cmake","version.cmake"),"set(IDF_VERSION_MAJOR 6)\nset(IDF_VERSION_MINOR 1)\nset(IDF_VERSION_PATCH 1)\n");
        }
        var rows=new List<string>{"Target\tItem\tStatus\tDetail"}; int errors=0;
        void Add(string target,string item,string status,string info=""){rows.Add(string.Join('\t',target,item,status,info.Replace('\r',' ').Replace('\n',' ').Replace('\t',' ')));if(status=="FAIL")errors++;}
        foreach(var chip in ChipCatalog.All)
        {
            bool modern=chip.Target is "esp32s31" or "esp32h4" or "esp32h21";
            ProjectConfig Baseline(string? id=null)
            {
                var packages=PackageCatalog.ForTarget(chip.Target);var pk=id is null?packages.First():packages.First(p=>p.Id==id);
                return new(){Name="esp_matrix",Target=chip.Target,PackageId=pk.Id,FlashSizeMb=pk.IntegratedFlashMb>0?pk.IntegratedFlashMb:4,CpuFrequencyMHz=chip.CpuFrequenciesMHz.Max(),SdkPath=modern?idf61:idf55};
            }
            foreach(var pk in PackageCatalog.ForTarget(chip.Target))
            {
                var es=ConfigValidator.Validate(Baseline(pk.Id)).Where(e=>e.Severity=="错误").ToArray();
                Add(chip.Target,pk.Id,pk.HasVerifiedPinout?(es.Length==0?"PACKAGE_OK":"FAIL"):(es.Length>0?"PREVIEW_GATED":"FAIL"),string.Join(" / ",es.Select(e=>e.Message)));
            }
            var basis=Baseline();
            if(!PackageCatalog.ForProject(basis).HasVerifiedPinout)continue;
            if(!IdfVersionSupport.TryResolve(basis,out var profile,out string why)){Add(chip.Target,"*","FAIL",why);continue;}
            foreach(var kind in PeripheralCatalog.Instances(chip.Target).Keys)
            foreach(var instance in PeripheralCatalog.Names(chip.Target,kind))
            {
                try
                {
                    if(!PeripheralCatalog.CanGenerate(chip.Target,kind,profile)){Add(chip.Target,instance,"SDK_GATED");continue;}
                    var selected=new List<string>();
                    if(kind is "LP_UART" or "LP_I2C")selected.Add("ULP");
                    if(kind=="ISP")selected.Add("MIPI_CSI");
                    var requested=selected.Select(k=>new {kind=k,instance=PeripheralCatalog.Names(chip.Target,k).First()}).Append(new{kind,instance}).ToArray();
                    var op=AiProjectTools.Execute("apply_configuration",JsonSerializer.Serialize(new {peripherals=requested}),basis);
                    bool blocked=chip.Target=="esp32c3"&&instance=="ADC2"; // Driver/errata guard in ConfigValidator.
                    if(blocked){Add(chip.Target,instance,!op.Ok&&op.ChangedProject is null&&JsonSerializer.Serialize(op.Data).Contains("ADC2")?"ERRATA_GATED":"FAIL",op.Message);continue;}
                    if(!op.Ok || op.ChangedProject is not {} project){Add(chip.Target,instance,"FAIL",op.Message+" "+JsonSerializer.Serialize(op.Data));continue;}
                    string dest=Path.Combine(root,"projects",chip.Target,instance);
                    ProjectGenerator.Generate(project,dest);
                    var reopened=ProjectStore.Load(Path.Combine(dest,"project.espmx"));
                    bool same=reopened.Target==chip.Target&&requested.All(p=>reopened.Peripherals.Any(c=>c.Instance==p.instance)) && !ConfigValidator.Validate(reopened).Any(d=>d.Severity=="错误");
                    var before=ProjectGenerator.Render(project); var after=ProjectGenerator.Render(reopened);
                    same&=before.Count==after.Count&&before.All(k=>after.TryGetValue(k.Key,out var f)&&f==k.Value);
                    ProjectGenerator.Generate(reopened,dest);
                    Add(chip.Target,instance,same?"ROUNDTRIP_OK":"FAIL",modern&&fixture?"SDK version metadata fixture; no firmware build":"local SDK profile; no firmware build");
                }
                catch(Exception ex){Add(chip.Target,instance,"FAIL",ex.GetType().Name+": "+ex.Message);}
            }
        }
        var report=Path.Combine(root,"matrix.tsv");File.WriteAllLines(report,rows,Encoding.UTF8);
        foreach(var group in rows.Skip(1).GroupBy(r=>r.Split('\t')[2]))Console.WriteLine($"{group.Key}: {group.Count()}");
        foreach(var err in rows.Where(r=>r.Contains("\tFAIL\t")))Console.Error.WriteLine(err);
        Console.WriteLine("ESP matrix report: "+report);return errors==0?0:1;
    }
}
