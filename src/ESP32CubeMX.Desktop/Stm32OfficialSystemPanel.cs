using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using ESP32CubeMX.Core;

namespace ESP32CubeMX.Desktop;

internal sealed partial class Stm32OfficialWindow
{
    // Only tests substitute a confirmed transaction; production always calls the official engine.
    private Func<Stm32OfficialProject,string,string,string?,string?,Action<string>?,CancellationToken,Task<Stm32PeripheralModeChange>>? _systemModeChangeOverride=null;
    private sealed record SystemModeChoice(string? Name,string Caption)
    { public override string ToString()=>Caption; }
    private sealed record SystemValueChoice(string Value,string Caption)
    { public override string ToString()=>Caption; }

    private static bool sfxtip(Stm32OfficialIp ip)=>ResourceCategory(ip).Order==0&&
        !ip.Name.Equals("GPIO",StringComparison.OrdinalIgnoreCase);

    private IReadOnlyList<string> SystemActiveModes(Stm32OfficialIp ip)
    {
        if(project is null)return [];
        // Current official mode reports outrank all raw .ioc residue. CubeMX can retain
        // historical unlisted pin/mode keys even after disabling an instance.
        if(IsVerified&&project.Actions.Count==0&&project.ConfirmedPeripheralModes?.TryGetValue(ip.Instance,out var yiquerenXiang)==true)
            return yiquerenXiang;
        var huodongXiang=ConfirmedModes(ip.Instance).ToHashSet(StringComparer.OrdinalIgnoreCase);
        // On imported/initial projects without a mode-query cache, these explicit IOC values
        // are authoritative for the standard oscillator and timebase selections.
        string yuanshiZhi=string.IsNullOrWhiteSpace(project.VerifiedIoc)?project.InitialIoc:project.VerifiedIoc;
        var ziduanJi=Stm32IocDocument.Parse(yuanshiZhi);
        var effectivePins=Stm32IocDocument.ActivePins(yuanshiZhi);
        if(ip.Instance.Equals("RCC",StringComparison.OrdinalIgnoreCase))
        {
            foreach(var zhendangqi in new[]{"HSE","LSE"})
            {
                var baseKey="RCC."+zhendangqi+"State";
                var zhuangtai=ziduanJi.GetValueOrDefault(baseKey)??ziduanJi.GetValueOrDefault(baseKey+".Ext");
                if(ziduanJi.TryGetValue(baseKey,out var primary)&&ziduanJi.TryGetValue(baseKey+".Ext",out var extended)&&!primary.Equals(extended,StringComparison.OrdinalIgnoreCase))continue;
                bool physicallyActive=effectivePins.Values.Any(signal=>zhendangqi=="HSE"?
                    signal.EndsWith("_OSC_IN",StringComparison.OrdinalIgnoreCase)||signal.EndsWith("_OSC_OUT",StringComparison.OrdinalIgnoreCase):
                    signal.Contains("OSC32",StringComparison.OrdinalIgnoreCase));
                if(!physicallyActive)continue;
                if(zhuangtai?.Equals("RCC_"+zhendangqi+"_BYPASS",StringComparison.OrdinalIgnoreCase)==true)
                    huodongXiang.Add(zhendangqi+"-External-Clock-Source");
                else if(zhuangtai?.Equals("RCC_"+zhendangqi+"_ON",StringComparison.OrdinalIgnoreCase)==true)
                    huodongXiang.Add(zhendangqi+"-External-Oscillator");
            }
        }
        if(ip.Instance.StartsWith("SYS",StringComparison.OrdinalIgnoreCase))
        {
            foreach(var yinjiao in effectivePins)
                if(yinjiao.Key.StartsWith("VP_"+ip.Instance+"_VS_",StringComparison.OrdinalIgnoreCase))
                {
                    var moshi=Stm32IocDocument.GetValue(ziduanJi,yinjiao.Key+".Mode");
                    if(!string.IsNullOrWhiteSpace(moshi))huodongXiang.Add(moshi);
                }
        }
        return huodongXiang.ToArray();
    }

    private static Border SystemSection(string title,Control child)=>new()
    {
        BorderBrush=Ui.Edge,BorderThickness=new Thickness(1),CornerRadius=new CornerRadius(5),
        Padding=new Thickness(9),Child=new StackPanel{Spacing=8,Children={
            new TextBlock{Text=title,FontSize=13,FontWeight=FontWeight.SemiBold,Foreground=Ui.Ink},child}}
    };

