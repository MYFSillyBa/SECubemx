using System.Collections.ObjectModel;
using System.Text;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Templates;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using Avalonia.VisualTree;
using ESP32CubeMX.Core;

namespace ESP32CubeMX.Desktop;

internal sealed partial class Stm32OfficialWindow : Window
{
    private readonly Stm32OfficialDatabase database;
    private Stm32Hal2Catalog? hal2Catalog;
    private readonly Stm32NativeEngine engine;
    private Stm32OfficialProject? project;
    private Stm32OfficialDevice? device;
    private string? projectFile;
    private string? previewOriginalFile;
    private static bool InManagedGenerationDirectory(string path)
    {
        var wenjianjia=Path.GetDirectoryName(Path.GetFullPath(path));
        return wenjianjia is not null && File.Exists(Path.Combine(wenjianjia,".secubemx-native","manifest.json"));
    }
    private string? selectedPin;
    private string? selectedIp;
    private string? selectedClock;
    private string generatedDirectory = "";
    private string lastLog = "";
    private IReadOnlyList<string> lastErrors = [];
    private bool dirty;
    private CancellationTokenSource? operation;
    private readonly Stack<Stm32OfficialProject> undo = new(), redo = new();

    private readonly TextBlock statusText = new() { Foreground = Ui.Muted, FontSize = 12, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };
    private readonly TextBlock titleText = new() { FontSize = 15, FontWeight = FontWeight.SemiBold, Foreground = Ui.Ink };
    private readonly TextBlock subtitleText = new() { FontSize = 11.5, Foreground = Ui.Muted };
    private readonly ContentControl pageHost = new();
    private readonly List<Button> navButtons = [];
    private readonly List<Button> toolbarButtons = [];
    private Button? cancelButton;
    private string activePage = "pins";
    private bool busy;
    private bool closingApproved;

    public Stm32OfficialWindow(Stm32OfficialDatabase db, string? path = null):this(db,path,null){}
    public Stm32OfficialWindow(Stm32OfficialDatabase db,string? path,Stm32Hal2Catalog? hal2)
    {
        database = db ?? throw new ArgumentNullException(nameof(db));hal2Catalog=hal2;
        engine = new Stm32NativeEngine(database);
        Title = "SECubemx — STM32 原生配置";
        Icon = Ui.AppIcon;
        Width = 1500; Height = 900; MinWidth = 1100; MinHeight = 700;
        Background = Ui.Page; Foreground = Ui.Ink;
        FontFamily = new("Segoe UI Variable Text, Segoe UI, Microsoft YaHei UI");
        Content = gjwk();
        Closing += OnClosingAsync;
        Opened += async (_, _) => await ybcsh(path);
    }

    private bool IsVerified => project is not null && project.ValidationSource=="Native" && !string.IsNullOrEmpty(project.VerifiedIoc)
        && string.Equals(project.VerifiedFingerprint, Stm32OfficialProjectStore.Fingerprint(project), StringComparison.Ordinal);

    private IReadOnlyDictionary<string, string> IocValues =>
        project is null || string.IsNullOrEmpty(project.VerifiedIoc)
            ? new Dictionary<string, string>(StringComparer.Ordinal)
            : Stm32IocDocument.Parse(project.VerifiedIoc);

    private IReadOnlyDictionary<string, string> PinAssignments => project is null ? new Dictionary<string,string>() : Stm32OfficialPinEditing.Assignments(project);

    private Control gjwk()
    {
        var gen = new Grid { RowDefinitions = new("Auto,Auto,Auto,*,28") };
        gen.Children.Add(gjppq());
        var gongjulan = gjgjl(); Grid.SetRow(gongjulan, 1); gen.Children.Add(gongjulan);
        var nav = gjdh(); Grid.SetRow(nav, 2); gen.Children.Add(nav);
        Grid.SetRow(pageHost, 3); gen.Children.Add(pageHost);
        var dibu = new Border
        {
            Background = Brush.Parse("#F1F6F8"), BorderBrush = Ui.Edge, BorderThickness = new Thickness(0, 1, 0, 0),
            Padding = new Thickness(12, 4), Child = statusText
        };
        Grid.SetRow(dibu, 4); gen.Children.Add(dibu);
        return gen;
    }

