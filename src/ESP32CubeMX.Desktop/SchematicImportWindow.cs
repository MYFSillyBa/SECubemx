using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using ESP32CubeMX.Core;

namespace ESP32CubeMX.Desktop;

internal sealed class SchematicImportWindow : Window
{
    private static readonly IBrush Ink = Ui.Ink, Muted = Ui.Muted, Accent = Ui.Accent, Panel = Ui.Panel, Edge = Ui.Edge, Subtle = Ui.Subtle;
    private readonly SchematicSnapshot snapshot;
    private readonly bool updateMode;
    private readonly bool offlineUpdate;
    private SchematicRecognitionResult recognition;
    private SchematicUpdatePlan? updatePlan;
    private readonly ProjectConfig? currentProject;
    private readonly string sdkPath;
    private readonly Button aiButton=new(){Content="AI 辅助识别",Background=Brush.Parse("#6545B5"),Foreground=Brushes.White,Padding=new Thickness(14,7),CornerRadius=new CornerRadius(7)};
    private readonly TextBlock aiStatus=new(){Foreground=Muted,FontSize=12,TextWrapping=TextWrapping.Wrap};
    private readonly StackPanel aiIssueList=new(){Spacing=5};
    private readonly Expander aiIssues=new(){Header="AI 校验明细",IsVisible=false,IsExpanded=false};
    private readonly CancellationTokenSource lifetime=new();
    private ComboBox? controllerPicker;
    private bool aiBusy,updatingChecks;
    private readonly StackPanel items = new() { Spacing = 10 };
    private readonly TextBlock summary = new() { Foreground = Ink, TextWrapping = TextWrapping.Wrap, FontSize = 13 };
    private readonly TextBlock feedback = new() { Foreground = Muted, FontSize = 12, VerticalAlignment = VerticalAlignment.Center };
    private readonly TextBlock warnings = new() { Foreground = Brush.Parse("#825919"), TextWrapping = TextWrapping.Wrap, FontSize = 12 };
    private readonly Border warningBorder;
    private readonly Button apply;
    private readonly List<(CheckBox Box, SchematicProposal? Proposal, SchematicChange? Change)> options = [];

    public IReadOnlyList<SchematicProposal> SelectedProposals { get; private set; } = [];
    public IReadOnlyList<string> SelectedChangeIds { get; private set; } = [];
    public SchematicRecognitionResult? FinalRecognition { get; private set; }
    public SchematicUpdatePlan? FinalPlan=>updatePlan;

    public SchematicImportWindow(SchematicSnapshot snapshot,SchematicRecognitionResult recognition,SchematicUpdatePlan? updatePlan=null,ProjectConfig? currentProject=null,string sdkPath="",bool offlineUpdate=false)
    {
        this.snapshot = snapshot;
        this.recognition = recognition;
        this.updatePlan = updatePlan;
        this.currentProject=currentProject;
        this.sdkPath=sdkPath;
        updateMode = updatePlan is not null;
        this.offlineUpdate = offlineUpdate && updateMode;
        Title = this.offlineUpdate ? "从保存的快照更新配置" : updateMode ? "从嘉立创EDA更新配置" : "从嘉立创EDA导入原理图";
        Icon = Ui.AppIcon;
        Width = 1000; Height = 760; MinWidth = 820; MinHeight = 560;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        Background = Panel; Foreground = Ink;
        FontFamily = new("Segoe UI Variable Text, Segoe UI, Microsoft YaHei UI");
        warningBorder = new Border
        {
            Background = Brush.Parse("#FFF5DF"), CornerRadius = new CornerRadius(7), Padding = new Thickness(10, 8),
            IsVisible = false, Child = warnings
        };
        apply = new Button
        {
            Content = updateMode ? "应用更新" : "应用导入", Background = Accent, Foreground = Brushes.White, BorderThickness = new Thickness(0),
            Padding = new Thickness(20, 8), CornerRadius = new CornerRadius(8), FontWeight = FontWeight.SemiBold
        };
        apply.Click += OnApply;
        if (!this.offlineUpdate) aiButton.Click+=async(_,_)=>await AnalyzeWithAiAsync();
        Closed+=(_,_)=>{lifetime.Cancel();lifetime.Dispose();};
        Content = gjbj();
        ShowFirstImportOptions();
    }