    private Control gjxtwsbjq(Stm32OfficialIp ip,Stm32OfficialIpProfile profile)
    {
        var zhan=new StackPanel{Spacing=9};
        zhan.Children.Add(Text($"{ip.Instance} 配置 / Configuration",true));
        if(ip.Name=="NVIC"){
            zhan.Children.Add(BuildIpNvicTab(ip));return Card(zhan);
        }
        zhan.Children.Add(Text("Mode and Configuration · 按当前器件官方模式组配置"));
        var fenzuJi=Stm32OfficialSystemModes.Groups(device!,profile);
        var huodongXiang=SystemActiveModes(ip);
        var moshiMianban=new StackPanel{Spacing=9};
        foreach(var fenzu in fenzuJi)
        {
            var yiXuanxiang=fenzu.Options.Where(o=>huodongXiang.Contains(o.Name,StringComparer.OrdinalIgnoreCase)).ToArray();
            string fenzuBiaoti=Stm32ChineseUi.Field(fenzu.Name,fenzu.Label);
            if(fenzu.Exclusive)
            {
                var options=new List<SystemModeChoice>();
                if(fenzu.AllowDisable)options.Add(new(null,"禁用 / Disable"));
                options.AddRange(fenzu.Options.Select(o=>new SystemModeChoice(o.Name,Stm32ChineseUi.WithToken(Stm32ChineseUi.Mode(o.Name,o.Label),o.Name))));
                var xuanzhongXuanzexiang=yiXuanxiang.Length==1?options.FirstOrDefault(o=>o.Name==yiXuanxiang[0].Name):
                    yiXuanxiang.Length==0&&fenzu.AllowDisable?options.FirstOrDefault(o=>o.Name is null):null;
                var zuhekuang=PinId(new ComboBox{ItemsSource=options,SelectedItem=xuanzhongXuanzexiang,PlaceholderText="选择模式 / Select mode",
                    HorizontalAlignment=HorizontalAlignment.Stretch,IsEnabled=!busy},"Stm32SystemGroup-"+ip.Instance+"-"+fenzu.Name);
                ToolTip.SetTip(zuhekuang,"按照本型号官方 XML 定义独立配置 "+fenzu.Label+"；实际可用性由本地校验判定。");
                zuhekuang.SelectionChanged+=async(_,_) =>
                {
                    if(busy||zuhekuang.SelectedItem is not SystemModeChoice xuanzeXiang||ReferenceEquals(xuanzeXiang,xuanzhongXuanzexiang))return;
                    await ybyywsms(ip,xuanzeXiang.Name,fenzu.Name);
                };
                moshiMianban.Children.Add(Field(fenzuBiaoti,zuhekuang));
            }
            else
            {
                var switches=new StackPanel{Spacing=4};
                foreach(var option in fenzu.Options)
                {
                    bool chushiZhi=yiXuanxiang.Any(s=>s.Name==option.Name);
                    var qiehuanXiang=PinId(new CheckBox{
                        Content=fenzu.Options.Count==1?fenzuBiaoti:Stm32ChineseUi.Mode(option.Name,option.Label),
                        IsChecked=chushiZhi,IsEnabled=!busy&&(fenzu.AllowDisable||!chushiZhi),
                        VerticalAlignment=VerticalAlignment.Center},
                        "Stm32SystemMode-"+ip.Instance+"-"+fenzu.Name+"-"+option.Name);
                    if(option.Diagnostics.Count>0)ToolTip.SetTip(qiehuanXiang,string.Join("；",option.Diagnostics));
                    qiehuanXiang.IsCheckedChanged+=async(_,_) =>
                    {
                        if(busy||qiehuanXiang.IsChecked==chushiZhi)return;
                        if(qiehuanXiang.IsChecked==true)await ybyywsms(ip,option.Name,fenzu.Name);
                        else if(fenzu.AllowDisable)await ybyywsms(ip,null,fenzu.Name,option.Name);
                    };
                    switches.Children.Add(qiehuanXiang);
                }
                moshiMianban.Children.Add(fenzu.Options.Count==1?switches:Field(fenzuBiaoti,switches));
            }
        }
        if(fenzuJi.Count==0)moshiMianban.Children.Add(Text("此系统模块的配置主要在下方参数或对应 GPIO / NVIC 设置中完成。"));
        xsmsts(moshiMianban,ip);
        zhan.Children.Add(SystemSection("Mode / 模式",moshiMianban));

        var tabs=new TabControl();
        var factories=new List<(string Name,Func<Control> Make)>{("参数",()=>BuildSystemParameterPanel(ip,profile)),("GPIO",()=>BuildIpGpioTab(ip)),("NVIC",()=>BuildIpNvicTab(ip))};
        if(ip.Name is not("RCC" or "SYS" or "DEBUG"))factories.Add(("DMA",()=>BuildIpDmaTab(ip)));
        foreach(var x in factories)tabs.Items.Add(SmallTab(x.Name));
        void xsbqy(){
            if(tabs.SelectedIndex<0||tabs.SelectedItem is not TabItem tab)return;
            _configTabs[ip.Instance]=tabs.SelectedIndex;if(tab.Content==null)tab.Content=factories[tabs.SelectedIndex].Make();
        }
        tabs.SelectedIndex=Math.Clamp(_configTabs.GetValueOrDefault(ip.Instance),0,factories.Count-1);
        tabs.SelectionChanged+=(_,e)=>{if(ReferenceEquals(e.Source,tabs))xsbqy();};xsbqy();
        zhan.Children.Add(SystemSection("Configuration / 配置",tabs));
        if(ip.Instance.Equals("RCC",StringComparison.OrdinalIgnoreCase))
            zhan.Children.Add(cjan("打开时钟树 / Clock Configuration",()=>ybqhym("clock"),true));
        return Card(zhan);
    }

