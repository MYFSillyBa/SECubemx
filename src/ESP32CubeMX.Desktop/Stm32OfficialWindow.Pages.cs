using System.Globalization;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using ESP32CubeMX.Core;

namespace ESP32CubeMX.Desktop;

internal sealed partial class Stm32OfficialWindow
{
    private static readonly string[] Toolchains = ["CMake", "MDK-ARM", "EWARM", "Makefile", "STM32CubeIDE"];
    private static readonly string[] Compilers = ["GCC", "ST Arm Clang"];
    private static readonly string[] CopyModes = ["copy only", "copy all", "copy as reference"];
    private static readonly string[] MiddlewareNames =
    [
        "FREERTOS", "USB_DEVICE", "USB_HOST", "LWIP", "FATFS", "MBEDTLS", "THREADX", "AZRTOS",
        "OPENAMP", "PDM2PCM", "LIBJPEG", "STEMWIN", "TOUCHGFX", "X_CUBE_AI", "X_CUBE_AI_"
    ];

    private string? clockViewportDevice;
    private Avalonia.Vector clockViewportOffset;
    private Control gjszpz()
    {
        if (device is null || project is null) return Card(Text("请先选择芯片。"));
        if(!string.Equals(clockViewportDevice, device.Entry.Id, StringComparison.Ordinal))
        { clockViewportDevice=device.Entry.Id; clockViewportOffset=default; _clockRestoreFocusId=null; }
        if(gjfwszyl() is {} xiandingfanweiShizhong)return xiandingfanweiShizhong;
        var graph=database.LoadClock(device,CurrentClockContext());
        var rcc=device.Peripherals.FirstOrDefault(p=>p.Name.Equals("RCC", StringComparison.OrdinalIgnoreCase));
        var peizhiZiliao=rcc is null?null:database.LoadProfile(rcc);
        var canshuJi=peizhiZiliao?.Parameters.ToArray()??Array.Empty<Stm32OfficialParameter>();
        // Never overlay queued requests onto official results: all values are from the same
        // real IOC snapshot. Legacy pending edits will be verified with the next transaction.
        var yuanshiZhi=string.IsNullOrEmpty(project.VerifiedIoc)?project.InitialIoc:project.VerifiedIoc;
        var ziduanJi=Stm32ClockReadback.Fields(yuanshiZhi);
        var focus=_clockRestoreFocusId;_clockRestoreFocusId=null;
        IReadOnlyDictionary<string,decimal?>? nativeReadbacks=null;
        if(project.ValidationSource=="Native"){
            try{nativeReadbacks=Stm32NativeClock.InspectNodes(database,device,yuanshiZhi);}
            catch(Exception yichang) when(yichang is InvalidOperationException or IOException or UnauthorizedAccessException){
                nativeReadbacks=new Dictionary<string,decimal?>(); // fail closed; keep the graph view and its recorded data.
            }
        }
        var missingF103=LocalF103Readbacks(graph,yuanshiZhi,ziduanJi,nativeReadbacks);
        var shitu=new Stm32OfficialClockView(graph,canshuJi,ziduanJi,
            (action,focusId)=>_ = ybyyszbg(action,focusId),
            (node,name,hz,focusId)=>_ = ybjxszmb(graph,canshuJi,node,name,hz,focusId),
            ClockStatus,clockViewportOffset,offset=>clockViewportOffset=offset,peizhiZiliao?.SelectableModes??[],
            device.Entry.ReferenceName,restoreFocusId:focus,confirmedSnapshot:IsVerified,nativeReadbacks:nativeReadbacks,importedDerived:missingF103);
        _shizhongShitu=shitu;
        var zhuti=new DockPanel();
        var bar=new DockPanel {Margin=new Avalonia.Thickness(8,4),LastChildFill=true};
        var gongjuJi=new StackPanel {Orientation=Orientation.Horizontal,Spacing=6};
        _shizhongJiaoyanAnniu=cjan("校验",async()=>{if(!busy)await ybjy();},true);
        _shizhongJiexiAnniu=cjan("解析时钟",()=>ybyyszbg(new(Stm32OfficialActionKind.ClockResolve)));
        gongjuJi.Children.Add(_shizhongJiaoyanAnniu);gongjuJi.Children.Add(_shizhongJiexiAnniu);
        if(kyszdB())
        {
            var duibi=cjan("A/B 方案对比",ybxsSzdB);
            Avalonia.Automation.AutomationProperties.SetAutomationId(duibi,"Stm32ClockCompare");
            gongjuJi.Children.Add(duibi);
        }
        DockPanel.SetDock(gongjuJi,Dock.Right); bar.Children.Add(gongjuJi);
        var shuoming=Text(ClockNoteText());
        Avalonia.Automation.AutomationProperties.SetAutomationId(shuoming,"stm32-clock-transaction-note");
        _shizhongShuoming=shuoming;
        shuoming.VerticalAlignment=VerticalAlignment.Center;
        if(missingF103.Count==0)bar.Children.Add(shuoming);
        else
        {
            var provenance=new StackPanel{Spacing=2};provenance.Children.Add(shuoming);
            provenance.Children.Add(new TextBlock{Text="蓝字：本地推导，只读，当前 IOC 未提供该字段。",Foreground=Ui.Accent,FontSize=11});
            bar.Children.Add(provenance);
        }
        DockPanel.SetDock(bar,Dock.Top); zhuti.Children.Add(bar); zhuti.Children.Add(shitu); return zhuti;
    }