    private Control gjbj()
    {
        var wangge = new Grid { RowDefinitions = new("Auto,Auto,Auto,*,Auto"), Margin = new Thickness(22), RowSpacing = 8 };
        var biaoti = new StackPanel { Spacing = 4 };
        biaoti.Children.Add(new TextBlock { Text = Title, FontSize = 23, FontWeight = FontWeight.SemiBold, Foreground = Ink });
        string when = snapshot.CapturedAt == DateTimeOffset.MinValue ? "" : snapshot.CapturedAt.ToLocalTime().ToString("yyyy-MM-dd HH:mm");
        string mingcheng = string.IsNullOrWhiteSpace(snapshot.ProjectName) ? "未命名工程" : snapshot.ProjectName;
        string source = offlineUpdate ? $"来源：本地 JSON 快照 · {mingcheng} · 导出时间：{(when.Length == 0 ? "未记录" : when)}" : $"来源：嘉立创EDA {snapshot.ClientVersion} · {mingcheng} · {when}";
        biaoti.Children.Add(new TextBlock { Text = source, Foreground = Muted, FontSize = 12.5, TextWrapping = TextWrapping.Wrap });
        if (offlineUpdate)
            biaoti.Children.Add(new TextBlock { Text = "这是保存的快照，不代表当前 EDA 图纸的最新状态。请核对时间及下方差异，仅应用需要的项目。", Foreground = Muted, FontSize = 12, TextWrapping = TextWrapping.Wrap });
        wangge.Children.Add(biaoti);

        if (!updateMode)
        {
            var kongjian = new Grid { ColumnDefinitions = new("Auto,*"), ColumnSpacing = 12 };
            kongjian.Children.Add(new TextBlock { Text = "ESP32 主控", Foreground = Muted, VerticalAlignment = VerticalAlignment.Center });
            var zuhekuang = new ComboBox { HorizontalAlignment = HorizontalAlignment.Stretch };
            controllerPicker=zuhekuang;
            foreach (var houxuanXiang in recognition.Controllers)
                zuhekuang.Items.Add($"{houxuanXiang.Reference} · {houxuanXiang.DisplayName}");
            int chushiZhi = 0;
            if (recognition.SelectedController is not null)
            {
                for (int xunhuanSuoyin = 0; xunhuanSuoyin < recognition.Controllers.Count; xunhuanSuoyin++)
                    if (recognition.Controllers[xunhuanSuoyin].Reference == recognition.SelectedController.Reference && recognition.Controllers[xunhuanSuoyin].PackageId == recognition.SelectedController.PackageId
                        && recognition.Controllers[xunhuanSuoyin].Target == recognition.SelectedController.Target) chushiZhi = xunhuanSuoyin;
            }
            zuhekuang.SelectedIndex = chushiZhi;
            var zhengju = new TextBlock { Text = recognition.SelectedController?.Evidence ?? "请选择主控", Foreground = Muted, FontSize = 12, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 4, 0, 0) };
            zuhekuang.SelectionChanged += (_, _) =>
            {
                if (zuhekuang.SelectedIndex < 0 || zuhekuang.SelectedIndex >= recognition.Controllers.Count) return;
                recognition = SchematicRecognizer.Recognize(snapshot, recognition.Controllers[zuhekuang.SelectedIndex]);
                zhengju.Text = recognition.SelectedController?.Evidence ?? "";
                aiStatus.Text="";aiIssues.IsVisible=false;aiIssueList.Children.Clear();
                ShowFirstImportOptions();
            };
            var wrap = new StackPanel { Spacing = 0, Children = { zuhekuang, zhengju } };
            Grid.SetColumn(wrap, 1); kongjian.Children.Add(wrap);
            Grid.SetRow(kongjian, 1); wangge.Children.Add(kongjian);
        }
        else
        {
            var yiXuanxiang = recognition.SelectedController;
            var xinxi = new TextBlock
            {
                Text = $"主控：{yiXuanxiang?.Reference} · {yiXuanxiang?.DisplayName}",
                Foreground = Muted, FontSize = 12.5, TextWrapping = TextWrapping.Wrap
            };
            Grid.SetRow(xinxi, 1); wangge.Children.Add(xinxi);
        }