    private Control BuildSystemParameterPanel(Stm32OfficialIp ip,Stm32OfficialIpProfile profile)
    {
        var gen=new StackPanel{Spacing=8};
        var search=PinId(new TextBox{Watermark="搜索参数名称或说明"},"Stm32SystemParameterSearch-"+ip.Instance);
        var hangJi=new StackPanel{Spacing=7};gen.Children.Add(search);gen.Children.Add(hangJi);
        var yuanshiZhi=project is null?"":string.IsNullOrWhiteSpace(project.VerifiedIoc)?project.InitialIoc:project.VerifiedIoc;
        var ziduanJi=Stm32IocDocument.Parse(yuanshiZhi);
        var daichuliXiang=project?.Actions.Where(a=>a.Kind==Stm32OfficialActionKind.IpParameter&&Stm32OfficialPinEditing.Same(a.Target,ip.Instance))
            .GroupBy(a=>a.Name,StringComparer.OrdinalIgnoreCase).ToDictionary(x=>x.Key,x=>x.Last().Value,StringComparer.OrdinalIgnoreCase)
            ??new Dictionary<string,string>();
        var all=profile.Parameters.Where(p=>p.Visible&&!string.IsNullOrWhiteSpace(p.Name)).GroupBy(p=>p.Name,StringComparer.OrdinalIgnoreCase)
            .Select(group=>
            {
                var unique=ip.Instance.Equals("RCC",StringComparison.OrdinalIgnoreCase)
                    ?Stm32ClockReadback.ActiveOscillatorDefinitions(group,group.Key,ziduanJi).ToArray():group.ToArray();
                var shijiZhi=daichuliXiang.GetValueOrDefault(group.Key)??Stm32IocDocument.GetValue(ziduanJi,ip.Instance+"."+group.Key);
                // A simultaneous profile variant with different legal values is not something to
                // guess. Prefer a unique unconditional variant or a unique candidate matching the
                // official current value; otherwise display the actual value read-only.
                var gongtongXiang=unique.Where(p=>p.Conditions.Count==0).ToArray();
                var pipeiXiang=shijiZhi is null?Array.Empty<Stm32OfficialParameter>():unique.Where(p=>p.Choices.Any(c=>c.Value==shijiZhi)).ToArray();
                var yiXuanxiang=gongtongXiang.Length==1?gongtongXiang[0]:unique.Length==1?unique[0]:pipeiXiang.Length==1?pipeiXiang[0]:unique[0];
                bool unambiguous=gongtongXiang.Length==1||unique.Length==1||pipeiXiang.Length==1||
                    unique.All(p=>p.Type==yiXuanxiang.Type&&p.DefaultValue==yiXuanxiang.DefaultValue&&p.Minimum==yiXuanxiang.Minimum&&p.Maximum==yiXuanxiang.Maximum&&
                        p.Choices.Select(c=>c.Value).SequenceEqual(yiXuanxiang.Choices.Select(c=>c.Value)));
                bool editable=unambiguous&&!yiXuanxiang.Type.Equals("uniqueElementList",StringComparison.OrdinalIgnoreCase)&&
                    (string.IsNullOrWhiteSpace(yiXuanxiang.Display)||yiXuanxiang.Display.Trim().Equals("value",StringComparison.OrdinalIgnoreCase))&&
                    (yiXuanxiang.Choices.Count>0||yiXuanxiang.Type.Contains("int",StringComparison.OrdinalIgnoreCase)||
                        yiXuanxiang.Type.Equals("double",StringComparison.OrdinalIgnoreCase)||yiXuanxiang.Type.Equals("float",StringComparison.OrdinalIgnoreCase));
                return (P:yiXuanxiang,Actual:shijiZhi,Editable:editable);
            }).ToArray();
        void Fill()
        {
            hangJi.Children.Clear();var q=(search.Text??"").Trim();
            var filtered=all.Where(x=>Stm32ChineseUi.Matches(q,x.P,x.Actual??x.P.DefaultValue)).GroupBy(x=>string.IsNullOrWhiteSpace(x.P.Group)?"General Parameters":x.P.Group);
            foreach(var section in filtered)
            {
                var mianban=new StackPanel{Spacing=7};
                foreach(var x in section)
                {
                    var p=x.P;
                    string biaoqian=Stm32ChineseUi.Field(p.Name,p.Label);
                    string val=x.Actual??p.DefaultValue;
                    var xuanzeXiangJi=p.Choices.Where(c=>!string.IsNullOrWhiteSpace(c.Value)).DistinctBy(c=>c.Value).Select(c=>new SystemValueChoice(c.Value,
                        Stm32ChineseUi.WithToken(Stm32ChineseUi.Value(c.Value,c.Label),c.Value))).ToList();
                    string biaoshi="Stm32SystemParameter-"+ip.Instance+"-"+p.Name;
                    Control shuru;
                    if(x.Editable&&xuanzeXiangJi.Count>0)
                    {
                        if(val.Length>0&&xuanzeXiangJi.All(c=>c.Value!=val))xuanzeXiangJi.Add(new(val,val+"（当前）"));
                        var zuhekuang=PinId(new ComboBox{ItemsSource=xuanzeXiangJi,SelectedItem=xuanzeXiangJi.FirstOrDefault(c=>c.Value==val),
                            HorizontalAlignment=HorizontalAlignment.Stretch,IsEnabled=!busy},biaoshi);
                        zuhekuang.SelectionChanged+=async(_,_)=>{if(!busy&&zuhekuang.SelectedItem is SystemValueChoice c&&c.Value!=val)
                            await ybyyxtcs(ip,p,c.Value);};
                        shuru=zuhekuang;
                    }
                    else if(x.Editable)
                    {
                        var rongqiKuang=PinId(new TextBox{Text=val,IsReadOnly=busy,Watermark=p.DefaultValue},biaoshi);
                        bool submitted=false;
                        async Task Accept()
                        {
                            if(busy||submitted)return;
                            var wenben=(rongqiKuang.Text??"").Trim();
                            if(wenben==val)return;
                            if(!decimal.TryParse(wenben,NumberStyles.Float,CultureInfo.InvariantCulture,out var shuzi)&&
                               !decimal.TryParse(wenben,NumberStyles.Float,CultureInfo.CurrentCulture,out shuzi))
                            {rongqiKuang.Text=val;szzt("请输入有效数字。");return;}
                            if((p.Type.Contains("int",StringComparison.OrdinalIgnoreCase)&&decimal.Truncate(shuzi)!=shuzi)||
                               (decimal.TryParse(p.Minimum,NumberStyles.Float,CultureInfo.InvariantCulture,out var zuixiaoZhi)&&shuzi<zuixiaoZhi)||
                               (decimal.TryParse(p.Maximum,NumberStyles.Float,CultureInfo.InvariantCulture,out var zuidaZhi)&&shuzi>zuidaZhi))
                            {rongqiKuang.Text=val;szzt("超出官方参数范围，工程未修改。");return;}
                            submitted=true;await ybyyxtcs(ip,p,shuzi.ToString(CultureInfo.InvariantCulture));
                        }
                        rongqiKuang.KeyDown+=async(_,e)=>{if(e.Key==Key.Enter){e.Handled=true;await Accept();}else if(e.Key==Key.Escape){rongqiKuang.Text=val;rongqiKuang.SelectAll();e.Handled=true;}};
                        rongqiKuang.LostFocus+=async(_,_)=>await Accept();
                        shuru=rongqiKuang;
                    }
                    else
                    {
                        shuru=PinId(new TextBox{Text=xuanzeXiangJi.FirstOrDefault(c=>c.Value==val)?.Caption??(val.Length==0?"—":val),IsReadOnly=true},
                            biaoshi);
                        ToolTip.SetTip(shuru,"此项由官方条件决定或自动计算，未确认可写域时只读显示。");
                    }
                    ToolTip.SetTip(shuru,p.Name+" · "+p.Label+"\n原值："+val+"\n"+p.Description);
                    var hangWenben=new StackPanel{Spacing=2};
                    hangWenben.Children.Add(Field(biaoqian,shuru));
                    if(x.Actual is null&&val.Length>0)hangWenben.Children.Add(Text("官方参数默认值，尚未在 IOC 中明确；修改后需经本地规则确认。"));
                    mianban.Children.Add(hangWenben);
                }
                hangJi.Children.Add(SystemSection(Stm32ChineseUi.Group(section.Key),mianban));
            }
            if(hangJi.Children.Count==0)hangJi.Children.Add(Text("此模式没有公开的可配置参数。"));
        }
        search.TextChanged+=(_,_)=>Fill();Fill();return gen;
    }

