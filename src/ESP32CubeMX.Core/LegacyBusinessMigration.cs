using System.Text.Json;

namespace ESP32CubeMX.Core;

public static class LegacyBusinessMigration
{
    /// <summary>Converts previously generated action templates into the portable business model.</summary>
    public static ProjectConfig Convert(ProjectConfig source)
    {
        var xiayiXiang=JsonSerializer.Deserialize<ProjectConfig>(JsonSerializer.Serialize(source,ProjectStore.Json),ProjectStore.Json)!;
        if(xiayiXiang.ApplicationActions.Count==0)return xiayiXiang;
        var chengxu=xiayiXiang.Firmware??new FirmwareProgram{Description="迁移原工程业务动作"};
        foreach(var caozuo in xiayiXiang.ApplicationActions)
        {
            string qianzhui="legacy_"+caozuo.Name;
            if(qianzhui.Length>22)qianzhui=qianzhui[..22];
            string basis=qianzhui;int houzhui=1;
            while(chengxu.Jobs.Any(j=>j.Name==qianzhui)||chengxu.Variables.Keys.Any(k=>k.StartsWith(qianzhui+"_",StringComparison.Ordinal))||chengxu.Registers.Any(r=>r.Name==qianzhui+"_reg"))
                qianzhui=basis+"_"+houzhui++;
            var zuoye=new FirmwareJob{Name=qianzhui,PeriodMs=caozuo.PeriodMs,DeadlineMs=caozuo.PeriodMs,Priority=5,ExecutionUs=100};
            string zhi=qianzhui+"_value",zhuangtaiXinxi=qianzhui+"_ok",tongdao=qianzhui+"_ch";
            chengxu.Variables[zhi]=0;
            void Read(string device,string register="")=>zuoye.Steps.Add(new(){Op="Read",Variable=zhi,Device=device,Register=register,Status=zhuangtaiXinxi});
            void Write(string device,string operand)=>zuoye.Steps.Add(new(){Op="Write",Device=device,A=operand});
            switch(caozuo.Kind)
            {
                case "Blink":
                    zuoye.Steps.Add(new(){Op="Calc",Variable=zhi,A=zhi,B="1",Operator="Xor"});Write(caozuo.Device,zhi);break;
                case "ButtonToLed":
                    chengxu.Variables[zhuangtaiXinxi]=0;Read(caozuo.Device);
                    zuoye.Steps.Add(new(){Op="If",A=zhuangtaiXinxi,B="0",Operator="Eq",Then=[new(){Op="Write",Device=caozuo.OutputDevice,A=zhi}]});break;
                case "ReadAnalog":
                    chengxu.Variables[zhuangtaiXinxi]=0;Read(caozuo.Device);break;
                case "MuxScan":
                    chengxu.Variables[tongdao]=0;Write(caozuo.Device,tongdao);
                    if(xiayiXiang.BoardDevices.Single(d=>d.Name==caozuo.Device).Pins.ContainsKey("Common")){chengxu.Variables[zhuangtaiXinxi]=0;Read(caozuo.Device);}
                    zuoye.Steps.Add(new(){Op="Calc",Variable=tongdao,A=tongdao,B="1",Operator="Add"});
                    zuoye.Steps.Add(new(){Op="Calc",Variable=tongdao,A=tongdao,B=caozuo.Value.ToString(),Operator="Mod"});break;
                case "I2CRead":
                    chengxu.Variables[zhuangtaiXinxi]=0;
                    string jicunqi=qianzhui+"_reg";
                    chengxu.Registers.Add(new(){Name=jicunqi,Device=caozuo.Device,Address=caozuo.Register,Width=1,Access="RO",Evidence="原工程用户设置的寄存器"});
                    Read(caozuo.Device,jicunqi);break;
                case "UartEcho":
                    chengxu.Variables[zhuangtaiXinxi]=0;
                    var echo=new List<FirmwareStep>{new(){Op="Read",Variable=zhi,Device=caozuo.Device,Status=zhuangtaiXinxi},
                        new(){Op="If",A=zhuangtaiXinxi,B="0",Operator="Eq",Then=[new(){Op="Write",Device=caozuo.Device,A=zhi}]}};
                    zuoye.Steps.Add(new(){Op="Repeat",Count=32,Then=echo});
                    zuoye.Steps.Add(new(){Op="Repeat",Count=32,Then=echo});break;
                default:throw new InvalidOperationException("未知旧版业务动作 "+caozuo.Kind);
            }
            chengxu.Jobs.Add(zuoye);
        }
        xiayiXiang.ApplicationActions=[];xiayiXiang.Firmware=chengxu;return xiayiXiang;
    }
}
