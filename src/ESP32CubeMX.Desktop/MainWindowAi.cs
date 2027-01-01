using System.Text.Json.Nodes;
using ESP32CubeMX.Core;

namespace ESP32CubeMX.Desktop;

public sealed partial class MainWindow
{
    private AiChatWindow? _aiChuangkou;
    internal event Func<MainWindow,Task>? AiSettingsRequested;

    internal Task RequestAiSettingsAsync()=>InvokeAction(AiSettingsRequested);
    internal bool IsAiBusy=>_aiChuangkou?.IsBusy==true;
    private Task ybtzairw()=>_aiChuangkou?.StopAndWaitAsync()??Task.CompletedTask;

    private Task OpenAiChatAsync()
    {
        if(_aiChuangkou is not null)
        {
            if(!_aiChuangkou.IsVisible)_aiChuangkou.Show(this);
            _aiChuangkou.Activate();return Task.CompletedTask;
        }
        var chuangkou=new AiChatWindow(this);
        _aiChuangkou=chuangkou;
        chuangkou.Closed+=(_,_)=>_aiChuangkou=null;
        chuangkou.Show(this);
        return Task.CompletedTask;
    }

    internal async Task<AiProjectResult> ExecuteAiToolAsync(AiToolCall call,CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if(call.Name=="workspace_action")return await ExecuteAiWorkspaceActionAsync(call.Arguments,token);
        if(call.Name=="design_firmware")
        {
            if(!hasProject)return new(false,"请先创建或打开工程。");
            var canshuJi=JsonNode.Parse(call.Arguments)?.AsObject()??throw new ArgumentException("业务生成参数无效。");
            if(canshuJi.Any(p=>p.Key is not ("requirement" or "compile" or "staticCheck")))return new(false,"未知业务生成参数。");
            string requirement=canshuJi["requirement"]?.GetValue<string>()??"";
            engineeringTabs.SelectedIndex=6;dhaiym("engineering");
            var design=await RunFirmwareDesignAsync(requirement,canshuJi["compile"]?.GetValue<bool>()??true,canshuJi["staticCheck"]?.GetValue<bool>()??false,token);
            return new(design.Succeeded,design.Succeeded?"业务程序已生成并通过选定验证。":"候选程序验证未通过。",new{design.Attempts,design.Build,design.StaticAnalysis,simulation=design.Simulation?.Scenarios.Select(s=>new{s.Name,s.Passed,s.Assertions,s.Jobs,s.Detail})});
        }
        if(call.Name=="simulate_firmware"&&hasProject)
        {
            engineeringTabs.SelectedIndex=3;dhaiym("engineering");
            string zhiqianZhi=xlhgc();var fuben=System.Text.Json.JsonSerializer.Deserialize<ProjectConfig>(zhiqianZhi)!;
            lastSimulation=await EngineeringOperation(t=>Task.Run(()=>FirmwareSimulation.Run(fuben,t),t),token);
            simulationProjectSnapshot=zhiqianZhi;DrawEngineeringPage();
            return new(lastSimulation.Passed,$"软件仿真 {lastSimulation.Scenarios.Count(s=>s.Passed)}/{lastSimulation.Scenarios.Count} 通过。",new{lastSimulation.HasUnsimulatedExtension,scenarios=lastSimulation.Scenarios.Select(s=>new{s.Name,s.Passed,s.Assertions,s.Jobs,s.Detail})});
        }
        var jieguo=AiProjectTools.Execute(call.Name,call.Arguments,hasProject?project:null);
        if(jieguo.ChangedProject is not { } changed)return jieguo;
        if(call.Name=="create_project")
        {
            if(hasProject&&(dirty||clockDraft.Count>0)&&!await ConfirmAsync("AI 新建工程","当前工程修改尚未保存。是否继续创建新工程？"))
                return new(false,"用户取消了创建新工程。");
            token.ThrowIfCancellationRequested();
            qdgcpz(changed);
        }
        else
        {
            if(!ClockDraftAllowsReplacement("应用助手配置"))return new(false,"时钟树有未应用的手动修改，已保留输入和原工程。");
            project=changed;
            bjybg();
            sxqb();
            xsaipzbg(JsonNode.Parse(call.Arguments)!.AsObject());
        }
        SetStatus("AI · "+jieguo.Message);
        return jieguo;
    }

