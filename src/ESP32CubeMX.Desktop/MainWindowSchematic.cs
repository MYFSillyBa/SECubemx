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
        SchematicSnapshot? kuaizhao = await ReceiveSchematicSnapshotAsync();
        if (kuaizhao is not null) await ShowFirstImportAsync(kuaizhao);
    }

    private async Task<bool> CanStartSchematicUpdateAsync(bool offline)
    {
        if (schematicSyncRunning) return false;
        if (!hasProject || project.SchematicSync is null)
        {
            await ConfirmAsync("未关联嘉立创EDA", "当前工程没有可同步的原理图来源。\n请先在欢迎页从嘉立创EDA或原理图快照导入新工程。");
            return false;
        }
        try { SchematicUpdateWorkflow.EnsureLinked(project, offline); }
        catch (InvalidDataException error) { await ConfirmAsync("无法同步原理图", error.Message); return false; }
        return ClockDraftAllowsReplacement("同步原理图");
    }

    private async Task UpdateFromEasyEdaAsync()
    {
        if (!await CanStartSchematicUpdateAsync(false)) return;
        ProjectConfig original = project;
        string expected = xlhgc();
        SchematicSnapshot? snapshot = await ReceiveSchematicSnapshotAsync();
        if (snapshot is null) return;
        schematicSyncRunning = true;
        try { await PreviewSchematicUpdateAsync(snapshot, original, expected, offline: false); }
        finally { schematicSyncRunning = false; }
    }

    private async Task UpdateFromSchematicSnapshotAsync()
    {
        if (!await CanStartSchematicUpdateAsync(true)) return;
        ProjectConfig original = project;
        string expected = xlhgc();
        schematicSyncRunning = true;
        try
        {
            var files = await StorageProvider.OpenFilePickerAsync(new()
            {
                Title = "从已保存的原理图快照更新",
                FileTypeFilter = [new("原理图快照 JSON") { Patterns = ["*.json"] }]
            });
            if (files.FirstOrDefault()?.TryGetLocalPath() is not string path) return;
            SchematicSnapshot snapshot;
            try { snapshot = await SchematicUpdateWorkflow.ReadSavedSnapshotAsync(path); }
            catch (Exception error) { await ConfirmAsync("无法读取原理图快照", error.Message); return; }
            await PreviewSchematicUpdateAsync(snapshot, original, expected, offline: true);
        }
        finally { schematicSyncRunning = false; }
    }

    private async Task PreviewSchematicUpdateAsync(SchematicSnapshot snapshot, ProjectConfig original, string expected, bool offline)
    {
        if (!hasProject || !ReferenceEquals(project, original) || xlhgc() != expected)
        {
            await ConfirmAsync("工程已修改", "读取原理图期间，当前工程又发生了修改，请重新同步。");
            return;
        }
        SchematicUpdatePlan plan;
        try { plan = SchematicUpdateWorkflow.Prepare(original, snapshot, offline); }
        catch (InvalidDataException error) { await ConfirmAsync("无法同步原理图", error.Message); return; }
        if (plan.Changes.Count == 0 && (offline || !plan.Recognition.Proposals.Any(p => p.IsPin && p.Confidence != SchematicConfidence.Confirmed)))
        {
            SetStatus(offline ? "已读取本地快照，没有需要应用的配置变化。" : "从嘉立创读取成功，没有需要应用的配置变化。");
            return;
        }
        var dialog = new SchematicImportWindow(snapshot, plan.Recognition, plan, original, original.SdkPath, offlineUpdate: offline);
        if (await dialog.ShowDialog<bool>(this) != true) return;
        if (!ClockDraftAllowsReplacement("同步原理图")) return;
        if (!hasProject || !ReferenceEquals(project, original) || xlhgc() != expected)
        {
            await ConfirmAsync("工程已修改", "收到原理图后，当前工程又发生了修改，请重新同步。");
            return;
        }
        ProjectConfig next = SchematicSyncPlanner.ApplyUpdate(original, dialog.FinalPlan ?? plan, dialog.SelectedChangeIds);
        HashSet<string> previousErrors = ConfigValidator.Validate(original).Where(d => d.Severity == "错误").Select(d => d.Message).ToHashSet();
        Diagnostic[] introduced = ConfigValidator.Validate(next).Where(d => d.Severity == "错误" && !previousErrors.Contains(d.Message)).ToArray();
        if (introduced.Length > 0)
        {
            await ConfirmAsync("同步结果需要检查", "配置未通过校验，已保留原工程。\n" + string.Join("\n", introduced.Select(e => "• " + e.Message)));
            return;
        }
        project = next;
        bjybg();
        sxqb();
        SetStatus(offline ? "已从本地原理图快照更新配置 · 可以撤销" : "已从嘉立创EDA更新配置 · 可以撤销");
    }

    private async Task ybdrkzwj()
    {
        if (schematicSyncRunning) return;
        var wenjianJi = await StorageProvider.OpenFilePickerAsync(new()
        {
            Title = "导入原理图快照 JSON",
            FileTypeFilter = [new("原理图快照 JSON") { Patterns = ["*.json"] }]
        });
        if (wenjianJi.FirstOrDefault()?.TryGetLocalPath() is not string lujing) return;
        SchematicSnapshot kuaizhao;
        try { kuaizhao = await SchematicUpdateWorkflow.ReadSavedSnapshotAsync(lujing); }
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
        // Only ask about the current project after a real snapshot was selected and the
        // importer accepted its preview. Cancelling the picker or preview changes nothing.
        if (hasProject && !await PrepareForCloseAsync("导入原理图")) return;
        qdgcpz(imported);
        SetStatus("已从嘉立创EDA导入 · 请检查配置后保存工程");
    }
}