    private Control gjppq()
    {
        var wangge = new Grid { ColumnDefinitions = new("*,Auto"), Margin = new Thickness(16, 10) };
        var logo = new Border
        {
            Width = 36, Height = 36, CornerRadius = new CornerRadius(9), Background = Brushes.Transparent,
            Child = new Image { Source = Ui.AppBitmap, Stretch = Stretch.Uniform }, ClipToBounds = true
        };
        var biaoji = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10, VerticalAlignment = VerticalAlignment.Center };
        biaoji.Children.Add(logo);
        biaoji.Children.Add(new StackPanel { Spacing = 1, VerticalAlignment = VerticalAlignment.Center, Children = { titleText, subtitleText } });
        wangge.Children.Add(biaoji);
        var back = cjan("返回", async () => { Close(); await Task.CompletedTask; });
        back.HorizontalAlignment = HorizontalAlignment.Right; back.VerticalAlignment = VerticalAlignment.Center;
        Grid.SetColumn(back, 1); wangge.Children.Add(back);
        return new Border { Background = Brush.Parse("#F7FBFC"), BorderBrush = Ui.Edge, BorderThickness = new Thickness(0, 0, 0, 1), Child = wangge };
    }

    private Control gjgjl()
    {
        var wangge = new Grid { ColumnDefinitions = new("*,Auto"), Margin = new Thickness(10, 7) };
        var caozuoJi = new WrapPanel { Orientation = Orientation.Horizontal };
        void Add(Button b) { b.Margin = new Thickness(0, 0, 6, 0); toolbarButtons.Add(b); caozuoJi.Children.Add(b); }
        Add(cjan("新建", ybxjgc));
        Add(cjan("打开", ybdkgc));
        Add(cjan("保存", ybbcgc)); Add(cjan("另存为…",async()=>{await SaveProjectAsAsync(true); }));
        Add(cjan("撤销", UndoAsync));
        Add(cjan("重做", RedoAsync));
        Add(cjan("校验", ybjy, true));
        Add(cjan("导出 IOC", ybdcioc));
        Add(cjan("生成", GenerateAsync, true));
        Add(cjan("AI自动配置",()=>bhdclmsjh("AI 自动配置")?Task.CompletedTask:ybxsai()));
        Add(cjan("从嘉立创导入",()=>bhdclmsjh("导入原理图")?Task.CompletedTask:ImportSchematicAsync(false)));
        Add(cjan("嘉立创实时导入",()=>bhdclmsjh("实时导入原理图")?Task.CompletedTask:ImportSchematicAsync(true)));
        cancelButton = cjan("取消操作", CancelOperationAsync);
        cancelButton.IsVisible = false; cancelButton.Margin = new Thickness(0, 0, 6, 0);
        caozuoJi.Children.Add(cancelButton);
        wangge.Children.Add(caozuoJi);
        var badge = new Border
        {
            Background = Brush.Parse("#EAF6FA"), BorderBrush = Ui.Accent, BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(7), Padding = new Thickness(10, 4), VerticalAlignment = VerticalAlignment.Center,
            Child = new TextBlock { Text = "STM32 官方数据库", Foreground = Ui.Accent, FontSize = 12, FontWeight = FontWeight.SemiBold }
        };
        Grid.SetColumn(badge, 1); wangge.Children.Add(badge);
        return new Border { Background = Ui.Panel, BorderBrush = Ui.Edge, BorderThickness = new Thickness(0, 0, 0, 1), Child = wangge };
    }

    private Control gjdh()
    {
        var wangge = new Grid { ColumnDefinitions = new("*,*,*,*,*,*"), Margin = new Thickness(8, 6, 8, 0) };
        var tiaomuJi = new (string Key, string Label, IBrush Color)[]
        {
            ("pins", "引脚与配置", Brush.Parse("#166B85")),
            ("clock", "时钟配置", Brush.Parse("#2E7D5B")),
            ("project", "工程管理", Brush.Parse("#8A6416")),
            ("tools", "工具", Brush.Parse("#6B4E9B")),
            ("components", "组件管理", Brush.Parse("#B0562A")),
            ("dev", "开发与验证", Brush.Parse("#3A5A8C"))
        };
        for (var xunhuanSuoyin = 0; xunhuanSuoyin < tiaomuJi.Length; xunhuanSuoyin++)
        {
            var e = tiaomuJi[xunhuanSuoyin];
            var anniu = new Button
            {
                Content = e.Label, HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Center,
                Padding = new Thickness(8, 8), CornerRadius = new CornerRadius(7), BorderThickness = new Thickness(0),
                Background = e.Color, Foreground = Brushes.White, FontSize = 13, FontWeight = FontWeight.SemiBold, Margin = new Thickness(3, 0)
            };
            anniu.Click += async (_, _) => await ybqhym(e.Key);
            navButtons.Add(anniu);
            Grid.SetColumn(anniu, xunhuanSuoyin); wangge.Children.Add(anniu);
        }
        return wangge;
    }

    private async Task ybqhym(string key)
    {
        if (busy || (key!="pins"&&bhdclmsjh("切换工作区"))) return;
        activePage = key;
        RefreshWorkspace();
        await Task.CompletedTask;
    }

    private void RefreshWorkspace()
    {
        if (project is null || device is null)
        {
            sfyjgzq();pageHost.Content = gjxzq();
            titleText.Text = "SECubemx · STM32 原生配置";
            subtitleText.Text = "请选择精确的 STM32 型号";
            return;
        }
        titleText.Text = $"SECubemx · {device.Entry.ReferenceName}";
        subtitleText.Text = $"{device.Entry.Family} · {device.Entry.Line} · {device.Entry.Package}";
        if (NeedsTrustZoneChoice())
        {
            sfyjgzq();pageHost.Content=BuildTrustZoneChoice();
            Title=$"SECubemx · {device.Entry.ReferenceName} · 选择工程配置";
            return;
        }
        if(TryReusePinWorkspace()){Title=$"SECubemx — {project.Name}{(dirty ? " *" : "")}"+BatchTitleSuffix;return;}
        sfyjgzq();
        pageHost.Content = activePage switch
        {
            "clock" => gjszpz(),
            "project" => BuildProjectManagement(),
            "tools" => gjgjq(),
            "components" => gjzjq(),
            "dev" => BuildDevelopment(),
            _ => BuildPinConfiguration()
        };
        Title = $"SECubemx — {project.Name}{(dirty ? " *" : "")}"+BatchTitleSuffix;
    }

    private async Task ybcsh(string? path)
    {
        try
        {
            if (!string.IsNullOrWhiteSpace(path) && File.Exists(path))
            {
                var loaded=Stm32ProjectRouting.LoadOfficial(path,database);
                project=loaded.Project;
                projectFile=loaded.IsOfficialJson&&project.ValidationSource=="Native"&&!InManagedGenerationDirectory(path)?path:null;
                previewOriginalFile=projectFile is null?path:null;
                device = database.LoadDevice(project.DeviceId);
                dirty = false;
                RefreshWorkspace();
                szzt("已载入工程，正在本地原生校验以获取本地静态配置…");
                if(await ybjy()) RecentProjectStore.Default.Remember(path,ProjectHistoryKind.Stm32,project.Name);
            }
            else
            {
                RefreshWorkspace();
                szzt("请选择精确的 STM32 型号。");
            }
        }
        catch (Exception yichang)
        {
            project = null; device = null;
            RefreshWorkspace();
            await MessageAsync("初始化失败", yichang.Message);
        }
    }

    private Control gjxzq()=>new Stm32CatalogPicker(database,hal2Catalog,ybcjgc,
        async (source,entry,exact)=>await new Stm32Hal2DeviceWindow(source,entry,initialOrderCode:exact).ShowDialog(this),catalogChanged:source=>hal2Catalog=source);
    private async Task ybcjgc(Stm32DeviceEntry entry)
    {
        try
        {
            var dev = await Task.Run(() => database.LoadDevice(entry));
            guanliCaogao=null; shizhongFanganA=null;
            device = dev;
            project = Stm32OfficialProjectStore.Create(entry);
            czplmszt();
            projectFile = null; previewOriginalFile=null; dirty = false; undo.Clear(); redo.Clear();
            selectedPin = null; selectedIp = null; selectedClock = null;
            RefreshWorkspace();
            szzt("已创建工程，正在本地原生校验以获取本地静态配置…");
            await ybjy();
        }
        catch (Exception yichang) { await MessageAsync("创建工程失败", yichang.Message); }
    }

    private async Task ybxjgc()
    {
        if (!await ConfirmDiscardAsync()) return;
        guanliCaogao=null; shizhongFanganA=null;
        project = null; device = null; projectFile = null; previewOriginalFile=null; dirty = false; undo.Clear(); redo.Clear();
        czplmszt();
        RefreshWorkspace();
        szzt("请选择精确的 STM32 型号。");
    }

    private async Task ybdkgc()
    {
        if (!await ConfirmDiscardAsync()) return;
        var wenjianJi = await StorageProvider.OpenFilePickerAsync(ProjectFileTypes.OpenStm32());
        if (wenjianJi.FirstOrDefault()?.TryGetLocalPath() is not string lujing) return;
        try
        {
            var geshi=Stm32ProjectRouting.Resolve(lujing);
            if(geshi==Stm32ProjectFormat.Hal2){await Stm32Hal2DeviceWindow.OpenSavedAsync(this,lujing);return;}
            if(geshi==Stm32ProjectFormat.Legacy){await new Stm32Window(lujing).ShowDialog(this);return;}
            var (loaded,shifouGuanfangJson)=Stm32ProjectRouting.LoadOfficial(lujing,database);
            var dev = await Task.Run(() => database.LoadDevice(loaded.DeviceId));
            guanliCaogao=null; shizhongFanganA=null;
            project = loaded; device = dev; projectFile = loaded.ValidationSource=="Native"&&shifouGuanfangJson&&!InManagedGenerationDirectory(lujing) ? lujing : null; previewOriginalFile=projectFile is null?lujing:null;
            czplmszt();
            dirty = false; undo.Clear(); redo.Clear(); selectedPin = null; selectedIp = null; selectedClock = null;
            RefreshWorkspace();
            szzt("已打开工程：" + lujing);
            if(await ybjy()) RecentProjectStore.Default.Remember(lujing,ProjectHistoryKind.Stm32,loaded.Name);
        }
        catch (Exception yichang) { await MessageAsync("打开工程失败", yichang.Message); }
    }

    private Task<bool> ybbcgc()=>SaveProjectAsAsync(false);
    private async Task<bool> SaveProjectAsAsync(bool choosePath,bool export=false)
    {
        if (busy||bhdclmsjh(export ? "导出 IOC" : "保存工程")||project is null) return false;
        var lujing = projectFile;
        if (choosePath||string.IsNullOrWhiteSpace(lujing))
        {
            string? unavailable=IsVerified?null:"当前配置尚未通过校验，不能保存 .ioc。可先保存 .stmx。";
            if(export&&unavailable!=null){await MessageAsync("无法导出",unavailable);return false;}
            lujing=await new Stm32SaveFormatDialog(guanliCaogao?.Mingcheng??project.Name,projectFile,unavailable,export).ShowDialog<string?>(this);
            if (string.IsNullOrWhiteSpace(lujing)) return false;
        }
        try
        {
            if(previewOriginalFile is not null && string.Equals(Path.GetFullPath(lujing),Path.GetFullPath(previewOriginalFile),StringComparison.OrdinalIgnoreCase)){await MessageAsync("保护原工程","为避免原工程信息丢失，旧引擎工程和导入的 IOC 必须另存。请选择不同文件名。");return false;}
            if(File.Exists(lujing)&&InManagedGenerationDirectory(lujing)){await MessageAsync("保护生成快照","请选择生成目录之外或一个新的文件名。普通保存不能覆盖生成器管理的快照。");return false;}
            if(!yyszcg())return false;
            bool iocGongcheng=Stm32ProjectRouting.IsIoc(lujing);
            if(iocGongcheng)Stm32OfficialIocStore.SaveVerified(lujing,project,allowSameDeviceOverwrite:true);
            else Stm32OfficialProjectStore.Save(project, lujing);
            RecentProjectStore.Default.Remember(lujing,ProjectHistoryKind.Stm32,project.Name);
            if(export){szzt("已导出："+lujing+"；源工程保持不变。");return true;}
            projectFile = lujing; dirty = false;
            RefreshWorkspace();
            szzt("工程已保存：" + lujing);
            return true;
        }
        catch (Exception yichang) { await MessageAsync("保存失败", yichang.Message); return false; }
    }

    private async Task UndoAsync()
    {
        if(!busy && guanliCaogao is not null){szzt("请先应用或撤回工程管理草稿。");return;}
        if (busy||bhdclmsjh("撤销")||project is null || undo.Count == 0) return;
        redo.Push(Stm32OfficialProjectStore.Clone(project));
        project = undo.Pop();
        dirty = true;
        RefreshWorkspace();
        szzt("已撤销。");
        await Task.CompletedTask;
    }

    private async Task RedoAsync()
    {
        if(!busy && guanliCaogao is not null){szzt("请先应用或撤回工程管理草稿。");return;}
        if (busy||bhdclmsjh("重做")||project is null || redo.Count == 0) return;
        undo.Push(Stm32OfficialProjectStore.Clone(project));
        project = redo.Pop();
        dirty = true;
        RefreshWorkspace();
        szzt("已重做。");
        await Task.CompletedTask;
    }

    private bool bjgc(Action<Stm32OfficialProject> edit)
    {
        if (project is null || busy) return false;
        var xianqianXiang=project;var houxuanXiang=Stm32OfficialProjectStore.Clone(xianqianXiang);
        edit(houxuanXiang);
        // Newly added lock preferences take effect after this pin transaction;
        // pre-existing locks remain enforceable until explicitly removed.
        var desiredLocks=(houxuanXiang.PinEditLocks??[]).ToList();
        houxuanXiang.PinEditLocks=desiredLocks.Where(p=>xianqianXiang.PinEditLocks?.Contains(p,StringComparer.OrdinalIgnoreCase)==true).ToList();
        var yiquerenXiang=engine.Confirm(houxuanXiang);
        if(!yiquerenXiang.Succeeded)
        {
            lastErrors=yiquerenXiang.Errors;lastLog=yiquerenXiang.Log;
            szzt("未修改工程："+string.Join("；",yiquerenXiang.Errors));return false;
        }
        undo.Push(Stm32OfficialProjectStore.Clone(xianqianXiang)); redo.Clear();
        project=yiquerenXiang.Project!;project.PinEditLocks=desiredLocks;dirty=true;
        RefreshWorkspace();return true;
    }

    private bool AddActions(IEnumerable<Stm32OfficialAction> actions)
    {
        var liebiao=actions.ToList();
        if(project is null||liebiao.Count==0)return false;
        return bjgc(p=>p.Actions.AddRange(liebiao));
    }

    private async Task<bool> ybjy()
    {
        if (busy||bhdclmsjh("单独校验")||project is null || device is null) return false;
        if (HoldForTrustZoneChoice()) return false;
        var kuaizhao = Stm32OfficialProjectStore.Clone(project);
        var zhiwen = Stm32OfficialProjectStore.Fingerprint(kuaizhao);
        var quxiaoLingpaiYuan = new CancellationTokenSource();
        operation = quxiaoLingpaiYuan;
        bool refreshNeeded=false;
        SetBusy(true);
        szzt("正在校验…");
        try
        {
            var run = await Task.Run(()=>engine.Confirm(kuaizhao,null,quxiaoLingpaiYuan.Token),quxiaoLingpaiYuan.Token);
            lastLog = run.Log; lastErrors = run.Errors;
            if (run.Succeeded && project is not null && Stm32OfficialProjectStore.Fingerprint(project) == zhiwen)
            {
                if(project.ValidationSource!=run.Project!.ValidationSource||project.VerifiedIoc!=run.Project.VerifiedIoc||
                    project.Actions.Count>0)dirty=true;
                project=run.Project!;
                refreshNeeded=true;
                szzt(project.ValidationSource=="NativeReadOnly"?"当前安全/多上下文工程保留只读，未声称配置已校验。":"本地已校验设备、引脚及已实现的规则；未知功能保持明确受限。");
                return true;
            }
            if (run.Succeeded)
            {
                szzt("校验完成，但工程在运行期间被修改，未应用结果。");
                return false;
            }
            await MessageAsync("原生校验受限", gjcwwb(run.Errors, run.Log));
            szzt("校验失败。");
            return false;
        }
        catch (OperationCanceledException) { szzt("校验已取消。"); return false; }
        catch (Exception yichang) { await MessageAsync("校验异常", yichang.Message); return false; }
        finally { operation = null; SetBusy(false); if(refreshNeeded)RefreshWorkspace(); }
    }

    private async Task GenerateAsync()
    {
        if (busy||bhdclmsjh("生成工程")||project is null || device is null) return;
        if (HoldForTrustZoneChoice()||!yxsc()) return;
        var dirs = await StorageProvider.OpenFolderPickerAsync(new() { Title = "选择 STM32 工程输出目录" });
        if (dirs.FirstOrDefault()?.TryGetLocalPath() is not string shuchu) return;
        await GenerateToDirectoryAsync(shuchu,true);
    }

    // Both the actual toolbar action and the isolated UI regression use this exact execution
    // path. The generator owns every generated file and its manifest. The editor's ordinary
    // project-file identity must never be rebound to an arbitrary stmx in the output folder.
    private async Task<bool> GenerateToDirectoryAsync(string output,bool notify)
    {
        if(busy||project is null||device is null||HoldForTrustZoneChoice()||bhdclmsjh("生成工程")||!yxsc()||!yyszcg())return false;
        var laiyuan=project;
        var kuaizhao=Stm32OfficialProjectStore.Clone(laiyuan);
        var zhiwen=Stm32OfficialProjectStore.Fingerprint(kuaizhao);
        using var quxiaoLingpaiYuan=new CancellationTokenSource();
        operation=quxiaoLingpaiYuan;
        SetBusy(true);
        szzt("正在原生生成代码…");
        try
        {
            var yiquerenXiang=engine.Confirm(kuaizhao,null,quxiaoLingpaiYuan.Token);
            var run=yiquerenXiang.Succeeded&&yiquerenXiang.Project is not null
                ?await engine.GenerateAsync(yiquerenXiang.Project,output,line=>szzt(Trim(line)),quxiaoLingpaiYuan.Token)
                :new Stm32OfficialRun(false,"",yiquerenXiang.Log,yiquerenXiang.Errors);
            lastLog=run.Log;lastErrors=run.Errors;
            if(!run.Succeeded)
            {
                if(notify)await MessageAsync("生成失败",gjcwwb(run.Errors,run.Log));
                szzt("生成失败："+string.Join("；",run.Errors));return false;
            }
            generatedDirectory=run.GeneratedDirectory;
            var kuaizhaoLujing=Path.Combine(generatedDirectory,Stm32ProjectGenerator.SafeName(kuaizhao.Name)+".stmx");
            RecentProjectStore.Default.Remember(kuaizhaoLujing,ProjectHistoryKind.Stm32,kuaizhao.Name);
            if(ReferenceEquals(project,laiyuan)&&Stm32OfficialProjectStore.Fingerprint(laiyuan)==zhiwen)
            {
                var yijieshouXiang=yiquerenXiang.Project!;
                dirty=dirty||laiyuan.VerifiedIoc!=yijieshouXiang.VerifiedIoc||
                    Stm32OfficialProjectStore.Fingerprint(laiyuan)!=Stm32OfficialProjectStore.Fingerprint(yijieshouXiang);
                project=yijieshouXiang;
                // No extra project save, no directory search for .stmx, and no change to
                // projectFile / previewOriginalFile. The generated snapshot is content in
                // the producer's own protected manifest, not the editable source document.
                RefreshWorkspace();
            }
            szzt("生成成功："+output+"；源工程的保存路径保持不变。");
            if(notify)await MessageAsync("生成成功","输出目录：\n"+output+"\n\n工程目录：\n"+generatedDirectory);
            return true;
        }
        catch(OperationCanceledException){szzt("生成已取消。");return false;}
        catch(Exception yichang){szzt("生成失败："+yichang.Message);if(notify)await MessageAsync("生成异常",yichang.Message);return false;}
        finally{operation=null;SetBusy(false);}
    }

    private async Task ybdcioc(){await SaveProjectAsAsync(true,true);}

    private async Task ybcx(string kind, string target)
    {
        if (project is null || busy || bhdclmsjh("单独查询")) return;
        if (HoldForTrustZoneChoice()) return;
        var kuaizhao = Stm32OfficialProjectStore.Clone(project);
        var quxiaoLingpaiYuan = new CancellationTokenSource();
        operation = quxiaoLingpaiYuan;
        SetBusy(true);
        szzt($"正在查询 {kind}…");
        try
        {
            var run = await engine.QueryAsync(kuaizhao, kind, target, line => Dispatcher.UIThread.Post(() => szzt(Trim(line))), quxiaoLingpaiYuan.Token);
            lastLog = run.Log; lastErrors = run.Errors;
            var wenben = run.Succeeded
                ? string.Join("\n", (run.QueryLines ?? []).Take(200))
                : gjcwwb(run.Errors, run.Log);
            await MessageAsync("查询结果", string.IsNullOrWhiteSpace(wenben) ? "（无输出）" : wenben);
            szzt(run.Succeeded ? "查询完成。" : "查询失败。");
        }
        catch (OperationCanceledException) { szzt("查询已取消。"); }
        catch (Exception yichang) { await MessageAsync("查询异常", yichang.Message); }
        finally { operation = null; SetBusy(false); }
    }

    private async Task CancelOperationAsync()
    {
        operation?.Cancel();
        szzt("正在取消…");
        await Task.CompletedTask;
    }

    private readonly List<Control> _temporarilyDisabledEditors=[];
    private void SetBusy(bool value,bool inspectWhileBusy=false)
    {
        busy = value;
        if(value)
        {
            pageHost.IsEnabled=inspectWhileBusy;
            if(inspectWhileBusy)
            {
                // A serialized configuration transaction locks actual editing controls, not
                // the whole window. Scrollbars, clock readouts and the package camera remain
                // readable/usable; all mutating entry points also reject reentrancy.
                foreach(var kongjian in pageHost.GetVisualDescendants().OfType<Control>().ToArray())
                {
                    if(!kongjian.IsEnabled || kongjian is Stm32OfficialPackageView or Stm32OfficialClockView ||
                        kongjian.GetVisualAncestors().Any(x=>x is Stm32OfficialPackageView or Stm32OfficialClockView or ScrollBar))continue;
                    if(kongjian is Button or ComboBox or ListBox or CheckBox or ToggleSwitch or NumericUpDown ||
                        kongjian is TextBox {IsReadOnly:false})
                    {
                        kongjian.IsEnabled=false;
                        _temporarilyDisabledEditors.Add(kongjian);
                    }
                }
            }
        }
        else
        {
            pageHost.IsEnabled=true;
            foreach(var bianjiqi in _temporarilyDisabledEditors)bianjiqi.IsEnabled=true;
            _temporarilyDisabledEditors.Clear();
        }
        foreach (var b in toolbarButtons) b.IsEnabled = !value;
        foreach (var b in navButtons) b.IsEnabled = !value;
        if (cancelButton is not null) cancelButton.IsVisible = value;
    }

    private void szzt(string text) => Dispatcher.UIThread.Post(() => statusText.Text = text);

    private async Task<bool> ConfirmDiscardAsync()
    {
        if(busy||bhdclmsjh("切换工程"))return false;
        if (!dirty && guanliCaogao is null) return true;
        var xuanzeXiang = await AskCloseChoiceAsync();
        if (xuanzeXiang == Stm32SaveChoice.Save) return await ybbcgc();
        return xuanzeXiang == Stm32SaveChoice.Discard;
    }

    private async void OnClosingAsync(object? sender, WindowClosingEventArgs e)
    {
        if(bhdclmsjh("关闭窗口")){e.Cancel=true;return;}
        if(busy){e.Cancel=true;szzt("原生事务正在运行，请先等待或取消操作。");return;}
        if ((!dirty && guanliCaogao is null) || closingApproved) return;
        e.Cancel = true;
        var xuanzeXiang = await AskCloseChoiceAsync();
        if (xuanzeXiang == Stm32SaveChoice.Save) { if (await ybbcgc()) { closingApproved = true; Close(); } }
        else if (xuanzeXiang == Stm32SaveChoice.Discard) { closingApproved = true; Close(); }
    }

    private Task<Stm32SaveChoice> AskCloseChoiceAsync() =>
        WorkspaceDialogs.AskStm32SaveAsync(this);

    private Task MessageAsync(string title, string message) =>
        WorkspaceDialogs.MessageAsync(this,title,message);

    private static string gjcwwb(IReadOnlyList<string> errors, string log)
    {
        var sb = new StringBuilder();
        foreach (var e in errors.Take(20)) sb.AppendLine("• " + e);
        if (errors.Count > 20) sb.AppendLine($"…另有 {errors.Count - 20} 条错误");
        if (!string.IsNullOrWhiteSpace(log))
        {
            var tail = log.Length > 2000 ? log[^2000..] : log;
            sb.AppendLine().AppendLine("日志（末尾）：").AppendLine(tail);
        }
        return sb.ToString();
    }

    private static string Trim(string line) => line.Length > 160 ? line[..160] : line;

    private static Button cjan(string label, Func<Task> action, bool accent = false)
    {
        var anniu = new Button
        {
            Content = label, Padding = new Thickness(12, 6), CornerRadius = new CornerRadius(7),
            Background = accent ? Ui.Accent : Ui.Subtle, Foreground = accent ? Brushes.White : Ui.Ink,
            BorderThickness = new Thickness(0), FontSize = 13
        };
        anniu.Click += async (_, _) =>
        {
            var gen=TopLevel.GetTopLevel(anniu) as Window;
            var shell=gen as Stm32OfficialWindow ?? gen?.Owner as Stm32OfficialWindow;
            if(shell?.busy==true && label!="取消操作")return;
            try { await action(); }
            catch (OperationCanceledException) { shell?.szzt(label+"已取消。"); }
            catch (Exception yichang)
            {
                System.Diagnostics.Debug.WriteLine(yichang);
                if(shell is not null)
                {
                    // Keep the error visible even if the command rebuilt or detached the clicked control.
                    shell.lastErrors=[yichang.Message];shell.lastLog=yichang.ToString();
                    shell.szzt(label+"失败："+yichang.Message);
                }
            }
        };
        return anniu;
    }

    private static TextBlock Text(string text, bool heading = false) => new()
    {
        Text = text, FontSize = heading ? 16 : 12.5, FontWeight = heading ? FontWeight.SemiBold : FontWeight.Normal,
        Foreground = heading ? Ui.Ink : Ui.Muted, TextWrapping = TextWrapping.Wrap
    };

    private static Control Field(string label, Control control) => new StackPanel { Spacing = 4, Children = { Text(label), control } };

    private static ScrollViewer Scroll(Control content) => new()
    {
        Content = content, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
        VerticalScrollBarVisibility = ScrollBarVisibility.Auto
    };

    private static Border Card(Control content) => new()
    {
        Background = Ui.Panel, BorderBrush = Ui.Edge, BorderThickness = new Thickness(1),
        CornerRadius = new CornerRadius(6), Padding = new Thickness(12), Child = content
    };

    private static StackPanel Stack(params Control[] controls)
    {
        var mianban = new StackPanel { Spacing = 8 };
        foreach (var c in controls) mianban.Children.Add(c);
        return mianban;
    }
}