    private void xsaipzbg(JsonObject args)
    {
        if(args["peripherals"] is JsonArray {Count:>0} xiangmuXiangJi&&xiangmuXiangJi[^1] is JsonObject waishe)
        {
            string? shili=waishe["instance"]?.GetValue<string>();
            var yipeizhiXiang=project.Peripherals.FirstOrDefault(p=>p.Instance==shili);
            if(yipeizhiXiang is not null)
            {
                activeResource=yipeizhiXiang.Kind;activeInstance=yipeizhiXiang.Instance;
                var canshuJi=waishe["parameters"] as JsonObject;
                activePeripheralSection=canshuJi?.Any(p=>sfdmacs(yipeizhiXiang.Kind,p.Key))==true?1:
                    canshuJi?.ContainsKey("InterruptPriority")==true?2:0;
            }
            inspectorTabs.SelectedIndex=1;xzgzq(0);hzws();hzyjjh();
        }
        else if(args["pins"] is not null||args["autoReassign"] is not null)dhaiym("pins");
        else if(args["power"] is not null)dhaiym("power");
        else if(args["watchdog"] is not null||args["options"]?["gpioInterruptPriority"] is not null)dhaiym("dma");
        else if(args["wireless"] is not null||args["options"]?["enableWifi"] is not null||args["options"]?["enableBluetooth"] is not null)dhaiym("wireless");
        else if(args["tasks"] is not null||args["rtosObjects"] is not null)dhaiym("rtos");
        else if(args["partitions"] is not null)dhaiym("partitions");
        else if(args["components"] is not null)dhaiym("components");
        else if(args["boardDevices"] is not null||args["applicationActions"] is not null){engineeringTabs.SelectedIndex=1;dhaiym("engineering");}
        else if(args["kconfig"] is not null||args["removeKconfig"] is not null)dhaiym("sdk");
        else if(args["options"]?["cpuFrequencyMHz"] is not null)dhaiym("clock");
        else if(args["options"] is not null)dhaiym("project");
    }

