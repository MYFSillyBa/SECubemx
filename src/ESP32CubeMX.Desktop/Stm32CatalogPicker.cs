using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Layout;
using Avalonia.Input;
using Avalonia.Media;
using ESP32CubeMX.Core;

namespace ESP32CubeMX.Desktop;

/// <summary>One searchable catalog, with distinct entry types and distinct authoring capabilities.
/// HAL2 entries can never reach the HAL1 CreateProject callback.</summary>
internal sealed class Stm32CatalogPicker : UserControl
{
    private static T Id<T>(T c,string id) where T:Control {AutomationProperties.SetAutomationId(c,id);return c;}
    internal static TextBlock Message(string text,bool title=false)=>new(){Text=text,TextWrapping=TextWrapping.Wrap,
        Foreground=title?Ui.Ink:Ui.Muted,FontSize=title?16:12,FontWeight=title?FontWeight.SemiBold:FontWeight.Normal};
    internal static Border Card(Control child)=>new(){Background=Ui.Panel,BorderBrush=Ui.Edge,BorderThickness=new Thickness(1),CornerRadius=new(6),Padding=new Thickness(9),Child=child};
    internal static Stm32OfficialDevice DiagramDevice(Stm32Hal2DeviceEntry e,Stm32Hal2Pinout pinout)=>
        new(new(e.Id,e.ReferenceName,"HAL2_READ_ONLY","",e.Family,e.Line,pinout.PackageName),"",pinout.ToOfficialPins(),[],new Dictionary<string,string>());
    internal static string Source(object entry)=>entry is Stm32Hal2DeviceEntry?"HAL2 / CubeMX2":"HAL1 / CubeMX";
    private static string Family(object entry)=>entry is Stm32Hal2DeviceEntry h?h.Family:((Stm32DeviceEntry)entry).Family;
    private static string DeviceName(object entry)=>entry is Stm32Hal2DeviceEntry h?h.ReferenceName:((Stm32DeviceEntry)entry).ReferenceName;
    private static string Package(object entry)=>entry is Stm32Hal2DeviceEntry h?h.Package:((Stm32DeviceEntry)entry).Package;

