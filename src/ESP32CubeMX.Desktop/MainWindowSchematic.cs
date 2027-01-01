using Avalonia.Controls;
using Avalonia.Platform.Storage;
using ESP32CubeMX.Core;

namespace ESP32CubeMX.Desktop;

public sealed partial class MainWindow
{
    private bool schematicSyncRunning;

    private async Task ImportFromEasyEdaAsync()
    {
        if (schematicSyncRunning) return;
        if (hasProject && IsDirty && !await ConfirmAsync("从嘉立创EDA导入", "当前工程有未保存的修改。导入将新建工程，是否继续？")) return;
        SchematicSnapshot? kuaizhao = await ReceiveSchematicSnapshotAsync();
        if (kuaizhao is not null) await ShowFirstImportAsync(kuaizhao);
    }

    private async Task UpdateFromEasyEdaAsync()
    {
        if (schematicSyncRunning) return;
        if (!hasProject || project.SchematicSync is null)
        {
            await ConfirmAsync("未关联嘉立创EDA", "当前工程不是通过“从嘉立创EDA导入”创建的，因此没有可更新的来源。\n请先在欢迎页用“从嘉立创EDA导入”新建工程。");
            return;
        }
        if(!ClockDraftAllowsReplacement("同步原理图"))return;
        SchematicSyncState zhuangtai = project.SchematicSync;
        SchematicSnapshot? kuaizhao = await ReceiveSchematicSnapshotAsync();
        if (kuaizhao is null) return;
        if (!SchematicSyncPlanner.SourceMatches(zhuangtai,kuaizhao))
        {
            await ConfirmAsync("嘉立创EDA原理图不匹配", "当前原理图与上次同步的工程或图纸来源不同。\n请打开上次关联的原理图后重试。");
            return;
        }
        SchematicRecognitionResult houxuanJi = SchematicRecognizer.Recognize(kuaizhao);
        SchematicControllerCandidate? kongzhiqi = houxuanJi.Controllers.FirstOrDefault(c =>
            c.Reference.Equals(zhuangtai.ControllerRef,StringComparison.OrdinalIgnoreCase)&&c.Target==zhuangtai.Target&&SchematicSyncPlanner.CompatiblePackage(zhuangtai.PackageId,c.PackageId));
        if (kongzhiqi is null)
        {
            await ConfirmAsync("主控资料已变化", $"未在最新原理图中找到上次选择的主控 {zhuangtai.ControllerRef}（{zhuangtai.Target} / {zhuangtai.PackageId}）。\n请确认主控型号和封装没有改动，或从欢迎页重新导入。");
            return;
        }
        SchematicRecognitionResult recognition = SchematicRecognizer.Recognize(kuaizhao, kongzhiqi);
        SchematicUpdatePlan fangan = SchematicSyncPlanner.PlanUpdate(project, recognition);
        if (fangan.Changes.Count == 0&&!recognition.Proposals.Any(p=>p.IsPin&&p.Confidence!=SchematicConfidence.Confirmed))
        {
            SetStatus("从嘉立创读取成功，没有需要应用的配置变化。");
            return;
        }
        string yuqiZhi=xlhgc();
        var duihuakuang = new SchematicImportWindow(kuaizhao,recognition,fangan,project,project.SdkPath);
        if (await duihuakuang.ShowDialog<bool>(this) != true) return;
        if(!ClockDraftAllowsReplacement("同步原理图"))return;
        if(xlhgc()!=yuqiZhi){await ConfirmAsync("工程已修改","收到原理图后，当前工程又发生了修改，请重新同步。");return;}
        ProjectConfig xiayiXiang = SchematicSyncPlanner.ApplyUpdate(project,duihuakuang.FinalPlan??fangan,duihuakuang.SelectedChangeIds);
        HashSet<string> previousErrors = ConfigValidator.Validate(project).Where(d => d.Severity == "错误").Select(d => d.Message).ToHashSet();
        Diagnostic[] xinjianCuowujihe = ConfigValidator.Validate(xiayiXiang).Where(d => d.Severity == "错误" && !previousErrors.Contains(d.Message)).ToArray();
        if (xinjianCuowujihe.Length > 0)
        {
            await ConfirmAsync("同步结果需要检查","配置未通过校验，已保留原工程。\n"+string.Join("\n",xinjianCuowujihe.Select(e=>"• "+e.Message)));
            return;
        }
        project = xiayiXiang;
        bjybg();
        sxqb();
        SetStatus("已从嘉立创EDA更新配置 · 可以撤销");
    }

