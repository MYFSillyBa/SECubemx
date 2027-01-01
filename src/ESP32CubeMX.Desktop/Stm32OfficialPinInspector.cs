using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Media;
using ESP32CubeMX.Core;

namespace ESP32CubeMX.Desktop;

internal sealed partial class Stm32OfficialWindow
{

    private Control gjyjbjq(Stm32OfficialPin pin)
    {
        var zhan=new StackPanel{Spacing=7,Margin=new Thickness(5)};
        zhan.Children.Add(Text("引脚属性",true));
        zhan.Children.Add(new Border{Background=Brush.Parse("#E2EFF2"),Padding=new Thickness(12),CornerRadius=new CornerRadius(3),
            Child=Stack(Text("焊盘 "+pin.Position+" · "+(pin.IsIo?"输入/输出 (I/O)":pin.Type)),Text(pin.Name,true))});
        if(project is null) return zhan;
        var siblings=device?.Pins.Where(p=>!p.IsVirtual&&Stm32OfficialPackageView.SamePhysicalPosition(p.Position,pin.Position)).DistinctBy(p=>p.Name,StringComparer.OrdinalIgnoreCase).ToArray()??[];
        if(siblings.Length>1)
        {
            var aliases=PinId(new ComboBox{ItemsSource=siblings.Select(p=>p.Name).ToArray(),SelectedItem=pin.Name,HorizontalAlignment=HorizontalAlignment.Stretch},"Stm32PhysicalAliases");
            aliases.SelectionChanged+=(_,_)=>{if(aliases.SelectedItem is string mingcheng&&mingcheng!=pin.Name){selectedPin=mingcheng;_xuanzhongWeizhi=pin.Position;_inspectorIndex=0;RefreshWorkspace();}};
            zhan.Children.Add(Field("同一物理焊盘的官方名称",aliases));
        }
        var yingshe=PinAssignments;var jiuXiang=yingshe.GetValueOrDefault(pin.Name)??"";
        var xuanxiang=Stm32OfficialPinEditing.Choices(pin,jiuXiang);
        if(xuanxiang.Count<=1){zhan.Children.Add(Text("此焊盘没有可配置信号；电源、地和固定功能不会被当作 GPIO。"));return zhan;}
        if(!Stm32OfficialPinAliases.Addressable(device,pin.Name))
        {
            zhan.Children.Add(Text("此焊盘的官方名称含空格或特殊符号，当前命令接口未证实能无歧义定位。为避免改错引脚，此处只读；请在 STM32CubeMX 中配置后导入 IOC。"));
            zhan.Children.Add(Text("官方信号："+string.Join(" / ",xuanxiang.Skip(1).Select(c=>c.Caption))));
            if(jiuXiang.Length>0)zhan.Children.Add(Text("当前配置："+jiuXiang));
            return zhan;
        }
        var xuanzeXiang=PinId(new ComboBox{ItemsSource=xuanxiang,HorizontalAlignment=HorizontalAlignment.Stretch,
            SelectedItem=xuanxiang.FirstOrDefault(c=>Stm32OfficialPinEditing.Same(c.Value,jiuXiang))??xuanxiang[0],
            ItemTemplate=new Avalonia.Controls.Templates.FuncDataTemplate<Stm32PinChoice>((c,_)=>Stm32ChineseUi.Caption(c is null?"":Stm32ChineseUi.Pin(c),c?.Value??"",c?.Caption))},"Stm32PinFunction");
        var biaoqian=PinId(new TextBox{Text=Stm32OfficialPinEditing.Parameter(project,pin.Name,"GPIO_Label"), Watermark="自定义信号名称，例如 LED_STATUS"},"Stm32PinLabel");
        var suodingXiang=PinId(new CheckBox{Content="锁定引脚",IsChecked=Stm32OfficialPinEditing.Locked(project,pin.Name)},"Stm32PinLock");
        ToolTip.SetTip(suodingXiang,"防止在本工具中意外更改该引脚的功能。取消后可重新分配，不改变芯片电气参数。");
        zhan.Children.Add(Field("功能",xuanzeXiang));zhan.Children.Add(Field("信号标签",biaoqian));
        string bianti=RequiredPinMode(pin);
        var remap=PinId(new CheckBox{Content="随本次应用启用 SYS."+bianti,IsVisible=bianti.Length>0,IsChecked=false},"Stm32PinRemap");
        if(bianti.Length>0){zhan.Children.Add(Text($"这是同一物理脚的替代映射，原厂要求先启用 SYS.{bianti}。未勾选不会改变重映射。"));zhan.Children.Add(remap);}
        var details=Text("");zhan.Children.Add(details);
        var ziduanJi=new StackPanel{Spacing=7};zhan.Children.Add(ziduanJi);zhan.Children.Add(suodingXiang);
        var edits=new Dictionary<string,string>(StringComparer.Ordinal);
        var peizhiZiliao=jzgpiopzzl();
        void Draw()
        {
            edits.Clear();ziduanJi.Children.Clear();
            if(xuanzeXiang.SelectedItem is not Stm32PinChoice c)return;
            bool yifenpeiXiang=c.Value.Length>0;biaoqian.IsEnabled=yifenpeiXiang;suodingXiang.IsEnabled=yifenpeiXiang||Stm32OfficialPinEditing.Locked(project,pin.Name);
            string? suoyouzhe=Stm32OfficialPinEditing.OwnerOf(yingshe,pin.Name,c);
            details.Text=suoyouzhe is not null?$"此信号已由 {suoyouzhe} 分配。":
                c.Alternate is int fuyongGongneng?$"复用功能 AF{fuyongGongneng} · {c.Value}":yifenpeiXiang?$"官方信号：{Stm32ChineseUi.Signal(c.Value)}":"";
            details.IsVisible=details.Text.Length!=0;
            if(!yifenpeiXiang||peizhiZiliao is null)return;
            var moshiXuanzexiang=device is not null&&Stm32OfficialPinEditing.Same(c.Value,jiuXiang)?
                Stm32NativeModeRules.ResolveGpioChoice(database,device,c,Stm32OfficialPinEditing.Parameter(project,pin.Name,"Mode")):c;
            foreach(var guige in Stm32PinGpioFields.For(peizhiZiliao,moshiXuanzexiang))
            {
                var p=guige.Parameter;string zhi=Stm32OfficialPinEditing.Same(c.Value,jiuXiang)?Stm32OfficialPinEditing.Parameter(project,pin.Name,p.Name,p.DefaultValue):p.DefaultValue;
                var xuanzeXiangJi=guige.Choices;
                if(xuanzeXiangJi.Count==0)continue;
                if(p.Name.StartsWith("GPIO_Pu",StringComparison.Ordinal)&&xuanzeXiangJi.Any(v=>v.Value=="GPIO_NOPULL")&&
                    xuanzeXiangJi.All(v=>v.Value is "GPIO_NOPULL" or "GPIO_PULLUP" or "GPIO_PULLDOWN"))
                {
                    if(xuanzeXiangJi.Count==1)continue;
                    var up=PinId(new CheckBox{Content="内部上拉",IsChecked=zhi=="GPIO_PULLUP",IsEnabled=xuanzeXiangJi.Any(v=>v.Value=="GPIO_PULLUP")},"Stm32PinPullUp");
                    var down=PinId(new CheckBox{Content="内部下拉",IsChecked=zhi=="GPIO_PULLDOWN",IsEnabled=xuanzeXiangJi.Any(v=>v.Value=="GPIO_PULLDOWN")},"Stm32PinPullDown");
                    up.Click+=(_,_)=>{if(up.IsChecked==true)down.IsChecked=false;edits[p.Name]=up.IsChecked==true?"GPIO_PULLUP":down.IsChecked==true?"GPIO_PULLDOWN":"GPIO_NOPULL";};
                    down.Click+=(_,_)=>{if(down.IsChecked==true)up.IsChecked=false;edits[p.Name]=down.IsChecked==true?"GPIO_PULLDOWN":up.IsChecked==true?"GPIO_PULLUP":"GPIO_NOPULL";};
                    ziduanJi.Children.Add(new WrapPanel{Children={up,down}});continue;
                }
                if(p.Name=="PinState"&&xuanzeXiangJi.Any(v=>v.Value=="GPIO_PIN_SET")&&xuanzeXiangJi.Any(v=>v.Value=="GPIO_PIN_RESET"))
                {
                    var high=PinId(new CheckBox{Content="初始高电平",IsChecked=zhi=="GPIO_PIN_SET"},"Stm32PinInitialHigh");
                    high.Click+=(_,_)=>edits[p.Name]=high.IsChecked==true?"GPIO_PIN_SET":"GPIO_PIN_RESET";ziduanJi.Children.Add(high);continue;
                }
                if(xuanzeXiangJi.Count<2)continue;
                string biaoti=p.Name.Contains("EXTI",StringComparison.OrdinalIgnoreCase)?"中断/事件触发方式":Stm32ChineseUi.Field(p.Name,p.Label);
                var liebiao=PinId(new ComboBox{ItemsSource=xuanzeXiangJi.ToList(),SelectedItem=xuanzeXiangJi.FirstOrDefault(o=>o.Value==zhi),
                    HorizontalAlignment=HorizontalAlignment.Stretch,ItemTemplate=Stm32ChineseUi.EnumTemplate()},"Stm32PinParam_"+p.Name);
                ToolTip.SetTip(liebiao,p.Name+" · "+p.Label+(p.Description.Length>0?"\n"+p.Description:""));
                liebiao.SelectionChanged+=(_,_)=>{if(liebiao.SelectedItem is Stm32OfficialChoice selected)edits[p.Name]=selected.Value;};
                ziduanJi.Children.Add(Field(biaoti,liebiao));
            }
        }
        xuanzeXiang.SelectionChanged+=(_,_)=>Draw();Draw();
        var apply=PinId(cjan("应用引脚配置",()=>
        {
            if(xuanzeXiang.SelectedItem is Stm32PinChoice selected)tjyj(pin,selected,biaoqian.Text??"",suodingXiang.IsChecked==true,edits,remap.IsChecked==true);
            return Task.CompletedTask;
        },true),"Stm32PinApply");
        apply.HorizontalAlignment=HorizontalAlignment.Stretch;apply.HorizontalContentAlignment=HorizontalAlignment.Center;zhan.Children.Add(apply);
        return zhan;
    }