    private async Task<AiProjectResult> ExecuteAiWorkspaceActionAsync(string arguments,CancellationToken token)
    {
        var canshuJi=JsonNode.Parse(arguments) as JsonObject??throw new ArgumentException("工作台参数应为对象。");
        if(canshuJi.Any(p=>p.Key is not ("action" or "page")))return new(false,"不支持该工作台操作参数。");
        string? caozuo=canshuJi["action"]?.GetValue<string>();
        if(caozuo=="open")
            return await Open()?new(true,"已打开工程。",AiProjectTools.Describe(project)):new(false,"已取消打开工程。");
        if(caozuo=="installSdk")
        {
            string? banben=hasProject?SdkRunner.ReadVersion(project.SdkPath):null;
            string? yianzhuangXiang=await EspIdfSetupDialog.InstallAsync(this,banben??EspIdfInstaller.DefaultIdfVersion,hasProject?project.Target:null);
            if(yianzhuangXiang is null)return new(false,"SDK 安装未完成。");
            token.ThrowIfCancellationRequested();
            if(hasProject){project.SdkPath=yianzhuangXiang;bjybg();sxqb();dhaiym("project");}
            return new(true,"ESP-IDF 安装完成。",new{path=yianzhuangXiang,version=SdkRunner.ReadVersion(yianzhuangXiang)});
        }
        if(!hasProject)return new(false,"请先创建或打开工程。");
        var caogaoTishi=clockDraft.Count>0?" 本次结果仅针对已应用的配置，不包含未应用的时钟草稿。":"";
        switch(caozuo)
        {
            case "validate":
                var zhenduanXinxi=ConfigValidator.Validate(project);
                Validate();dhaiym("diagnostics");
                return new(true,$"检查完成，{zhenduanXinxi.Count(d=>d.Severity=="错误")} 项错误，{zhenduanXinxi.Count(d=>d.Severity=="警告")} 项警告。"+caogaoTishi,zhenduanXinxi);
            case "preview":
                dhaiym("code");
                return new(previewContents.Count>0,(previewContents.Count>0?"已打开代码预览。":"当前配置无法预览，请先检查错误。")+caogaoTishi,previewContents.Keys.ToArray());
            case "generate":
                if(await GenerateProjectAsync())return new(true,"工程代码已生成。",new{directory=generatedDirectory});
                var shengchengCuowu=ConfigValidator.Validate(project).Where(d=>d.Severity=="错误").ToArray();
                return shengchengCuowu.Length>0?new(false,"配置检查存在错误，未生成代码。",shengchengCuowu):new(false,"本次未生成工程。请检查工作台提示。");
            case "build":
                engineeringTabs.SelectedIndex=2;dhaiym("engineering");
                var build=await ybgjgc(token);
                return new(build?.Succeeded==true,build?.Succeeded==true?"编译成功。":"编译未成功。",build);
            case "staticCheck":
                engineeringTabs.SelectedIndex=2;dhaiym("engineering");
                var analysis=await StaticEngineeringAsync(token);
                return new(analysis.Completed,analysis.Message,analysis);
            case "save":
                return await SaveProjectAsync()?new(true,"工程已保存。",new{path=projectFile}):new(false,"本次未保存工程。请检查工作台提示。");
            case "exportPinout":
                var path=await ExportPinout();
                return path is not null?new(true,"物理引脚清单已导出。",new{path}):new(false,"已取消导出引脚清单。");
            case "undo":
                if(undoHistory.Count==0)return new(false,"没有可撤销的操作。");
                if(!hfls(undoHistory,redoHistory))return new(false,"尚有未应用的时钟输入，未执行操作。");
                return new(true,"已撤销上一次配置。",AiProjectTools.Describe(project));
            case "redo":
                if(redoHistory.Count==0)return new(false,"没有可重做的操作。");
                if(!hfls(redoHistory,undoHistory))return new(false,"尚有未应用的时钟输入，未执行操作。");
                return new(true,"已重做配置。",AiProjectTools.Describe(project));
            case "navigate":
                return dhaiym(canshuJi["page"]?.GetValue<string>())?new(true,"已切换到指定页面。"):new(false,"未知工作台页面。");
            default:
                return new(false,"不支持该工作台操作。");
        }
    }

    private bool dhaiym(string? page)
    {
        switch(page)
        {
            case "pins":inspectorTabs.SelectedIndex=0;xzgzq(0);break;
            case "peripherals":inspectorTabs.SelectedIndex=1;xzgzq(0);break;
            case "rtos":inspectorTabs.SelectedIndex=2;xzgzq(0);break;
            case "clock":xzgzq(1);break;
            case "project":managerTabs.SelectedIndex=0;xzgzq(2);break;
            case "partitions":managerTabs.SelectedIndex=1;xzgzq(2);break;
            case "code":managerTabs.SelectedIndex=2;xzgzq(2);break;
            case "sdk":managerTabs.SelectedIndex=3;xzgzq(2);break;
            case "wireless":managerTabs.SelectedIndex=4;xzgzq(2);break;
            case "pinOverview":toolTabs.SelectedIndex=0;xzgzq(3);break;
            case "diagnostics":toolTabs.SelectedIndex=1;xzgzq(3);break;
            case "database":toolTabs.SelectedIndex=2;xzgzq(3);break;
            case "dma":toolTabs.SelectedIndex=3;xzgzq(3);break;
            case "power":xzgzq(4);break;
            case "components":xzgzq(5);break;
            case "engineering":xzgzq(6);break;
            default:return false;
        }
        return true;
    }
}
