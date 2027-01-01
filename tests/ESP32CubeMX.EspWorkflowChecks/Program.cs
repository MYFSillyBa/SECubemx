using ESP32CubeMX.Core;

if(args.Length>0)
{
    if(args is ["--bounds",string matrix])return EspBoundarySweep.Run(matrix);
    if(args.Length is <3 or >4 || args[0]!="--matrix"){Console.Error.WriteLine("Usage: --matrix <new output directory> <ESP-IDF 5.5.x path> [ESP-IDF 6.1.x path]");return 2;}
    return EspCatalogMatrix.Run(args[1],args[2],args.Length==4?args[3]:null);
}
var errors = new List<string>(); int count=0;
void Check(bool condition,string label){ count++; if(!condition)errors.Add(label); }
ProjectConfig P(string mode)=>new(){Name="wireless_qa",Framework=ProjectFrameworks.PlatformIO,Target="esp32s3",EnableWifi=true,Wireless=new(){WifiMode=mode,StaSsid="station",ApSsid="access-point"}};
void Expect(string name,string mode,Action<WirelessConfig> change,bool valid){
    var p=P(mode);change(p.Wireless);
    var diags=ConfigValidator.Validate(p).Where(d=>d.Severity=="错误").Select(d=>d.Message).ToArray();
    Check((diags.Length==0)==valid,name+" => "+string.Join("; ",diags));
}
Expect("AP ignores saved short STA password","AP",w=>w.StaPassword="short",true);
Expect("AP ignores saved long STA SSID","AP",w=>w.StaSsid=new string('s',33),true);
Expect("STA ignores saved long AP SSID","STA",w=>w.ApSsid=new string('a',33),true);
Expect("STA ignores saved short AP password","STA",w=>w.ApPassword="short",true);
Expect("APSTA rejects short STA password","APSTA",w=>w.StaPassword="short",false);
Expect("AP rejects short AP password","AP",w=>w.ApPassword="short",false);
Expect("APSTA checks STA SSID","APSTA",w=>w.StaSsid=new string('s',33),false);
Expect("APSTA checks AP SSID","APSTA",w=>w.ApSsid=new string('a',33),false);
Expect("STA accepts 32-byte SSID","STA",w=>w.StaSsid=new string('汉',10)+"xy",true);
Expect("STA rejects 33-byte SSID","STA",w=>w.StaSsid=new string('汉',11),false);
Expect("AP rejects blank active SSID","AP",w=>w.ApSsid="",false);
Expect("AP permits open network","AP",w=>w.ApPassword="",true);
Expect("APSTA checks valid roles","APSTA",w=>{w.StaPassword="12345678";w.ApPassword="12345678";},true);
Expect("AP rejects NUL in active password","AP",w=>w.ApPassword="abc\0defg",false);
Expect("STA ignores NUL in inactive AP password","STA",w=>w.ApPassword="abc\0defg",true);
foreach(var mode in new[]{"AP","STA","APSTA"}){
    var p=P(mode);string code=ProjectGenerator.Render(p)["components/esp32mx_config/esp32mx.c"];
    Check(code.Contains("esp_wifi_set_config(WIFI_IF_AP,")==(mode!="STA"),mode+" only emits active AP");
    Check(code.Contains("esp_wifi_set_config(WIFI_IF_STA,")==(mode!="AP"),mode+" only emits active STA");
}
Check(IdfVersionSupport.TryGetProfile("v6.1.1",out var s31Sdk),"IDF 6.1.1 profile available");
Check(!PeripheralCatalog.CanGenerate("esp32s31","DAC",s31Sdk),"S31 v6.1.1 DAC driver disabled in SOC caps");
Check(PeripheralCatalog.CanGenerate("esp32","DAC",s31Sdk)&&PeripheralCatalog.CanGenerate("esp32s2","DAC",s31Sdk),"ESP32 and S2 DAC drivers remain available");
foreach(var (gpio,channel) in new[]{(4,1),(5,2)})
{
    string signal=$"DAC{channel}_OUT";
    var routed=ChipCatalog.Get("esp32s31").Pins.Where(p=>p.Functions.Contains(signal)).Select(p=>p.Number);
    Check(routed.SequenceEqual([gpio]),signal+" has exactly its datasheet pin");
}
var bt=new ProjectConfig {Name="classic",Framework=ProjectFrameworks.PlatformIO,Target="esp32",EnableBluetooth=true,Wireless=new(){BluetoothMode="Classic",BleGattService=true,BleServiceUuid="unfinished"}};
Check(!ConfigValidator.Validate(bt).Any(d=>d.Severity=="错误"),"classic mode ignores inactive GATT UUID");
bt.Wireless.BluetoothMode="BLE";
Check(ConfigValidator.Validate(bt).Any(d=>d.Severity=="错误"&&d.Message.Contains("UUID")),"active GATT still requires valid distinct 128-bit UUIDs");
EspProjectShapeChecks.Run(Check);
EspConfigurationRulesChecks.Run(Check);
if(errors.Count!=0){foreach(var e in errors)Console.Error.WriteLine("FAIL: "+e);return 1;}
Console.WriteLine($"{count} ESP workflow regression checks passed.");return 0;