        var aiHang=new Grid{ColumnDefinitions=new("*,Auto"),ColumnSpacing=10};
        aiHang.Children.Add(aiStatus);Grid.SetColumn(aiButton,1);aiHang.Children.Add(aiButton);
        aiIssues.Content=new ScrollViewer{Content=aiIssueList,MaxHeight=150,VerticalScrollBarVisibility=Avalonia.Controls.Primitives.ScrollBarVisibility.Auto};
        var zhaiyaoZhan = new StackPanel { Spacing = 8, Children = { summary,aiHang,aiIssues,warningBorder } };
        Grid.SetRow(zhaiyaoZhan, 2); wangge.Children.Add(zhaiyaoZhan);
        var gundongRongqi = new ScrollViewer { Content = items, VerticalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Auto, Margin = new Thickness(0, 4, 0, 4) };
        Grid.SetRow(gundongRongqi, 3);
        wangge.Children.Add(gundongRongqi);

        var dibu = new Grid { ColumnDefinitions = new("*,Auto"), ColumnSpacing = 14 };
        dibu.Children.Add(feedback);
        var caozuoJi = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10 };
        var saveSnapshot = new Button { Content = "保存原理图快照…", Padding = new Thickness(14, 8), CornerRadius = new CornerRadius(8) };
        saveSnapshot.Click += async (_, _) => await SaveSnapshotAsync(saveSnapshot);
        var cancel = new Button { Content = "取消", Padding = new Thickness(18, 8), CornerRadius = new CornerRadius(8) };
        cancel.Click += (_, _) => Close(false);
        caozuoJi.Children.Add(saveSnapshot); caozuoJi.Children.Add(cancel); caozuoJi.Children.Add(apply);
        Grid.SetColumn(caozuoJi, 1); dibu.Children.Add(caozuoJi);
        Grid.SetRow(dibu, 4); wangge.Children.Add(dibu);
        return wangge;
    }

    private async Task SaveSnapshotAsync(Button button)
    {
        var token=lifetime.Token;
        button.IsEnabled=false;
        try
        {
            var file=await StorageProvider.SaveFilePickerAsync(new()
            {
                Title="保存原理图快照 JSON", SuggestedFileName=SchematicSyncPlanner.MakeProjectName(snapshot.ProjectName)+"-schematic.json",
                DefaultExtension="json",FileTypeChoices=[new("原理图快照 JSON"){Patterns=["*.json"]}]
            });
            if(token.IsCancellationRequested||file?.TryGetLocalPath() is not string path)return;
            await SchematicUpdateWorkflow.SaveSnapshotAsync(snapshot,path,token);
            if(!token.IsCancellationRequested)
                feedback.Text="原理图快照已保存。以后可从该文件导入或更新配置。";
        }
        catch(OperationCanceledException) when(token.IsCancellationRequested){}
        catch(Exception error){if(!token.IsCancellationRequested)feedback.Text="保存快照失败："+error.Message;}
        finally{if(!token.IsCancellationRequested)button.IsEnabled=true;}
    }

    private void ShowFirstImportOptions()
    {
        if (updateMode) { xsgxxxjh(); return; }
        items.Children.Clear(); options.Clear();
        if (recognition.SelectedController is null)
        {
            summary.Text = "未识别到主控。请关闭窗口并检查原理图主控的型号/封装。";
            apply.IsEnabled = false;
            szjgjh(); return;
        }
        var waisheJi = recognition.Proposals.Where(p => p.IsPeripheral).ToArray();
        var yinjiaoJi = recognition.Proposals.Where(p => p.IsPin).ToArray();
        var defaults=SchematicSyncPlanner.DefaultProposalIds(recognition);
        if (waisheJi.Length > 0) AddSection("外设", waisheJi.Select(p => (p.Title, p.Detail, p.Evidence, p.Confidence, OptionAction: (string?)null, Proposal: (SchematicProposal?)p, Change: (SchematicChange?)null, Default: defaults.Contains(p.Id))));
        if (yinjiaoJi.Length > 0) AddSection("引脚", yinjiaoJi.Select(p => (p.Title, p.Detail, p.Evidence, p.Confidence, OptionAction: (string?)null, Proposal: (SchematicProposal?)p, Change: (SchematicChange?)null, Default: defaults.Contains(p.Id))));
        if (recognition.Proposals.Count == 0) items.Children.Add(new TextBlock { Text = "没有可自动应用的配置项。仍可点“应用导入”创建主控和封装工程，随后在软件里手动配置。", Foreground = Muted, TextWrapping = TextWrapping.Wrap });
        gxxzzy();
        apply.IsEnabled=true;sxaian();
        szjgjh();
    }

    private void xsgxxxjh()
    {
        items.Children.Clear(); options.Clear();
        var fangan = updatePlan!;
        var fenzuJi = fangan.Changes.GroupBy(c => c.Category switch{"package"=>"具体型号与存储","peripheral"=>"外设",_=>"引脚"}).OrderBy(g => g.Key == "具体型号与存储"?0:g.Key=="外设"?1:2);
        foreach (var fenzu in fenzuJi)
            AddSection(fenzu.Key, fenzu.Select(c => (c.Title, c.Reason.Length == 0 ? c.Detail : c.Reason + "\n" + c.Detail, c.Evidence, c.Confidence,
                OptionAction: (string?)(c.IsConflict ? "冲突" : c.IsRemoval ? "将移除" : c.Action == "Add" ? "新增" : "更新"),
                Proposal: (SchematicProposal?)null, Change: (SchematicChange?)c, Default: c.DefaultSelected)));
        int defaults = fangan.Changes.Count(c => c.DefaultSelected);
        summary.Text = $"发现 {fangan.Changes.Count} 项差异（其中冲突 {fangan.Changes.Count(c => c.IsConflict)} 项）；默认勾选 {defaults} 项。取消不会修改工程。";
        apply.IsEnabled = fangan.Changes.Count > 0;
        sxaian();
        szjgjh();
    }

    private void szjgjh()
    {
        warnings.Text = string.Join("\n", recognition.Warnings.Select(w => "提示 · " + w));
        warningBorder.IsVisible = recognition.Warnings.Count > 0;
        if (recognition.Warnings.Count == 0) warningBorder.IsVisible = false;
    }

    private void AddSection(string label, IEnumerable<(string Title, string Detail, string Evidence, SchematicConfidence Confidence, string? OptionAction, SchematicProposal? Proposal, SchematicChange? Change, bool Default)> entries)
    {
        var liebiao = entries.ToArray();
        if (liebiao.Length == 0) return;
        items.Children.Add(new TextBlock { Text = label, Foreground = Muted, FontSize = 13, FontWeight = FontWeight.SemiBold, Margin = new Thickness(0, 4, 0, 0) });
        foreach (var entry in liebiao)
        {
            var neirong = new StackPanel { Spacing = 2, MaxWidth = 850 };
            var biaoti = new TextBlock { Text = entry.Title, Foreground = Ink, FontWeight = FontWeight.SemiBold, FontSize = 13.5, TextWrapping = TextWrapping.Wrap };
            neirong.Children.Add(biaoti);
            var badges = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
            badges.Children.Add(Badge(entry.Confidence switch { SchematicConfidence.Confirmed => "确定", SchematicConfidence.Probable => "推测", _ => "未识别" },
                entry.Confidence == SchematicConfidence.Confirmed ? Accent : Brush.Parse("#925B12")));
            if((entry.Proposal??entry.Change?.Incoming)?.Origin=="AI 辅助")badges.Children.Add(Badge("AI 辅助",Brush.Parse("#6545B5")));
            if(entry.Change?.Locked==true)badges.Children.Add(Badge("已锁定",Brush.Parse("#A32B3C")));
            if (entry.OptionAction is not null) badges.Children.Add(Badge(entry.OptionAction, entry.OptionAction == "冲突" ? Brush.Parse("#A32B3C") : Muted));
            neirong.Children.Add(badges);
            if (!string.IsNullOrWhiteSpace(entry.Detail)) neirong.Children.Add(new TextBlock { Text = entry.Detail, Foreground = Ink, FontSize = 12.5, TextWrapping = TextWrapping.Wrap });
            if (!string.IsNullOrWhiteSpace(entry.Evidence)) neirong.Children.Add(new TextBlock { Text = "依据：" + entry.Evidence, Foreground = Muted, FontSize = 11.5, TextWrapping = TextWrapping.Wrap });
            var box = new CheckBox { IsChecked = entry.Default,IsEnabled=entry.Proposal?.IsApplicable!=false&&entry.Change?.Locked!=true,Content = neirong, Margin = new Thickness(0, 0, 0, 10) };
            options.Add((box, entry.Proposal, entry.Change));
            string fenzu=entry.Change?.GroupId??SchematicSyncPlanner.GroupOf(entry.Proposal);
            box.IsCheckedChanged+=(_,_)=>{
                if(updatingChecks)return;
                updatingChecks=true;
                try
                {
                    if(fenzu.Length>0)foreach(var xuanxiang in options.Where(o=>o.Box.IsEnabled&&(o.Change?.GroupId??SchematicSyncPlanner.GroupOf(o.Proposal))==fenzu))
                        xuanxiang.Box.IsChecked=box.IsChecked;
                }
                finally{updatingChecks=false;}
                gxxzzy();
            };
            items.Children.Add(box);
        }
    }

    private void gxxzzy()
    {
        if(updateMode)return;
        var yinjiaoJi=recognition.Proposals.Where(p=>p.IsPin).ToArray();
        int yiquerenXiang=yinjiaoJi.Count(p=>p.Confidence==SchematicConfidence.Confirmed),probable=yinjiaoJi.Count(p=>p.Confidence==SchematicConfidence.Probable),unknown=yinjiaoJi.Count(p=>!p.IsApplicable);
        int yiXuanxiang=options.Count(o=>o.Proposal?.IsPin==true&&o.Box.IsChecked==true),waisheJi=options.Count(o=>o.Proposal?.IsPeripheral==true&&o.Box.IsChecked==true);
        summary.Text=$"已映射 {yinjiaoJi.Length} GPIO · 确定 {yiquerenXiang} · 推测 {probable} · 未识别 {unknown}\n当前勾选 {yiXuanxiang} GPIO / {yinjiaoJi.Length} · 外设 {waisheJi} 项";
    }

    private void sxaian()
    {
        if (offlineUpdate)
        {
            aiButton.IsVisible = false;
            aiButton.IsEnabled = false;
            aiStatus.Text = "离线校验 · 不连接 EDA 或 AI 服务";
            return;
        }
        int shuliang=recognition.Proposals.Count(p=>p.Confidence!=SchematicConfidence.Confirmed);
        bool yipeizhiXiang=AiSettingsStore.Load().IsConfigured;
        aiButton.IsEnabled=!aiBusy&&yipeizhiXiang&&shuliang>0;
        if(string.IsNullOrWhiteSpace(aiStatus.Text))
            aiStatus.Text=yipeizhiXiang?$"{shuliang} 项待确认，可使用已配置的 AI 分析相关原理图网络。":"配置 AI 服务后可辅助识别复杂电路。";
    }

    private async Task AnalyzeWithAiAsync()
    {
        if(offlineUpdate||aiBusy)return;
        var shezhi=AiSettingsStore.Load();
        if(!shezhi.IsConfigured)return;
        aiBusy=true;aiButton.IsEnabled=false;apply.IsEnabled=false;
        if(controllerPicker is not null)controllerPicker.IsEnabled=false;
        aiIssues.IsVisible=false;aiIssueList.Children.Clear();
        aiStatus.Text="正在分析原理图器件、网络和主控功能…";
        try
        {
            var jieguo=await SchematicAiAssistant.AnalyzeAsync(recognition,shezhi,SelectedSdk(),lifetime.Token);
            if(lifetime.IsCancellationRequested)return;
            recognition=jieguo.Recognition;
            if(updateMode&&currentProject is not null)updatePlan=SchematicSyncPlanner.PlanUpdate(currentProject,recognition);
            aiStatus.Text=$"AI 新增或修正 {jieguo.Accepted} 项 · 已有相同结果 {jieguo.Unchanged} 项 · 拒绝 {jieguo.Rejected} 项"+(jieguo.Usage.CacheRate is double sulv?$" · 缓存命中率 {sulv:F1}%":"");
            foreach(var wenti in jieguo.Rejections.Distinct())aiIssueList.Children.Add(new TextBlock{Text=$"{wenti.Item} · {wenti.Reason}",Foreground=Muted,FontSize=12,TextWrapping=TextWrapping.Wrap});
            aiIssues.Header=$"查看 AI 未采用原因（{jieguo.Rejections.Count}）";aiIssues.IsVisible=jieguo.Rejections.Count>0;
            ShowFirstImportOptions();
        }
        catch(OperationCanceledException) when(lifetime.IsCancellationRequested){}
        catch(Exception cuowu){if(!lifetime.IsCancellationRequested)aiStatus.Text="AI 识别失败："+cuowu.Message;}
        finally
        {
            aiBusy=false;
            if(!lifetime.IsCancellationRequested){if(controllerPicker is not null)controllerPicker.IsEnabled=true;apply.IsEnabled=!updateMode||updatePlan?.Changes.Count>0;sxaian();}
        }
    }

    private string SelectedSdk()
    {
        string? mubiao=recognition.SelectedController?.Target;
        if(mubiao is null)return sdkPath;
        if(currentProject is not null)return currentProject.SdkPath;
        if(IdfVersionSupport.SupportsTarget(SdkRunner.ReadVersion(sdkPath),mubiao))return sdkPath;
        return SdkRunner.DiscoverAll().FirstOrDefault(s=>IdfVersionSupport.SupportsTarget(s.Version,mubiao))?.Path??"";
    }

    private bool jcxz(ProjectConfig next,ProjectConfig baseline)
    {
        var jiuXiang=ConfigValidator.Validate(baseline).Where(d=>d.Severity=="错误").Select(d=>d.Message).ToHashSet();
        var cuowuJi=ConfigValidator.Validate(next).Where(d=>d.Severity=="错误"&&!jiuXiang.Contains(d.Message)).ToArray();
        if(cuowuJi.Length==0)return true;
        feedback.Text="配置未通过校验，请调整勾选项。 "+string.Join("；",cuowuJi.Select(d=>d.Message));
        return false;
    }

    private static Control Badge(string text, IBrush color) => new Border
    {
        Background = Subtle, CornerRadius = new CornerRadius(5), Padding = new Thickness(6, 1, 6, 2),
        Child = new TextBlock { Text = text, Foreground = color, FontSize = 11 }
    };

    private void OnApply(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
    {
        if (!updateMode)
        {
            if (recognition.SelectedController is null) return;
            SelectedProposals = options.Where(item => item.Box.IsChecked == true && item.Proposal is not null).Select(item => item.Proposal!).ToArray();
            var empty=SchematicSyncPlanner.CreateProject(recognition,[],SelectedSdk());
            var houxuanXiang=SchematicSyncPlanner.CreateProject(recognition,SelectedProposals,SelectedSdk());
            if(!jcxz(houxuanXiang,empty))return;
            FinalRecognition = recognition;
            Close(true);
            return;
        }
        var ids = options.Where(item => item.Box.IsChecked == true && item.Change is not null).Select(item => item.Change!.Id).ToArray();
        if (ids.Length == 0)
        {
            feedback.Text = "请至少勾选一项差异，或点取消关闭窗口。";
            return;
        }
        SelectedChangeIds = ids;
        if(currentProject is not null&&!jcxz(SchematicSyncPlanner.ApplyUpdate(currentProject,updatePlan!,ids),currentProject))return;
        FinalRecognition = recognition;
        Close(true);
    }
}