    // The particular F103C8 official layout has VCO2output between PLLSource and
    // PLLMUL (a main-PLL INPUT, not a second PLL) and FLITFCLK directly on HSIRC.
    // Some original CubeMX IOC snapshots omit only these two outputs. Supplement
    // them for display using one local evaluation without changing the snapshot.
    private IReadOnlyDictionary<string,decimal> LocalF103Readbacks(Stm32OfficialClockGraph graph,string ioc,
        IReadOnlyDictionary<string,string> fields,IReadOnlyDictionary<string,decimal?>? evaluated)
    {
        var jieguo=new Dictionary<string,decimal>(StringComparer.OrdinalIgnoreCase);
        if(device is null||!device.Entry.ReferenceName.StartsWith("STM32F103C8",StringComparison.OrdinalIgnoreCase))return jieguo;
        string? Explicit(string symbol)
        {
            var vals=new[]{"RCC."+symbol,"RCC."+symbol+".Ext"}.Where(fields.ContainsKey)
                .Select(k=>fields[k]).Where(v=>!string.IsNullOrWhiteSpace(v)).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
            return vals.Length==1?vals[0]:null;
        }
        bool sfjyys(string symbol)=>!string.IsNullOrWhiteSpace(Stm32ClockReadback.Raw(fields,symbol));
        bool Exact(string id,string field,string from,string? signal=null)
        {
            var jiedian=graph.Nodes.FirstOrDefault(n=>n.Id.Equals(id,StringComparison.OrdinalIgnoreCase));
            var shuruJi=jiedian?.Inputs.Where(i=>!string.IsNullOrWhiteSpace(i.From)).ToArray();
            return jiedian!=null&&jiedian.Parameter.Equals(field,StringComparison.OrdinalIgnoreCase)&&shuruJi is {Length:1}&&
                shuruJi[0].From.Equals(from,StringComparison.OrdinalIgnoreCase)&&
                (signal==null||shuruJi[0].Signal.Equals(signal,StringComparison.OrdinalIgnoreCase))&&!sfjyys(field);
        }
        if(!decimal.TryParse(Explicit("HSI_VALUE"),System.Globalization.NumberStyles.Float,System.Globalization.CultureInfo.InvariantCulture,out var hsi)||hsi!=8_000_000)return jieguo;
        bool flash=Exact("FLITFCLKoutput","FLITFCLKFreq_Value","HSIRC");
        bool yakongZhendangqi=Exact("VCO2output","VCOOutput2Freq_Value","PLLSource","VCOInput")&&
            string.Equals(Explicit("PLLSource"),"RCC_PLLSOURCE_HSI_DIV2",StringComparison.OrdinalIgnoreCase);
        if(!flash&&!yakongZhendangqi)return jieguo;
        try
        {
            evaluated??=Stm32NativeClock.InspectNodes(database,device,ioc);
            if(flash&&evaluated.TryGetValue("FLITFCLKoutput",out var fh)&&fh==hsi)jieguo["FLITFCLKoutput"]=hsi;
            if(yakongZhendangqi&&evaluated.TryGetValue("VCO2output",out var vh)&&vh==hsi/2)
            {
                // A disagreement with an explicitly recorded intermediary is not
                // proof; retain the unknown readback instead of inventing one.
                if(!sfjyys("HSIPLLFreq_Value")||decimal.TryParse(Explicit("HSIPLLFreq_Value"),
                    System.Globalization.NumberStyles.Float,System.Globalization.CultureInfo.InvariantCulture,out var intermediate)&&intermediate==vh)
                    jieguo["VCO2output"]=hsi/2;
            }
        }
        catch(Exception yichang) when(yichang is InvalidOperationException or IOException or UnauthorizedAccessException or ArgumentException){}
        return jieguo;
    }