    private string RequiredPinMode(Stm32OfficialPin pin)
    {
        if(project is null||device is null||pin.Variant is not ("PINREMAP" or "PINREMAP_10_12")||PinAssignments.ContainsKey(pin.Name))return "";
        if(project.Actions.Any(a=>a.Kind==Stm32OfficialActionKind.Mode&&a.Target=="SYS"&&a.Name==pin.Variant))return "";
        var shuju=Stm32IocDocument.Parse(string.IsNullOrWhiteSpace(project.VerifiedIoc)?project.InitialIoc:project.VerifiedIoc);
        if(shuju.Any(kv=>kv.Key.StartsWith("VP_SYS_",StringComparison.Ordinal)&&kv.Key.EndsWith(".Mode",StringComparison.Ordinal)&&kv.Value==pin.Variant))return "";
        var sys=device.Peripherals.FirstOrDefault(i=>i.Instance=="SYS");
        return sys is not null&&database.LoadProfile(sys).Modes.Any(m=>m.Name==pin.Variant&&!m.Abstract)?pin.Variant:"";
    }

    private void tjyj(Stm32OfficialPin pin,Stm32PinChoice next,string label,bool locked,IEnumerable<KeyValuePair<string,string>> parameters,bool enableVariant=false)
    {
        if(project is null||busy)return;
        if(!Stm32OfficialPinAliases.Addressable(device,pin.Name,next.Value)){szzt("这个官方引脚/信号名暂时无法通过命令接口无歧义定位，配置未更改。");return;}
        var yingshe=PinAssignments;
        var samePosition=device?.Pins.FirstOrDefault(p=>!p.IsVirtual&&p.IsIo&&Stm32OfficialPackageView.SamePhysicalPosition(p.Position,pin.Position)&&p.Name!=pin.Name&&yingshe.ContainsKey(p.Name));
        if(next.Value.Length>0&&samePosition is not null){szzt($"焊盘 {pin.Position} 已分配给 {samePosition.Name}，请先取消旧分配。");return;}
string jiuXiang=yingshe.GetValueOrDefault(pin.Name)??"";
        var wasLocked=Stm32OfficialPinEditing.Locked(project,pin.Name);
        if(wasLocked&&locked&&!Stm32OfficialPinEditing.Same(jiuXiang,next.Value)){szzt("请先取消当前引脚的锁定。");return;}
        if(Stm32OfficialPinEditing.OwnerOf(yingshe,pin.Name,next) is {} qitaXiang){szzt($"{next.Value} 已分配给 {qitaXiang}，请先取消该引脚的分配。");return;}
        label=label.Trim();var priorLabel=Stm32OfficialPinEditing.Parameter(project,pin.Name,"GPIO_Label");
        if(next.Value.Length!=0&&priorLabel!=label&&!Stm32OfficialPinEditing.ValidLabel(label)){szzt("标签必须是有效的 C 标识符，例如 LED_STATUS（字母、数字、下划线，且不能以数字开头）。");return;}
        var caozuoJi=new List<Stm32OfficialAction>();
        var bianti=RequiredPinMode(pin);
        if(next.Value.Length>0&&bianti.Length>0)
        {
            if(!enableVariant){szzt($"请在引脚属性中勾选启用 SYS.{bianti}，再应用。");return;}
            caozuoJi.Add(new(Stm32OfficialActionKind.Mode,"SYS",bianti));
        }
        bool changed=!Stm32OfficialPinEditing.Same(jiuXiang,next.Value);
        if(changed&&jiuXiang.Length!=0)caozuoJi.Add(new(Stm32OfficialActionKind.Pin,pin.Name,""));
        if(next.Value.Length!=0)
        {
            if(changed)caozuoJi.Add(new(Stm32OfficialActionKind.Pin,pin.Name,next.Value));
            if((changed&&label.Length!=0)||(!changed&&priorLabel!=label))caozuoJi.Add(new(Stm32OfficialActionKind.GpioParameter,pin.Name,"GPIO_Label",label));
            foreach(var (k,v) in parameters)
                if(changed||Stm32OfficialPinEditing.Parameter(project,pin.Name,k)!=v)caozuoJi.Add(new(Stm32OfficialActionKind.GpioParameter,pin.Name,k,v));
        }
        else locked=false;
        if(caozuoJi.Count==0&&wasLocked==locked){szzt("引脚配置没有变化。");return;}
        selectedPin=pin.Name;_xuanzhongWeizhi=pin.Position;_inspectorIndex=0;
        if(!bjgc(p=>{p.Actions.AddRange(caozuoJi); Stm32OfficialPinEditing.SetLocked(p,pin.Name,locked);}))return;
        szzt(next.Value.Length==0?$"{pin.Name} 已取消分配。":$"已应用 {pin.Name} → {Stm32ChineseUi.Pin(next)}"+(label.Length>0?$"（{label}）":"")+"。");
    }

}