    private async Task ybyyxtcs(Stm32OfficialIp ip,Stm32OfficialParameter parameter,string value)
    {
        if(project is null||busy||HoldForTrustZoneChoice())return;
        var caozuo=new Stm32OfficialAction(Stm32OfficialActionKind.IpParameter,ip.Instance,parameter.Name,value);
        if(ip.Instance.Equals("RCC",StringComparison.OrdinalIgnoreCase))
        {
            await ybyyszbg(caozuo,"Stm32SystemParameter-"+ip.Instance+"-"+parameter.Name);
            return;
        }
        var laiyuan=project;var kuaizhao=Stm32OfficialProjectStore.Clone(laiyuan);
        var zhiwen=Stm32OfficialProjectStore.Fingerprint(laiyuan);
        using var quxiaoLingpaiYuan=new CancellationTokenSource();operation=quxiaoLingpaiYuan;SetBusy(true,true);
        string tishi="未修改工程。";
        try
        {
            szzt($"正在本地验证 {ip.Instance}.{parameter.Name}…");
            string jixian=kuaizhao.VerifiedIoc;
            if(!IsVerified)
            {
                var preflight=await engine.ValidateAsync(kuaizhao,cancellationToken:quxiaoLingpaiYuan.Token);
                quxiaoLingpaiYuan.Token.ThrowIfCancellationRequested();
                if(!preflight.Succeeded){tishi="原工程尚未通过本地校验："+string.Join("；",preflight.Errors);return;}
                jixian=preflight.Ioc;
            }
            kuaizhao.Actions.Add(caozuo);
            var jieguo=await engine.ValidateAsync(kuaizhao,cancellationToken:quxiaoLingpaiYuan.Token);
            quxiaoLingpaiYuan.Token.ThrowIfCancellationRequested();
            lastErrors=jieguo.Errors;lastLog=jieguo.Log;
            var zhiqianZhi=Stm32IocDocument.ActivePins(jixian);
            var zhihouZhi=Stm32IocDocument.ActivePins(jieguo.Ioc);
            if(!jieguo.Succeeded){tishi="本地校验未接受此参数："+string.Join("；",jieguo.Errors);return;}
            if(zhiqianZhi.Count!=zhihouZhi.Count||zhiqianZhi.Any(k=>!zhihouZhi.TryGetValue(k.Key,out var v)||v!=k.Value))
            {tishi="该设置会改变已配置引脚，未修改工程。请先明确调整对应模式。";return;}
            if(!ReferenceEquals(project,laiyuan)||Stm32OfficialProjectStore.Fingerprint(laiyuan)!=zhiwen)
            {tishi="工程已改变，没有应用之前的结果。";return;}
            quxiaoLingpaiYuan.Token.ThrowIfCancellationRequested();
            undo.Push(Stm32OfficialProjectStore.Clone(laiyuan));redo.Clear();
            var yiquerenXiang=engine.Confirm(kuaizhao,null,quxiaoLingpaiYuan.Token);if(!yiquerenXiang.Succeeded){tishi=string.Join("；",yiquerenXiang.Errors);return;}project=yiquerenXiang.Project!;dirty=true;
            tishi=$"已在本地确认 {ip.Instance}.{parameter.Name} = {value}。";
        }
        catch(OperationCanceledException){tishi="已取消，工程未更改。";}
        catch(Exception yichang){tishi="未更改工程："+yichang.Message;lastLog=yichang.ToString();lastErrors=[yichang.Message];}
        finally{operation=null;SetBusy(false);_moshiTishiGongcheng=project;_moshiTishiShili=ip.Instance;_moshiTishi=tishi;RefreshWorkspace();szzt(tishi);}
    }
}