using ESP32CubeMX.Core;
using System.Globalization;
using System.Text;

internal static class EspBoundarySweep
{
    // Select an actual successfully generated fixture for each distinct peripheral family.
    // The baseline must remain valid; use the same project for each independent reversible mutation.
    public static int Run(string matrixFile)
    {
        string root=Path.GetDirectoryName(Path.GetFullPath(matrixFile))!;
        var tested=new HashSet<string>();var lines=new List<string>{"Target\tInstance\tParameter\tSample\tRejected"}; int failures=0;
        foreach(var row in File.ReadLines(matrixFile).Skip(1))
        {
            var cols=row.Split('\t');if(cols.Length<3||cols[2]!="ROUNDTRIP_OK")continue;
            var path=Path.Combine(root,"projects",cols[0],cols[1],"project.espmx");
            var project=ProjectStore.Load(path);var target=project.Peripherals.First(p=>p.Instance==cols[1]);
            if(!tested.Add(target.Kind))continue;
            if(ConfigValidator.Validate(project).Any(d=>d.Severity=="错误"))throw new InvalidDataException("Invalid sweep baseline: "+path);
            foreach(var param in PeripheralCatalog.Definitions[target.Kind].Parameters)
            {
                bool had=target.Parameters.TryGetValue(param.Key,out string? previous);
                foreach(string value in new[]{((long)param.Minimum-1).ToString(CultureInfo.InvariantCulture),((long)param.Maximum+1).ToString(CultureInfo.InvariantCulture),"1.5","", "4294967296"})
                {
                    target.Parameters[param.Key]=value;
                    try
                    {
                        bool reject=ConfigValidator.Validate(project).Any(e=>e.Severity=="错误");
                        lines.Add($"{cols[0]}\t{target.Instance}\t{param.Key}\t{value}\t{reject}");
                        if(!reject){Console.Error.WriteLine("FAIL "+lines[^1]);failures++;}
                    }
                    catch(Exception e){Console.Error.WriteLine($"THREW {target.Kind}.{param.Key} [{value}]: {e.GetType().Name}");failures++;}
                }
                if(had)target.Parameters[param.Key]=previous!;else target.Parameters.Remove(param.Key);
            }
            if(ConfigValidator.Validate(project).Any(d=>d.Severity=="错误"))throw new InvalidDataException("Boundary sweep leaked a mutation: "+path);
        }
        File.WriteAllLines(Path.Combine(root,"boundary.tsv"),lines,Encoding.UTF8);
        Console.WriteLine($"ESP boundaries: {tested.Count} peripheral kinds, {lines.Count-1} field/boundary cases, {failures} failures.");return failures==0?0:1;
    }
}