    private async Task ybdrkzwj()
    {
        if (schematicSyncRunning) return;
        if (hasProject && IsDirty && !await ConfirmAsync("导入原理图快照", "当前工程有未保存的修改。导入将新建工程，是否继续？")) return;
        var wenjianJi = await StorageProvider.OpenFilePickerAsync(new()
        {
            Title = "导入原理图快照 JSON",
            FileTypeFilter = [new("原理图快照 JSON") { Patterns = ["*.json"] }]
        });
        if (wenjianJi.FirstOrDefault()?.TryGetLocalPath() is not string lujing) return;
        SchematicSnapshot kuaizhao;
        try { kuaizhao = SchematicSnapshotReader.Parse(await File.ReadAllTextAsync(lujing)); }
        catch (Exception cuowu) { await ConfirmAsync("无法读取原理图快照", cuowu.Message); return; }
        await ShowFirstImportAsync(kuaizhao);
    }

    private async Task<SchematicSnapshot?> ReceiveSchematicSnapshotAsync()
    {
        if (schematicSyncRunning) return null;
        schematicSyncRunning = true;
        try
        {
            using CancellationTokenSource quxiaoCaozuo = new();
            SchematicConnectorServer fuwuqi;
            try { fuwuqi = SchematicConnectorServer.Start(quxiaoCaozuo.Token); }
            catch (Exception error)
            {
                await ConfirmAsync("无法打开本机连接", error.Message);
                return null;
            }
            await using (fuwuqi)
            {
                Task<string> kuaizhaoRenwu = fuwuqi.WaitForSnapshotAsync(quxiaoCaozuo.Token);
                var wait = new SchematicWaitWindow(fuwuqi.Port);
                Task<bool> duihuakuangRenwu = wait.ShowDialog<bool>(this);
                Task completed = await Task.WhenAny(kuaizhaoRenwu, duihuakuangRenwu);
                if (completed == kuaizhaoRenwu)
                {
                    wait.Close();
                    string jsonShuju;
                    try { jsonShuju = await kuaizhaoRenwu; }
                    catch (Exception error)
                    {
                        await ConfirmAsync("无法读取原理图", error.Message);
                        return null;
                    }
                    try { await duihuakuangRenwu; } catch { }
                    try { return SchematicSnapshotReader.Parse(jsonShuju); }
                    catch (Exception error)
                    {
                        await ConfirmAsync("原理图快照无效", error.Message);
                        return null;
                    }
                }
                quxiaoCaozuo.Cancel();
                try { await kuaizhaoRenwu; } catch (OperationCanceledException) { }
                return null;
            }
        }
        finally { schematicSyncRunning = false; }
    }

    private async Task ShowFirstImportAsync(SchematicSnapshot snapshot)
    {
        SchematicRecognitionResult recognition = SchematicRecognizer.Recognize(snapshot);
        if (recognition.Controllers.Count == 0 || recognition.SelectedController is null)
        {
            await ConfirmAsync("未识别到ESP32主控", string.Join("\n", recognition.Warnings));
            return;
        }
        string preferred=hasProject?project.SdkPath:SdkRunner.Discover()??"";
        var duihuakuang = new SchematicImportWindow(snapshot,recognition,sdkPath:preferred);
        if (await duihuakuang.ShowDialog<bool>(this) != true || duihuakuang.FinalRecognition?.SelectedController is null) return;
        string mubiao=duihuakuang.FinalRecognition.SelectedController.Target;
        string kaifabao=IdfVersionSupport.SupportsTarget(SdkRunner.ReadVersion(preferred),mubiao)?preferred:
            SdkRunner.DiscoverAll().FirstOrDefault(s=>IdfVersionSupport.SupportsTarget(s.Version,mubiao))?.Path??"";
        ProjectConfig imported = SchematicSyncPlanner.CreateProject(duihuakuang.FinalRecognition, duihuakuang.SelectedProposals, kaifabao);
        qdgcpz(imported);
        SetStatus("已从嘉立创EDA导入 · 请检查配置后保存工程");
    }
}