    private IReadOnlyDictionary<string,bool> CurrentClockContext()
    {
        var shangxiawen=new Dictionary<string,bool>(StringComparer.OrdinalIgnoreCase){{"S_LPBAM_CONF",false}};
        if(project is null||device is null)return shangxiawen;
        if(project.TrustZoneMode is {} trust)
            shangxiawen["S_SECURE"]=trust==Stm32TrustZoneProjectMode.WithTrustZone;
        else
        {
            string? yiXuanxiang=project.ContextProjectName??Stm32OfficialTrustZone.ReadSavedContext(project,device);
            if(!string.IsNullOrEmpty(yiXuanxiang))
            {
                var metadata=device.Properties.Where(p=>p.Key=="ContextProject"||p.Key.StartsWith("ContextProject[",StringComparison.Ordinal))
                    .Select(p=>p.Value).FirstOrDefault(p=>System.Text.RegularExpressions.Regex.IsMatch(p,@"(?:^|\|\s*|;\s*)Name="+
                        System.Text.RegularExpressions.Regex.Escape(yiXuanxiang)+@"(?:;|$)",System.Text.RegularExpressions.RegexOptions.CultureInvariant));
                if(metadata is not null)shangxiawen["S_SECURE"]=System.Text.RegularExpressions.Regex.IsMatch(metadata,@"\bAttributes=[^;]*\bTZ\b",
                    System.Text.RegularExpressions.RegexOptions.IgnoreCase|System.Text.RegularExpressions.RegexOptions.CultureInvariant);
                if(yiXuanxiang=="MonoOnDualCore")shangxiawen["S_SINGLE_CORE"]=true;
                else if(yiXuanxiang=="DualCore")shangxiawen["S_SINGLE_CORE"]=false;
            }
        }
        return shangxiawen;
    }

    private Control BuildProjectManagement()
    {
        if (project is null || device is null) return Card(Text("请先选择芯片。"));
        var mianban = Stack();
        mianban.Children.Add(Text("工程管理", true));
        mianban.Children.Add(Text($"系列：{device.Entry.Family} · 型号：{device.Entry.Line} · 封装：{device.Entry.Package}"));

        var yuanzhi=GongchengXuanxiang.Cong(project);
        var xuanxiang=guanliCaogao??yuanzhi;
        var nameBox = new TextBox { Text = xuanxiang.Mingcheng };
        mianban.Children.Add(Field("工程名", nameBox));

        var toolchain = new ComboBox { ItemsSource = Toolchains.Append(project.Toolchain).Distinct().ToArray(), SelectedItem = xuanxiang.Gongjulian };
        mianban.Children.Add(Field("工具链", toolchain));

        var compiler = new ComboBox { ItemsSource = Compilers.Append(project.Compiler).Distinct().ToArray(), SelectedItem = xuanxiang.Bianyiqi };
        mianban.Children.Add(Field("编译器", compiler));

        var firmwareBox = new TextBox { Text = xuanxiang.GujianBao };
        var browse = cjan("浏览固件包", async () =>
        {
            var folders = await StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions { Title = "选择固件包目录" });
            if (folders.Count > 0) firmwareBox.Text = folders[0].TryGetLocalPath() ?? firmwareBox.Text;
        });
        mianban.Children.Add(Field("固件包路径", Stack(firmwareBox, browse)));