    public Stm32CatalogPicker(Stm32OfficialDatabase? legacy,Stm32Hal2Catalog? hal2,
        Func<Stm32DeviceEntry,Task> createLegacy,Func<Stm32Hal2Catalog,Stm32Hal2DeviceEntry,string?,Task> showHal2,string? hal2Error=null,Action<Stm32Hal2Catalog>? catalogChanged=null)
    {
        object[] dqtm()=>(legacy?.Entries.Cast<object>()??[]).Concat(hal2?.Entries.Cast<object>()??[])
            .OrderBy(DeviceName,StringComparer.OrdinalIgnoreCase).ThenBy(Source,StringComparer.Ordinal).ToArray();
        var all=dqtm();
        string[] Families()=>["全部系列",..all.Select(Family).Where(x=>x.Length>0).Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(x=>x)];
        var xilie=Id(new ComboBox{ItemsSource=Families(),SelectedIndex=0,MinWidth=165},"Stm32CatalogFamily");
        var search=Id(new TextBox{Watermark="搜索芯片、封装、系列或完整型号",MinWidth=220},"Stm32CatalogSearch");
        ListBox liebiao=Id(new ListBox{ItemTemplate=new FuncDataTemplate<object>((item,_)=>new TextBlock{Text=item is null?"":$"{DeviceName(item)} · {Package(item)} · {Family(item)}",
                FontSize=12.5,Foreground=Ui.Ink,TextTrimming=TextTrimming.CharacterEllipsis})},"Stm32CatalogResults");
        var preview=Id(new ContentControl{Content=Message("选择精确型号后显示实际封装和能力。")},"Stm32CatalogPreview");
        var shuliang=Id(Message(""),"Stm32CatalogCount");
        var caozuo=Id(new Button{Content="使用该型号",IsEnabled=false,Background=Ui.Accent,Foreground=Brushes.White,
            Padding=new Thickness(16,8),HorizontalAlignment=HorizontalAlignment.Right},"Stm32CatalogOpen");
        bool opening=false,applyingFilter=false,selectionWasAutomatic=false;int generation=0;
        bool Matches(object e,string q)=>q.Length==0||
            new[]{DeviceName(e),Package(e),Family(e),Source(e)}.Concat(e is Stm32Hal2DeviceEntry h?
                h.OrderCodes.Concat([h.Id,h.DieName,h.Line,h.PackName,h.PackVersion]):[((Stm32DeviceEntry)e).Id,((Stm32DeviceEntry)e).DescriptorName,((Stm32DeviceEntry)e).Rpn,((Stm32DeviceEntry)e).Line])
            .Any(t=>t.Contains(q,StringComparison.OrdinalIgnoreCase));
        bool ExactMatch(object e,string q)
        {
            if(q.Length==0)return false;
            return new[]{DeviceName(e)}.Concat(e is Stm32Hal2DeviceEntry hal2Entry?
                hal2Entry.OrderCodes:[((Stm32DeviceEntry)e).DescriptorName,((Stm32DeviceEntry)e).Rpn])
                .Any(value=>string.Equals(value,q,StringComparison.OrdinalIgnoreCase));
        }
        void Filter()
        {
            string q=search.Text?.Trim()??"",f=xilie.SelectedItem?.ToString()??"全部系列";
            var previous=selectionWasAutomatic?null:liebiao.SelectedItem;
            var pipeiJieguoJi=all.Where(e=>(f=="全部系列"||Family(e).Equals(f,StringComparison.OrdinalIgnoreCase))&&Matches(e,q)).ToArray();
            var exact=pipeiJieguoJi.Where(e=>ExactMatch(e,q)).Take(2).ToArray();
            applyingFilter=true;
            try
            {
                liebiao.ItemsSource=pipeiJieguoJi;
                liebiao.SelectedItem=exact.Length==1?exact[0]:previous is not null&&pipeiJieguoJi.Contains(previous)?previous:null;
                selectionWasAutomatic=exact.Length==1&&!ReferenceEquals(previous,exact[0]);
            }
            finally{applyingFilter=false;}
            shuliang.Text=$"当前 {pipeiJieguoJi.Length} / {all.Length} 个型号记录";
            caozuo.IsEnabled=liebiao.SelectedItem is not null&&!opening;caozuo.Content="使用该型号";
            if(liebiao.SelectedItem is null)preview.Content=Message(pipeiJieguoJi.Length==0?"没有符合条件的型号记录。":"选择型号后查看实际封装。");
        }
        xilie.SelectionChanged+=(_,_)=>Filter();search.TextChanged+=(_,_)=>Filter();
        search.KeyDown+=(_,e)=>{
            if(e.Key!=Key.Enter||opening)return;
            // Enter chooses the sole visible result; never guess among several matches.
            if(liebiao.Items.Count==1){liebiao.SelectedItem=liebiao.Items[0];selectionWasAutomatic=false;}
            if(liebiao.SelectedItem is not null)caozuo.Focus();
            e.Handled=true;
        };
        liebiao.SelectionChanged+=async(_,_)=>{
            if(!applyingFilter)selectionWasAutomatic=false;
            int qingqiu=++generation;object? yiXuanxiang=liebiao.SelectedItem;
            caozuo.IsEnabled=yiXuanxiang is not null&&!opening;
            caozuo.Content="使用该型号";
            if(yiXuanxiang is null){preview.Content=Message(liebiao.Items.Count==0?"没有符合条件的型号记录。":"选择型号后查看实际封装。");return;}
            preview.Content=Message("读取器件描述符…");
            try
            {
                Stm32OfficialDevice? d=await Task.Run(()=>{
                    if(yiXuanxiang is Stm32DeviceEntry jiuXiang)return legacy!.LoadDevice(jiuXiang);
                    var h=(Stm32Hal2DeviceEntry)yiXuanxiang;string? p=hal2!.ResolveDescriptor(h,"pinout");
                    return p is null?null:DiagramDevice(h,Stm32Hal2Metadata.LoadPinout(p));
                });
                if(qingqiu!=generation||!ReferenceEquals(yiXuanxiang,liebiao.SelectedItem))return;
                var neirong=new Grid{RowDefinitions=new("Auto,*"),RowSpacing=8};
                neirong.Children.Add(Message($"{DeviceName(yiXuanxiang)} · {Package(yiXuanxiang)}"+"\n选择型号后可查看支持的引脚、外设和时钟。",true));
                Control shitu=d is null?Message("没有经过匹配的封装描述，不能绘制引脚。"):
                    new Stm32OfficialPackageView(d,new Dictionary<string,string>(),null,_=>{});
                Grid.SetRow(shitu,1);neirong.Children.Add(shitu);preview.Content=neirong;
            }
            catch(Exception ex){if(qingqiu==generation)preview.Content=Message("未能读取对应封装描述："+ex.Message);}
        };
        caozuo.Click+=async(_,_)=>{
            if(opening||liebiao.SelectedItem is not {} tiaomu)return;opening=true;caozuo.IsEnabled=false;
            try
            {
                if(tiaomu is Stm32Hal2DeviceEntry h)
                {
                    var chaxun=search.Text?.Trim();
                    var jingquePipei=h.OrderCodes.FirstOrDefault(s=>string.Equals(s,chaxun,StringComparison.OrdinalIgnoreCase));
                    await showHal2(hal2!,h,jingquePipei);
                }
                else await createLegacy((Stm32DeviceEntry)tiaomu);
            }
            catch(Exception ex){preview.Content=Message("无法打开此型号："+ex.Message);}
            finally{opening=false;caozuo.IsEnabled=liebiao.SelectedItem is not null;}
        };
        Filter();
        var toubu=new StackPanel{Spacing=5};toubu.Children.Add(Message("选择精确的 STM32 型号",true));
        var overview=Message($"共 {all.Length} 个型号记录，输入完整型号（如 STM32C531CBT6）可直接选中对应版本。");
        toubu.Children.Add(overview);
        if(hal2 is null)toubu.Children.Add(Message("未发现内置芯片资料"+(string.IsNullOrWhiteSpace(hal2Error)?"。":("："+hal2Error))));
        var filters=new WrapPanel{Children={xilie,search}};foreach(Control c in filters.Children)c.Margin=new Thickness(0,0,7,4);
        toubu.Children.Add(filters);toubu.Children.Add(shuliang);
        var zhuti=new Grid{ColumnDefinitions=new("*,8,390")};zhuti.Children.Add(Card(liebiao));var side=Card(preview);Grid.SetColumn(side,2);zhuti.Children.Add(side);
        var mianban=new Grid{Margin=new Thickness(12),RowDefinitions=new("Auto,*,Auto"),RowSpacing=8};
        var dibu=new Grid{ColumnDefinitions=new("*,Auto")};
        var manage=Id(new Button{Content="芯片包管理",HorizontalAlignment=HorizontalAlignment.Left},"SupportPacksFromPicker");
        manage.Click+=async(_,_)=>{
            if(TopLevel.GetTopLevel(this) is not Window suoyouzhe)return;
            try{
                manage.IsEnabled=false;await new Stm32SupportPackageWindow().ShowDialog(suoyouzhe);
                // Firmware packs alone do not imply new chips. Ask the same device catalog provider again.
                var keyongXiang=await Task.Run(Stm32Hal2Catalog.Discover);
                if(keyongXiang!=null){
                    ++generation;var xuanzhongXilie=xilie.SelectedItem as string;
                    var shangyiZhi=liebiao.SelectedItem;hal2=keyongXiang;catalogChanged?.Invoke(keyongXiang);all=dqtm();xilie.ItemsSource=Families();
                    xilie.SelectedItem=(xuanzhongXilie!=null&&Families().Contains(xuanzhongXilie))?xuanzhongXilie:"全部系列";
                    Filter();overview.Text=$"共 {all.Length} 个型号记录，输入完整型号（如 STM32C531CBT6）可直接选中对应版本。";
                    if(liebiao.SelectedItem is null&&shangyiZhi!=null)liebiao.SelectedItem=liebiao.Items.OfType<object>().FirstOrDefault(x=>Source(x)==Source(shangyiZhi)&&DeviceName(x)==DeviceName(shangyiZhi)&&Package(x)==Package(shangyiZhi));
                }
            }
            catch(Exception ex){preview.Content=Message("无法打开芯片包管理或刷新型号："+ex.Message);}
            finally{manage.IsEnabled=true;}
        };
        dibu.Children.Add(manage);Grid.SetColumn(caozuo,1);dibu.Children.Add(caozuo);
        mianban.Children.Add(toubu);Grid.SetRow(zhuti,1);mianban.Children.Add(zhuti);Grid.SetRow(dibu,2);mianban.Children.Add(dibu);
        Content=mianban;
    }
}

