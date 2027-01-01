using System.Text.Json;
using ESP32CubeMX.Core;

internal static class NameRulesChecks
{
    public static int Run(string output,string sdk)
    {
        int checks=0;
        void Check(bool pass,string label)
        {
            if(!pass)throw new Exception("FAIL: "+label);
            Console.WriteLine("PASS: "+label);
            checks++;
        }
        bool Error(ProjectConfig p)=>ConfigValidator.Validate(p).Any(d=>d.Severity=="\u9519\u8bef");
        foreach(string? invalid in new string?[]{null,"","bad\n","bad\r\n","1bad","bad space","na\u00efve"})
        {
            Check(!ProjectNames.IsEspProjectName(invalid)&&!ProjectNames.IsShortIdentifier(invalid), "reject empty, non-ASCII, control or invalid initial name");
        }
        Check(ProjectNames.IsEspProjectName("Project-1")&&!ProjectNames.IsShortIdentifier("Project-1"),"ESP project hyphen distinct from C name");
        Check(ProjectNames.IsShortIdentifier("_value")&&!ProjectNames.IsEspProjectName("_value"),"C underscore distinct from project initial");
        Check(ProjectNames.IsEspProjectName(new string('a',64))&&!ProjectNames.IsEspProjectName(new string('a',65)),"ESP project name 64-character boundary");
        Check(ProjectNames.IsShortIdentifier(new string('a',31))&&!ProjectNames.IsShortIdentifier(new string('a',32)),"generated-C name 31-character boundary");
        Check(!FirmwareProgramRules.Identifier("job\n")&&FirmwareProgramRules.Identifier("Job_2")&&!FirmwareProgramRules.Identifier(null!),"firmware identifier shares C-name validation");

        ProjectConfig Baseline()=>new(){Name="Project-1",Target="esp32s3",PackageId="esp32s3-qfn56",SdkPath=sdk};
        var project=Baseline();
        Check(!Error(project),"valid ESP project retained");
        project.Name="Project\n";
        Check(Error(project),"manual project validation rejects trailing newline");
        var rejected=AiProjectTools.Execute("create_project",JsonSerializer.Serialize(new {name="Project\n",target=project.Target,packageId=project.PackageId,sdkPath=sdk}),null);
        Check(!rejected.Ok&&rejected.ChangedProject is null,"AI project configuration rejects same invalid name");
        var accepted=AiProjectTools.Execute("create_project",JsonSerializer.Serialize(new {name="Project-1",target=project.Target,packageId=project.PackageId,sdkPath=sdk}),null);
        Check(accepted.Ok&&accepted.ChangedProject?.Name=="Project-1","AI project configuration retains same valid name");

        project=Baseline();
        project.Tasks.Add(new(){Name="worker"});
        project.RtosObjects.Add(new(){Name="queue"});
        Check(!Error(project),"valid RTOS names retained");
        project.Tasks[0].Name="worker\n";
        Check(Error(project),"task name rejects LF");
        project.Tasks[0].Name="worker";
        project.RtosObjects[0].Name="queue\n";
        Check(Error(project),"RTOS object name rejects LF");

        project=Baseline();
        project.Pins.AddRange([
            new(){Pin=4,Function="GPIO_Input",Label="KEY_6"},
            new(){Pin=5,Function="GPIO_Input",Label="KEY"},
            new(){Pin=6,Function="GPIO_Input",Label="KEY"},
            new(){Pin=8,Function="I2C0_SDA"},
            new(){Pin=9,Function="I2C0_SCL"}
        ]);
        var bus=new PeripheralConfig(){Kind="I2C",Instance="I2C0",Devices=[
            new(){Name="sensor012345678901234567_a",Address=81},
            new(){Name="sensor012345678901234567_b",Address=82},
            new(){Name="sensor012345678901234567_c",Address=83}
        ]};
        project.Peripherals.Add(bus);
        project.BoardDevices=BoardSupport.Infer(project).ToList();
        Check(project.BoardDevices.Where(d=>d.Kind=="Button").Select(d=>d.Name).SequenceEqual(new[]{"KEY_6","KEY","KEY_6_1"}),"inferred GPIO suffix collision keeps prior names and finds next available name");
        string[] busNames=project.BoardDevices.Where(d=>d.Kind=="I2CRegister").Select(d=>d.Name).ToArray();
        Check(busNames.Length==4&&busNames[0]=="i2c0"&&busNames.Distinct(StringComparer.Ordinal).Count()==4,"three-way truncated bus device names stay unique and base bus unchanged");
        Check(project.BoardDevices.All(d=>ProjectNames.IsShortIdentifier(d.Name)),"all inferred names remain valid identifiers");
        Check(project.BoardDevices.Select(d=>d.Name).SequenceEqual(BoardSupport.Infer(project).Select(d=>d.Name)),"inferred names stable on repeated discovery");
        Check(!Error(project),"inferred collisions no longer block project validation");
        string folder=Path.Combine(output,"name-rules");
        ProjectGenerator.Generate(project,folder);
        string board=File.ReadAllText(Path.Combine(folder,"components","esp32mx_config","esp32mx_board.c"));
        Check(board.Contains("board_KEY_6_pressed(")&&board.Contains("board_KEY_6_1_pressed("),"unique GPIO names reach generated C");
        var inferred=project.BoardDevices;
        project.BoardDevices=[];
        bus.Devices[0].Name="sensor\n";
        Check(Error(project),"bus-device name rejects LF independent of stale BSP references");
        bus.Devices[0].Name="sensor012345678901234567_a";
        project.BoardDevices=inferred;
        project.BoardDevices[0].Name="KEY_6\n";
        Check(BoardSupport.Validate(project).Any(),"board-device name rejects LF");
        project.BoardDevices[0].Name=null!;
        Check(BoardSupport.Validate(project).Any(),"null board-device name rejected without throwing");
        project.BoardDevices[0].Name="KEY_6";
        project.BoardDevices.Add(new(){Name="led",Kind="LED",Pins=new(){["Signal"]=10}});
        project.Pins.Add(new(){Pin=10,Function="GPIO_Output",Label="LED"});
        project.ApplicationActions.Add(new(){Name="blink",Kind="Blink",Device="led"});
        Check(!BoardSupport.Validate(project).Any(),"valid application action retained");
        project.ApplicationActions[0].Name="blink\n";
        Check(BoardSupport.Validate(project).Any(),"application-action name rejects LF");
        return checks;
    }
}