        var split = new CheckBox { Content = "拆分外设文件", IsChecked = xuanxiang.Chaifen };
        mianban.Children.Add(split);

        var fuben = new ComboBox { ItemsSource = CopyModes.Append(project.LibraryCopyMode).Distinct().ToArray(), SelectedItem = xuanxiang.Fuzhi };
        mianban.Children.Add(Field("库复制模式", fuben));
        Avalonia.Automation.AutomationProperties.SetAutomationId(nameBox,"Stm32ManagementName");
        Avalonia.Automation.AutomationProperties.SetAutomationId(toolchain,"Stm32ManagementToolchain");
        Avalonia.Automation.AutomationProperties.SetAutomationId(compiler,"Stm32ManagementCompiler");
        Avalonia.Automation.AutomationProperties.SetAutomationId(split,"Stm32ManagementSplit");
        Avalonia.Automation.AutomationProperties.SetAutomationId(fuben,"Stm32ManagementCopy");

        Avalonia.Automation.AutomationProperties.SetAutomationId(firmwareBox,"Stm32ManagementFirmware");
        if(!IsVerified){ mianban.Children.Add(Text("当前为只读或尚未校验的工程：工程管理参数不可改写。")); nameBox.IsReadOnly=true; toolchain.IsEnabled=false; compiler.IsEnabled=false; firmwareBox.IsReadOnly=true; browse.IsEnabled=false; split.IsEnabled=false; fuben.IsEnabled=false; return Scroll(mianban); }
        var zhaiyao=Text("");
        Avalonia.Automation.AutomationProperties.SetAutomationId(zhaiyao,"Stm32ManagementDraftSummary");
        var yingyong=cjan("应用",()=>{yyszcg();return Task.CompletedTask;});
        var huanyuan=cjan("撤回草稿",()=>{guanliCaogao=null;RefreshWorkspace();return Task.CompletedTask;});
        var shengcheng=cjan("应用并生成",GenerateAsync,true);
        Avalonia.Automation.AutomationProperties.SetAutomationId(shengcheng,"Stm32ManagementApplyGenerate");
        void sxzy()
        {
            if(project is null)return;
            var houxuan=new GongchengXuanxiang(nameBox.Text??"",toolchain.SelectedItem as string??yuanzhi.Gongjulian,
                compiler.SelectedItem as string??yuanzhi.Bianyiqi,firmwareBox.Text??"",split.IsChecked==true,fuben.SelectedItem as string??yuanzhi.Fuzhi);
            var bianhua=houxuan.Bianhua(yuanzhi);
            guanliCaogao=bianhua.Count==0?null:houxuan;
            var xianzhi=houxuan.Scyy(device.Entry.ReferenceName);
            zhaiyao.Text=(bianhua.Count==0?"没有待应用的更改。":"待应用 "+bianhua.Count+" 项："+string.Join("；",bianhua)+"。")
                +"\n"+(xianzhi??houxuan.Scyl());
            huanyuan.IsEnabled=bianhua.Count!=0;
            yingyong.IsEnabled=bianhua.Count!=0&&!string.IsNullOrWhiteSpace(houxuan.Mingcheng);
            shengcheng.IsEnabled=xianzhi is null;
        }
        nameBox.PropertyChanged+=(_,e)=>{if(e.Property==TextBox.TextProperty)sxzy();};
        firmwareBox.PropertyChanged+=(_,e)=>{if(e.Property==TextBox.TextProperty)sxzy();};
        toolchain.SelectionChanged+=(_,_)=>sxzy();compiler.SelectionChanged+=(_,_)=>sxzy();
        split.IsCheckedChanged+=(_,_)=>sxzy();fuben.SelectionChanged+=(_,_)=>sxzy();
        sxzy();
        mianban.Children.Add(Card(Stack(Text("生成前预览",true),zhaiyao)));
        mianban.Children.Add(new WrapPanel {Children={yingyong,huanyuan,shengcheng}});
        return Scroll(mianban);
    }

    private Control gjgjq()
    {
        if (device is null) return Card(Text("请先选择芯片。"));
        var mianban = Stack();
        mianban.Children.Add(Text("工具", true));
        mianban.Children.Add(Text($"数据库：{database.InstallationPath}"));
        mianban.Children.Add(Text($"芯片：{device.Entry.Id} · {device.Entry.ReferenceName} · {device.Entry.Package}"));

        var yinjiaoLiebiao = new StackPanel { Spacing = 2 };
        foreach (var pin in device.Pins)
        {
            var yifenpeiXiang = PinAssignments.TryGetValue(pin.Name, out var sig) ? sig : "";
            yinjiaoLiebiao.Children.Add(Text($"{pin.Name} ({pin.Position}) {pin.Type} → {yifenpeiXiang}"));
        }
        mianban.Children.Add(Text("引脚映射", true));
        mianban.Children.Add(Scroll(yinjiaoLiebiao));

        mianban.Children.Add(Text("动作列表", true));
        if (project is not null)
        {
            var actionList = new StackPanel { Spacing = 2 };
            foreach (var caozuo in project.Actions)
            {
                var remove = cjan("移除", () =>
                {
                    bjgc(p => p.Actions.Remove(caozuo));
                    RefreshWorkspace();
                    return Task.CompletedTask;
                });
                actionList.Children.Add(Stack(Text($"{caozuo.Kind} {caozuo.Target} {caozuo.Name} {caozuo.Value} {caozuo.Extra}"), remove));
            }
            mianban.Children.Add(Scroll(actionList));
        }

        mianban.Children.Add(Text("IOC 预览", true));
        mianban.Children.Add(Scroll(new TextBox { Text = project?.VerifiedIoc ?? project?.InitialIoc ?? "", IsReadOnly = true, AcceptsReturn = true, MinHeight = 160 }));

        mianban.Children.Add(Text($"日志：{lastLog}"));
        mianban.Children.Add(Text($"错误：{string.Join("; ", lastErrors)}"));

        mianban.Children.Add(Text("高级动作", true));
        var kindCombo = new ComboBox { ItemsSource = Enum.GetValues<Stm32OfficialActionKind>().ToList(), SelectedItem = Stm32OfficialActionKind.IpParameter };
        var targetBox = new TextBox();
        var nameBox = new TextBox();
        var valueBox = new TextBox();
        var extraBox = new TextBox();
        mianban.Children.Add(Field("动作类型", kindCombo));
        mianban.Children.Add(Field("Target", targetBox));
        mianban.Children.Add(Field("Name", nameBox));
        mianban.Children.Add(Field("Value", valueBox));
        mianban.Children.Add(Field("Extra", extraBox));
        mianban.Children.Add(cjan("添加动作", () =>
        {
            if (kindCombo.SelectedItem is Stm32OfficialActionKind leibie)
                AddActions([new Stm32OfficialAction(leibie, targetBox.Text ?? "", nameBox.Text ?? "", valueBox.Text ?? "", extraBox.Text ?? "")]);
            return Task.CompletedTask;
        }, true));

        mianban.Children.Add(cjan("导出引脚 CSV", async () =>
        {
            var wenjian = await StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions { Title = "导出引脚 CSV", SuggestedFileName = "pins.csv" });
            if (wenjian is null) return;
            var lujing = wenjian.TryGetLocalPath();
            if (string.IsNullOrWhiteSpace(lujing)) return;
            var duohangWenben = new List<string> { "Pin,Position,Type,Signal" };
            foreach (var pin in device.Pins)
                duohangWenben.Add($"{pin.Name},{pin.Position},{pin.Type},{(PinAssignments.TryGetValue(pin.Name, out var s) ? s : "")}");
            await File.WriteAllLinesAsync(lujing, duohangWenben);
        }));

        return Scroll(mianban);
    }

    private Control gjzjq()
    {
        if (device is null) return Card(Text("请先选择芯片。"));
        var mianban = Stack();
        mianban.Children.Add(Text("组件", true));

        foreach (var ip in device.Peripherals)
        {
            bool middleware = MiddlewareNames.Any(m => ip.Name.StartsWith(m, StringComparison.OrdinalIgnoreCase));
            var select = cjan("选择", () =>
            {
                selectedIp = ip.Instance;
                RefreshWorkspace();
                return Task.CompletedTask;
            });
            mianban.Children.Add(Stack(Text($"{ip.Name} · {ip.Instance} · {ip.Version} · {(middleware ? "中间件" : "外设")}"), select));
        }

        mianban.Children.Add(Text("固件包", true));
        var vendorBox = new TextBox();
        var packBox = new TextBox();
        var versionBox = new TextBox();
        var extraBox = new TextBox();
        mianban.Children.Add(Field("Vendor", vendorBox));
        mianban.Children.Add(Field("Pack", packBox));
        mianban.Children.Add(Field("Version", versionBox));
        mianban.Children.Add(Field("Class|Group|Variant", extraBox));
        mianban.Children.Add(cjan("启用固件包", () =>
        {
            AddActions([new Stm32OfficialAction(Stm32OfficialActionKind.PackEnable, vendorBox.Text ?? "", packBox.Text ?? "", versionBox.Text ?? "", extraBox.Text ?? "")]);
            return Task.CompletedTask;
        }));
        mianban.Children.Add(cjan("校验固件包", () =>
        {
            AddActions([new Stm32OfficialAction(Stm32OfficialActionKind.PackValidate)]);
            return Task.CompletedTask;
        }));

        return Scroll(mianban);
    }

    private Control BuildDevelopment()
    {
        var mianban = Stack();
        mianban.Children.Add(Text("开发", true));
        var cmakeBox = new TextBox { Text = FirmwareVerification.FindTool("cmake") ?? "" };
        var uv4Box = new TextBox();
        mianban.Children.Add(Field("CMake 可执行文件", cmakeBox));
        mianban.Children.Add(Field("UV4.exe", uv4Box));

        var logBox = new TextBox { IsReadOnly = true, AcceptsReturn = true, MinHeight = 160 };

        async Task ybyx(string exe, IEnumerable<string> args)
        {
            if (string.IsNullOrWhiteSpace(generatedDirectory) || !Directory.Exists(generatedDirectory))
            {
                await MessageAsync("开发", "请先生成工程。");
                return;
            }
            operation?.Cancel();
            operation = new CancellationTokenSource();
            SetBusy(true);
            try
            {
                var jieguo = await FirmwareVerification.RunProcessAsync(exe, args, generatedDirectory,
                    line => Avalonia.Threading.Dispatcher.UIThread.Post(() => logBox.Text += line + "\n"), operation.Token);
                logBox.Text += $"退出码：{jieguo.ExitCode}\n";
            }
            catch (Exception yichang)
            {
                logBox.Text += $"错误：{yichang.Message}\n";
            }
            finally
            {
                SetBusy(false);
            }
        }

        mianban.Children.Add(cjan("CMake 构建", async () =>
        {
            var exe = cmakeBox.Text?.Trim();
            if (string.IsNullOrWhiteSpace(exe) || !File.Exists(exe)) { await MessageAsync("开发", "未找到 CMake 可执行文件。"); return; }
            if (!Directory.Exists(Path.Combine(generatedDirectory, "build")))
                await ybyx(exe, ["-S", ".", "-B", "build", "-G", "Ninja"]);
            await ybyx(exe, ["--build", "build"]);
        }, true));

        mianban.Children.Add(cjan("Keil 构建", async () =>
        {
            var exe = uv4Box.Text?.Trim();
            if (string.IsNullOrWhiteSpace(exe) || !File.Exists(exe)) { await MessageAsync("开发", "请提供 UV4.exe 路径。"); return; }
            var proj = Directory.EnumerateFiles(generatedDirectory, "*.uvprojx").FirstOrDefault();
            if (proj is null) { await MessageAsync("开发", "未找到生成的 .uvprojx。"); return; }
            await ybyx(exe, ["-b", proj]);
        }));

        mianban.Children.Add(logBox);
        return Scroll(mianban);
    }
}
