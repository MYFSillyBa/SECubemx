using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using ESP32CubeMX.Core;

namespace ESP32CubeMX.Desktop;

internal sealed partial class Stm32OfficialWindow
{
    private readonly AiUsageCounter _aiUsage = new();
    private readonly List<JsonObject> _aiHistory = [];
    private readonly List<string> _aiTranscript = [];
    private Window? _aiWindow;
    private TextBlock? _aiTranscriptView;
    private TextBlock? _aiUsageView;
    private TextBox? _aiInput;
    private Button? _aiSend;
    private CancellationTokenSource? _aiRequest;
    private string _schematicProjectId = "";
    private string _schematicUuid = "";

    // ------------------------------------------------------------------ AI assistant

    private Task ShowAiAsync()
    {
        if (_aiWindow is not null)
        {
            _aiWindow.Activate();
            return Task.CompletedTask;
        }

        var chuangkou = new Window
        {
            Title = "STM32 AI 配置助手",
            Icon = Ui.AppIcon,
            Width = 760,
            Height = 640,
            MinWidth = 520,
            MinHeight = 420,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Background = Ui.Panel,
            Foreground = Ui.Ink,
            FontFamily = new("Segoe UI Variable Text, Segoe UI, Microsoft YaHei UI")
        };

        var transcript = new TextBlock
        {
            TextWrapping = TextWrapping.Wrap,
            Foreground = Ui.Ink,
            FontSize = 13,
            Margin = new Thickness(16, 12, 16, 12)
        };
        var scroll = new ScrollViewer
        {
            Content = transcript,
            VerticalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled
        };

        var usage = new TextBlock { Foreground = Ui.Muted, FontSize = 11.5, VerticalAlignment = VerticalAlignment.Center };
        var shuru = new TextBox
        {
            Watermark = "描述需要的 STM32 配置，例如：USART1 异步 115200，PA9/PA10",
            AcceptsReturn = true,
            TextWrapping = TextWrapping.Wrap,
            MinHeight = 64,
            MaxHeight = 140
        };
        var send = new Button
        {
            Content = "发送",
            Background = Brush.Parse("#6545B5"),
            Foreground = Brushes.White,
            BorderThickness = new Thickness(0),
            CornerRadius = new CornerRadius(8),
            Padding = new Thickness(16, 8),
            FontWeight = FontWeight.SemiBold
        };
        var clear = new Button { Content = "清空对话", Padding = new Thickness(12, 8), CornerRadius = new CornerRadius(8) };
        var shezhi = new Button { Content = "AI 设置", Padding = new Thickness(12, 8), CornerRadius = new CornerRadius(8) };

        var bottom = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("*,Auto"),
            RowDefinitions = new RowDefinitions("Auto,Auto"),
            Margin = new Thickness(16, 0, 16, 14),
            ColumnSpacing = 8,
            RowSpacing = 8
        };
        Grid.SetColumnSpan(shuru, 2);
        bottom.Children.Add(shuru);
        Grid.SetRow(send, 1);
        Grid.SetColumn(send, 1);
        bottom.Children.Add(send);
        var dibu = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, VerticalAlignment = VerticalAlignment.Center };
        dibu.Children.Add(usage);
        dibu.Children.Add(clear);
        dibu.Children.Add(shezhi);
        Grid.SetRow(dibu, 1);
        bottom.Children.Add(dibu);

        var gen = new Grid { RowDefinitions = new RowDefinitions("*,Auto") };
        gen.Children.Add(scroll);
        Grid.SetRow(bottom, 1);
        gen.Children.Add(bottom);
        chuangkou.Content = gen;

        _aiWindow = chuangkou;
        _aiTranscriptView = transcript;
        _aiUsageView = usage;
        _aiInput = shuru;
        _aiSend = send;

        send.Click += async (_, _) => await SendAiAsync();
        shuru.KeyDown += async (_, e) =>
        {
            if (e.Key == Avalonia.Input.Key.Enter && !e.KeyModifiers.HasFlag(Avalonia.Input.KeyModifiers.Shift))
            {
                e.Handled = true;
                await SendAiAsync();
            }
        };
        clear.Click += (_, _) => ClearAiConversation();
        shezhi.Click += (_, _) => OpenAiSettings();
        chuangkou.Closed += (_, _) =>
        {
            _aiRequest?.Cancel();
            _aiWindow = null;
            _aiTranscriptView = null;
            _aiUsageView = null;
            _aiInput = null;
            _aiSend = null;
        };

        RenderAiTranscript();
        chuangkou.Show(this);
        return Task.CompletedTask;
    }

    private void OpenAiSettings()
    {
        var chuangkou = new Window
        {
            Title = "AI 配置",
            Icon = Ui.AppIcon,
            Width = 620,
            SizeToContent = SizeToContent.Height,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Background = Ui.Panel,
            Foreground = Ui.Ink,
            FontFamily = new("Segoe UI Variable Text, Segoe UI, Microsoft YaHei UI")
        };
        var cts = new CancellationTokenSource();
        chuangkou.Closed += (_, _) => cts.Cancel();
        chuangkou.Content = new AiSettingsPage(() => chuangkou.Close(), cts.Token);
        chuangkou.Show(this);
    }

    private void ClearAiConversation()
    {
        _aiHistory.Clear();
        _aiTranscript.Clear();
        RenderAiTranscript();
    }

    private void RenderAiTranscript()
    {
        if (_aiTranscriptView is null) return;
        _aiTranscriptView.Text = _aiTranscript.Count == 0
            ? "向助手描述需要的 STM32 配置。助手会读取当前器件、外设与时钟信息，并在应用前由 STM32CubeMX 校验。"
            : string.Join("\n\n", _aiTranscript);
        if (_aiUsageView is not null)
        {
            var rate = _aiUsage.CacheRate;
            _aiUsageView.Text = $"请求 {_aiUsage.Requests} · 输入 {_aiUsage.InputTokens} · 输出 {_aiUsage.OutputTokens}"
                + (rate.HasValue ? $" · 缓存命中 {rate.Value:0.0}%" : "");
        }
    }

    private void AppendAi(string role, string text)
    {
        _aiTranscript.Add($"[{role}] {text}");
        RenderAiTranscript();
    }

    private async Task SendAiAsync()
    {
        if (_aiInput is null || _aiSend is null) return;
        var wenben = _aiInput.Text?.Trim() ?? "";
        if (wenben.Length == 0) return;

        var shezhi = AiSettingsStore.Load();
        if (!shezhi.IsConfigured)
        {
            AppendAi("系统", "尚未配置 AI 服务。请先在“AI 设置”中填写 API 地址与模型。");
            return;
        }

        _aiInput.Text = "";
        AppendAi("你", wenben);
        _aiHistory.Add(new JsonObject { ["role"] = "user", ["content"] = wenben });

        _aiRequest?.Cancel();
        _aiRequest = new CancellationTokenSource();
        var lingpai = _aiRequest.Token;
        _aiSend.IsEnabled = false;

        try
        {
            using var kehuduan = new AiApiClient(shezhi);
            var tools = Stm32OfficialAssistance.BuildToolSchema();
            var messages = new List<JsonObject> { BuildSystemMessage() };
            messages.AddRange(_aiHistory);

            for (var round = 0; round < 6; round++)
            {
                var reply = await kehuduan.CompleteAsync(messages, tools, lingpai);
                _aiUsage.Add(reply.Usage);
                RenderAiTranscript();

                if (reply.Calls.Count == 0)
                {
                    var neirong = reply.Message["content"]?.GetValue<string>() ?? "";
                    if (neirong.Length > 0) AppendAi("助手", neirong);
                    _aiHistory.Add(reply.Message);
                    break;
                }

                _aiHistory.Add(reply.Message);
                messages.Add(reply.Message);

                foreach (var call in reply.Calls)
                {
                    var jieguo = await HandleAiToolAsync(call, lingpai);
                    var toolMessage = new JsonObject
                    {
                        ["role"] = "tool",
                        ["tool_call_id"] = call.Id,
                        ["content"] = jieguo
                    };
                    _aiHistory.Add(toolMessage);
                    messages.Add(toolMessage);
                }
            }
        }
        catch (OperationCanceledException)
        {
            AppendAi("系统", "请求已取消。");
        }
        catch (Exception ex)
        {
            AppendAi("系统", "AI 请求失败：" + ex.Message);
        }
        finally
        {
            if (_aiSend is not null) _aiSend.IsEnabled = true;
        }
    }

    private JsonObject BuildSystemMessage()
    {
        var builder = new StringBuilder();
        builder.AppendLine("你是 STM32CubeMX 官方配置助手。只能通过提供的工具读取器件信息或提交结构化动作。");
        builder.AppendLine("不要输出 shell 命令、文件路径或任何外部配置。若需求不明确，请先向用户提问。");
        if (device is not null)
        {
            builder.AppendLine($"当前器件：{device.Entry.ReferenceName}（{device.Entry.DescriptorName}），封装 {device.Entry.Package}，系列 {device.Entry.Family}。");
            builder.AppendLine("外设实例：" + string.Join(", ", device.Peripherals.Select(p => p.Instance)));
        }
        if (project is not null)
        {
            builder.AppendLine($"当前工程：{project.Name}，动作数 {project.Actions.Count}。");
            var recent = project.Actions.TakeLast(20).Select(Stm32ActionRules.RenderAction);
            builder.AppendLine("最近动作：" + string.Join(" | ", recent));
        }
        return new JsonObject { ["role"] = "system", ["content"] = builder.ToString() };
    }

    private async Task<string> HandleAiToolAsync(AiToolCall call, CancellationToken token)
    {
        try
        {
            using var args = JsonDocument.Parse(string.IsNullOrWhiteSpace(call.Arguments) ? "{}" : call.Arguments);
            switch (call.Name)
            {
                case "get_device":
                    return DescribeDevice();
                case "get_peripheral":
                    return DescribePeripheral(args.RootElement);
                case "get_clock":
                    return DescribeClock();
                case "propose_actions":
                    return await ProposeActionsAsync(args.RootElement, token);
                default:
                    return $"{{\"error\":\"Unknown tool '{call.Name}'.\"}}";
            }
        }
        catch (Exception ex)
        {
            return JsonSerializer.Serialize(new { error = ex.Message });
        }
    }

    private string DescribeDevice()
    {
        if (device is null) return JsonSerializer.Serialize(new { error = "No device selected." });
        var pins = device.Pins.Select(p => new
        {
            p.Name,
            p.Position,
            p.Type,
            Signals = p.Signals.Select(s => new { s.Name, s.Alternate }).ToArray()
        }).ToArray();
        return JsonSerializer.Serialize(new
        {
            reference = device.Entry.ReferenceName,
            descriptor = device.Entry.DescriptorName,
            package = device.Entry.Package,
            family = device.Entry.Family,
            peripherals = device.Peripherals.Select(p => p.Instance).ToArray(),
            pins
        });
    }

    private string DescribePeripheral(JsonElement args)
    {
        if (device is null) return JsonSerializer.Serialize(new { error = "No device selected." });
        var shili = args.TryGetProperty("instance", out var zhi) && zhi.ValueKind == JsonValueKind.String ? zhi.GetString() ?? "" : "";
        var ip = device.Peripherals.FirstOrDefault(p => string.Equals(p.Instance, shili, StringComparison.OrdinalIgnoreCase));
        if (ip is null) return JsonSerializer.Serialize(new { error = $"Peripheral '{shili}' not found." });
        var profile = database.LoadProfile(ip);
        return JsonSerializer.Serialize(new
        {
            instance = ip.Instance,
            ip = ip.Name,
            modes = profile.Modes.Select(m => new { m.Name, m.Signals }).ToArray(),
            parameters = profile.Parameters.Select(p => new
            {
                p.Name,
                p.DefaultValue,
                p.Minimum,
                p.Maximum,
                choices = p.Choices.Select(c => c.Value).ToArray()
            }).ToArray()
        });
    }

    private string DescribeClock()
    {
        if (device is null) return JsonSerializer.Serialize(new { error = "No device selected." });
        var graph = database.LoadClock(device);
        return JsonSerializer.Serialize(new
        {
            name = graph.Name,
            nodes = graph.Nodes.Select(n => new { n.Id, n.Kind, n.Parameter, n.Enable }).ToArray()
        });
    }

    private async Task<string> ProposeActionsAsync(JsonElement args, CancellationToken token)
    {
        if (device is null || project is null)
            return JsonSerializer.Serialize(new { error = "No STM32 project is open." });

        if (!args.TryGetProperty("actions", out var actionsElement) || actionsElement.ValueKind != JsonValueKind.Array)
            return JsonSerializer.Serialize(new { error = "propose_actions requires an actions array." });

        var caozuoJi = new List<Stm32OfficialAction>();
        var parseErrors = new List<string>();
        foreach (var xiangmuXiang in actionsElement.EnumerateArray())
        {
            if (Stm32OfficialAssistance.TryParseAction(xiangmuXiang, out var caozuo, out var cuowu) && caozuo is not null)
                caozuoJi.Add(caozuo);
            else
                parseErrors.Add(cuowu);
        }

        if (parseErrors.Count > 0)
            return JsonSerializer.Serialize(new { error = "Invalid actions.", details = parseErrors });

        var validationErrors = Stm32OfficialAssistance.ValidateActions(device, database, caozuoJi);
        if (validationErrors.Count > 0)
            return JsonSerializer.Serialize(new { error = "Actions failed official validation.", details = validationErrors });

        var fingerprint = Stm32OfficialProjectStore.Fingerprint(project);
        var houxuanXiang = Stm32OfficialProjectStore.Clone(project);
        houxuanXiang.Actions.AddRange(caozuoJi);

        var run = await engine.ValidateAsync(houxuanXiang, null, token);
        if (!run.Succeeded)
        {
            var reasons = run.Errors.Count > 0 ? run.Errors : ["Native validation rejected the candidate configuration."];
            AppendAi("系统", "候选配置未通过原生校验：" + string.Join("；", reasons));
            return JsonSerializer.Serialize(new { error = "Native validation failed.", details = reasons });
        }

        if (project is null || Stm32OfficialProjectStore.Fingerprint(project) != fingerprint)
        {
            AppendAi("系统", "工程在 AI 处理期间已发生变化，候选配置未应用。");
            return JsonSerializer.Serialize(new { error = "Workspace changed while validating; candidate discarded." });
        }

        if(!AddActions(caozuoJi))return JsonSerializer.Serialize(new { error = "Native validation rejected the actions; workspace unchanged." });
        AppendAi("系统", $"已应用 {caozuoJi.Count} 个动作：" + string.Join("；", caozuoJi.Select(Stm32ActionRules.RenderAction)));
        return JsonSerializer.Serialize(new { applied = caozuoJi.Count });
    }

    // ------------------------------------------------------------------ schematic import

    private async Task ImportSchematicAsync(bool live)
    {
        if (device is null || project is null)
        {
            await MessageAsync("导入原理图", "请先选择 STM32 器件并打开工程。");
            return;
        }

        SchematicSnapshot? kuaizhao = null;
        if (live)
        {
            kuaizhao = await ReadLiveSnapshotAsync();
        }
        else
        {
            var wenjianJi = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
            {
                Title = "选择原理图快照 JSON",
                AllowMultiple = false,
                FileTypeFilter = [new FilePickerFileType("原理图快照") { Patterns = ["*.json"] }]
            });
            var wenjian = wenjianJi.FirstOrDefault();
            if (wenjian is null) return;
            try
            {
                var jsonShuju = await File.ReadAllTextAsync(wenjian.Path.LocalPath);
                kuaizhao = SchematicSnapshotReader.Parse(jsonShuju);
            }
            catch (Exception ex)
            {
                await MessageAsync("导入原理图", "读取快照失败：" + ex.Message);
                return;
            }
        }

        if (kuaizhao is null) return;

        _schematicProjectId = kuaizhao.ProjectId;
        _schematicUuid = kuaizhao.SchematicUuid;

        Stm32OfficialAssistance.SchematicImportPlan plan;
        try
        {
            plan = Stm32OfficialAssistance.BuildImportPlan(kuaizhao, device, database);
        }
        catch (Exception ex)
        {
            await MessageAsync("导入原理图", ex.Message);
            return;
        }

        var yiXuanxiang = await ShowImportPreviewAsync(plan);
        if (yiXuanxiang is null || yiXuanxiang.Count == 0) return;

        var caozuoJi = new List<Stm32OfficialAction>();
        var existingPins = ExistingPinAssignments(project);
        var conflicts = new List<string>();

        foreach (var pipeiJieguo in yiXuanxiang)
        {
            if (existingPins.TryGetValue(pipeiJieguo.CanonicalPin, out var existing) && !string.IsNullOrWhiteSpace(existing))
            {
                if (!string.Equals(existing, pipeiJieguo.Signal, StringComparison.OrdinalIgnoreCase))
                    conflicts.Add($"{pipeiJieguo.CanonicalPin}: 保留手动配置 {existing}（原理图 {pipeiJieguo.Signal}）");
                continue;
            }

            if (!string.IsNullOrWhiteSpace(pipeiJieguo.Mode) && !string.IsNullOrWhiteSpace(pipeiJieguo.Peripheral))
                caozuoJi.Add(new Stm32OfficialAction(Stm32OfficialActionKind.Mode, pipeiJieguo.Peripheral, pipeiJieguo.Mode));
            caozuoJi.Add(new Stm32OfficialAction(Stm32OfficialActionKind.Pin, pipeiJieguo.CanonicalPin, pipeiJieguo.Signal));
        }

        if (caozuoJi.Count == 0)
        {
            await MessageAsync("导入原理图", conflicts.Count > 0
                ? "没有可应用的新引脚。\n" + string.Join("\n", conflicts)
                : "没有可应用的引脚。");
            return;
        }

        var fingerprint = Stm32OfficialProjectStore.Fingerprint(project);
        var houxuanXiang = Stm32OfficialProjectStore.Clone(project);
        houxuanXiang.Actions.AddRange(caozuoJi);

        var run = await engine.ValidateAsync(houxuanXiang);
        if (!run.Succeeded)
        {
            var reasons = run.Errors.Count > 0 ? run.Errors : ["STM32CubeMX 拒绝了候选配置。"];
            await MessageAsync("导入原理图", "候选配置未通过原生校验：\n" + string.Join("\n", reasons));
            return;
        }

        if (project is null || Stm32OfficialProjectStore.Fingerprint(project) != fingerprint)
        {
            await MessageAsync("导入原理图", "工程在导入期间已发生变化，未应用任何更改。");
            return;
        }

        if(!AddActions(caozuoJi)){await MessageAsync("导入原理图","原生规则不支持此配置，工程未修改。");return;}
        var summary = $"已应用 {caozuoJi.Count} 个动作。";
        if (conflicts.Count > 0) summary += "\n保留的手动配置：\n" + string.Join("\n", conflicts);
        await MessageAsync("导入原理图", summary);
    }

    private async Task<SchematicSnapshot?> ReadLiveSnapshotAsync()
    {
        await using var fuwuqi = SchematicConnectorServer.Start();
        var wait = new SchematicWaitWindow(fuwuqi.Port);
        using var cts = new CancellationTokenSource(TimeSpan.FromMinutes(5));
        wait.Closed += (_, _) => cts.Cancel();
        wait.Show(this);
        try
        {
            var jsonShuju = await fuwuqi.WaitForSnapshotAsync(cts.Token);
            wait.Close();
            return SchematicSnapshotReader.Parse(jsonShuju);
        }
        catch (OperationCanceledException)
        {
            wait.Close();
            return null;
        }
        catch (Exception ex)
        {
            wait.Close();
            await MessageAsync("导入原理图", "连接失败：" + ex.Message);
            return null;
        }
    }

    private async Task<List<Stm32OfficialAssistance.PinMatch>?> ShowImportPreviewAsync(Stm32OfficialAssistance.SchematicImportPlan plan)
    {
        var chuangkou = new Window
        {
            Title = "原理图导入预览",
            Icon = Ui.AppIcon,
            Width = 760,
            Height = 620,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Background = Ui.Panel,
            Foreground = Ui.Ink,
            FontFamily = new("Segoe UI Variable Text, Segoe UI, Microsoft YaHei UI")
        };

        var liebiao = new StackPanel { Spacing = 6, Margin = new Thickness(16) };
        var checks = new List<(CheckBox Box, Stm32OfficialAssistance.PinMatch Match)>();

        liebiao.Children.Add(new TextBlock { Text = $"控制器：{plan.Controller.Reference}（{plan.Controller.Name}）", FontWeight = FontWeight.SemiBold });

        foreach (var match in plan.Confirmed)
        {
            var box = new CheckBox { IsChecked = true, Content = $"{match.CanonicalPin} → {match.Signal}  [{match.Net}]  ({match.Reason})" };
            checks.Add((box, match));
            liebiao.Children.Add(box);
        }

        if (plan.Ambiguous.Count > 0)
        {
            liebiao.Children.Add(new TextBlock { Text = "存在歧义（默认不勾选）：", Foreground = Brush.Parse("#A32B3C"), Margin = new Thickness(0, 8, 0, 0) });
            foreach (var match in plan.Ambiguous)
            {
                var box = new CheckBox { IsChecked = false, Content = $"{match.CanonicalPin} → {match.Signal}  [{match.Net}]  ({match.Reason})" };
                checks.Add((box, match));
                liebiao.Children.Add(box);
            }
        }

        if (plan.Unidentified.Count > 0)
        {
            liebiao.Children.Add(new TextBlock { Text = "未识别：", Foreground = Ui.Muted, Margin = new Thickness(0, 8, 0, 0) });
            foreach (var xiangmuXiang in plan.Unidentified)
                liebiao.Children.Add(new TextBlock { Text = xiangmuXiang, Foreground = Ui.Muted, FontSize = 12, TextWrapping = TextWrapping.Wrap });
        }

        var scroll = new ScrollViewer { Content = liebiao, VerticalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Auto };

        var apply = new Button { Content = "应用所选", Background = Brush.Parse("#6545B5"), Foreground = Brushes.White, BorderThickness = new Thickness(0), CornerRadius = new CornerRadius(8), Padding = new Thickness(16, 8) };
        var skip = new Button { Content = "跳过", Padding = new Thickness(16, 8), CornerRadius = new CornerRadius(8) };
        var anniuJi = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Spacing = 8, Margin = new Thickness(16, 0, 16, 14) };
        anniuJi.Children.Add(skip);
        anniuJi.Children.Add(apply);

        var gen = new Grid { RowDefinitions = new RowDefinitions("*,Auto") };
        gen.Children.Add(scroll);
        Grid.SetRow(anniuJi, 1);
        gen.Children.Add(anniuJi);
        chuangkou.Content = gen;

        List<Stm32OfficialAssistance.PinMatch>? jieguo = null;
        apply.Click += (_, _) =>
        {
            jieguo = checks.Where(c => c.Box.IsChecked == true).Select(c => c.Match).ToList();
            chuangkou.Close();
        };
        skip.Click += (_, _) => chuangkou.Close();

        await chuangkou.ShowDialog(this);
        return jieguo;
    }

    private static Dictionary<string, string> ExistingPinAssignments(Stm32OfficialProject project)
    {
        var jieguo = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var caozuo in project.Actions)
        {
            if (caozuo.Kind == Stm32OfficialActionKind.ClearPinout) jieguo.Clear();
            else if (caozuo.Kind == Stm32OfficialActionKind.Pin)
            {
                if (string.IsNullOrWhiteSpace(caozuo.Name)) jieguo.Remove(caozuo.Target);
                else jieguo[caozuo.Target] = caozuo.Name;
            }
        }
        return jieguo;
    }
}
