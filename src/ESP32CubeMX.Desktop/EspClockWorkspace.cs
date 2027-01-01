using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using ESP32CubeMX.Core;

namespace ESP32CubeMX.Desktop;

public sealed partial class MainWindow
{
    private bool allClockNodes;
    private double clockZoom=1;
    private string selectedClockNode="CPU";
    private static T ClockId<T>(T control,string id) where T:Control
    {
        AutomationProperties.SetAutomationId(control,id);return control;
    }

    // Editors come from the target/SDK capability model, not a static superset of registers.
    private void AddDetailedClockEditors()
    {
        var xiangmuXiangJi=EspClockSdkCatalog.Fields(project).Concat(EspClockSdkCatalog.InactiveOverrides(project)).Select(f=>(f,sdk:true))
            .Concat(EspClockEngineering.Fields(project).Select(f=>(f,sdk:false))).ToArray();
        if(xiangmuXiangJi.Length==0)return;
        clocks.Children.Add(Heading("时钟配置明细"));
        clocks.Children.Add(Sub("只显示当前芯片、工程与 SDK 支持的项目。修改条件项后先应用，再填写新出现的字段。"));
        foreach(var fenzu in xiangmuXiangJi.GroupBy(x=>x.f.Group))
        {
            var ziduanJi=new StackPanel{Spacing=5};
            foreach(var (ziduan,kaifabao) in fenzu)
            {
                string biaoshi=ziduan.Id,aid=(kaifabao?"EspClockSdk":"EspClockExtra")+biaoshi;
                var wangge=new Grid{ColumnDefinitions=new("1.15*,1*,1.65*"),ColumnSpacing=12,Margin=new Thickness(1,2)};
                var biaoqian=new TextBlock{Text=ziduan.Label+(string.IsNullOrEmpty(ziduan.Unit)?"":"  ·  "+ziduan.Unit),
                    TextWrapping=TextWrapping.Wrap,VerticalAlignment=VerticalAlignment.Center,FontSize=13,Foreground=Ui.Ink};
                var rongqiKuang=ClockInput(aid,ziduan.Label,ziduan.Value,ziduan.Hint,(ProjectConfig p,string text,out string error)=>
                    kaifabao?EspClockSdkCatalog.TrySet(p,biaoshi,text,out error):EspClockEngineering.TrySet(p,biaoshi,text,out error));
                if(kaifabao&&string.IsNullOrEmpty(ziduan.Value))rongqiKuang.Watermark="SDK 默认";
                var tishi=new TextBlock{Text=ziduan.Hint,TextWrapping=TextWrapping.Wrap,FontSize=11,Foreground=Ui.Muted,VerticalAlignment=VerticalAlignment.Center};
                ToolTip.SetTip(biaoqian,biaoshi);Grid.SetColumn(rongqiKuang,1);Grid.SetColumn(tishi,2);
                wangge.Children.Add(biaoqian);wangge.Children.Add(rongqiKuang);wangge.Children.Add(tishi);ziduanJi.Children.Add(wangge);
            }
            var zhan=new StackPanel{Spacing=4};
            zhan.Children.Add(new TextBlock{Text=fenzu.Key,FontWeight=FontWeight.SemiBold,Foreground=Ui.Accent,FontSize=14});zhan.Children.Add(ziduanJi);
            clocks.Children.Add(new Border{Child=zhan,Background=Ui.Subtle,Padding=new Thickness(12,8),CornerRadius=new CornerRadius(6)});
        }
    }

    private Control gjesps(ClockTreeModel model)
    {
        var gen=new StackPanel{Spacing=6};
        var jiedianJi=ClockDiagram.AllNodes(model);
        if(!jiedianJi.ContainsKey(selectedClockNode))selectedClockNode="CPU";
        var bar=new WrapPanel();
        var qiehuanXiang=ClockId(new CheckBox{Content="显示所有时钟源",IsChecked=allClockNodes,VerticalAlignment=VerticalAlignment.Center},"EspClockTreeAll");
        var minus=ClockId(new Button{Content="−",Margin=new Thickness(6,0,0,0)},"EspClockTreeZoomOut");
        var plus=ClockId(new Button{Content="+"},"EspClockTreeZoomIn");
        var reset=ClockId(new Button{Content="100%"},"EspClockTreeZoomReset");
        AutomationProperties.SetName(minus,"缩小时钟图");AutomationProperties.SetName(plus,"放大时钟图");AutomationProperties.SetName(reset,"还原时钟图比例");
        var jiedianXuanzeqi=ClockId(new ComboBox{ItemsSource=jiedianJi.Keys.OrderBy(k=>k.StartsWith('@')?1:0).ThenBy(k=>k,StringComparer.Ordinal)
            .Select(k=>k.TrimStart('@')).ToArray(),SelectedItem=selectedClockNode.TrimStart('@'),MinWidth=125,MaxWidth=235},"EspClockTreeNode");
        AutomationProperties.SetName(jiedianXuanzeqi,"定位时钟节点");ToolTip.SetTip(jiedianXuanzeqi,"用键盘定位时钟或已启用的外设");
        foreach(var c in new Control[]{qiehuanXiang,minus,reset,plus,new TextBlock{Text="   定位节点  ",VerticalAlignment=VerticalAlignment.Center,Foreground=Ui.Muted},jiedianXuanzeqi})bar.Children.Add(c);
        var ribbon=new Grid{ColumnDefinitions=new("*,Auto"),ColumnSpacing=8,Margin=new Thickness(1,2)};
        var shuomingWenzi=new StackPanel{Spacing=1,VerticalAlignment=VerticalAlignment.Center};
        shuomingWenzi.Children.Add(new TextBlock{Text="时钟路径",FontSize=16,FontWeight=FontWeight.SemiBold,Foreground=Ui.Ink});
        shuomingWenzi.Children.Add(new TextBlock{Text=ChipCatalog.Get(project.Target).Name+"  /  启动 · 总线 · 外设",FontSize=11,Foreground=Ui.Muted});
        foreach(var b in new[]{minus,reset,plus}){b.Background=Ui.Subtle;b.Foreground=Ui.Accent;b.BorderBrush=Ui.Edge;b.BorderThickness=new Thickness(1);b.CornerRadius=new CornerRadius(4);b.Padding=new Thickness(8,4);b.Margin=new Thickness(2,0);}
        Grid.SetColumn(bar,1);ribbon.Children.Add(shuomingWenzi);ribbon.Children.Add(bar);gen.Children.Add(ribbon);
        var viewport=ClockId(new ScrollViewer{HorizontalScrollBarVisibility=ScrollBarVisibility.Auto,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,
            MaxHeight=420,Background=Brush.Parse("#F7FAFC")},"EspClockTreeViewport");
        var xiangqing=ClockId(new TextBlock{Foreground=Ui.Ink,TextWrapping=TextWrapping.Wrap,FontSize=13},"EspClockTreeDetails");
        var edit=ClockId(new Button{Content="定位输入框",VerticalAlignment=VerticalAlignment.Center},"EspClockTreeEdit");
        var inline=ClockId(new TextBox{IsVisible=false,Height=25,MinHeight=0,Padding=new Thickness(3,0),
            TextAlignment=TextAlignment.Center,VerticalContentAlignment=VerticalAlignment.Center,FontSize=13,BorderBrush=Ui.Accent,BorderThickness=new Thickness(1),CornerRadius=new CornerRadius(2)},"EspClockNodeValue");
        var overlay=new Canvas();overlay.Children.Add(inline);
        var surface=new Grid();surface.Children.Add(overlay);
        var transformed=new LayoutTransformControl{Child=surface,HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Top};
        viewport.Content=transformed;
        string? inlineKey=null,inlineId=null;
        ClockDiagram? diagram=null;
        void PlaceInline(){
            if(inlineKey==null||diagram?.NodeBox(inlineKey) is not {} juxing)return;
            Canvas.SetLeft(inline,juxing.X+7);Canvas.SetTop(inline,juxing.Y+23);inline.Width=Math.Max(64,juxing.Width-14);
        }
        void EditInline(string key){
            if(EditorId(key) is not {} id || !clockFields.TryGetValue(id,out var f))return;
            inlineId=id;inlineKey=key;inline.Text=f.Input.Text;inline.Watermark=f.Input.Watermark;inline.IsVisible=true;PlaceInline();
            ToolTip.SetTip(inline,ToolTip.GetTip(f.Input));AutomationProperties.SetName(inline,AutomationProperties.GetName(f.Input)+" · 图内输入");
            inline.Focus();inline.SelectAll();
        }
        inline.TextChanged+=(_,_)=>{if(inline.IsVisible&&inlineId!=null&&clockFields.TryGetValue(inlineId,out var f)&&f.Input.Text!=inline.Text)f.Input.Text=inline.Text;};
        inline.LostFocus+=(_,_)=>{inline.IsVisible=false;inlineKey=null;inlineId=null;};
        inline.KeyDown+=(_,e)=>{
            if(inlineId==null||!clockFields.TryGetValue(inlineId,out var f))return;
            if(e.Key==Key.Enter){
                e.Handled=true;string id=inlineId;if(ApplyClockEdits()&&clockFields.TryGetValue(id,out var again)){again.Input.Focus();again.Input.SelectAll();}
            }else if(e.Key==Key.Escape){e.Handled=true;inline.Text=f.Initial;f.Input.Text=f.Initial;clockDraft.Remove(inlineId);pdszyl();}
        };
        bool selectingOnCanvas=false;
        double NaturalWidth()=>Math.Max(ClockDiagram.SuggestedWidth(model,allClockNodes),Math.Clamp(viewport.Bounds.Width-16,0,1500));
        void cjt()
        {
            if(diagram!=null)surface.Children.Remove(diagram);
            var graph=diagram=new ClockDiagram(model,clockFields.ContainsKey("EspClockRtcFastSource"),allClockNodes){
                Width=NaturalWidth(),Height=ClockDiagram.SuggestedHeight(model,allClockNodes),
                SelectedNode=selectedClockNode,HorizontalAlignment=HorizontalAlignment.Left,
                CanEditNode=k=>EditorId(k) is {} id && clockFields.ContainsKey(id)};
            graph.EditRequested+=k=>{
                selectedClockNode=k;selectingOnCanvas=true;
                try{jiedianXuanzeqi.SelectedItem=k.TrimStart('@');}finally{selectingOnCanvas=false;}
                xsxxxx();
                EditInline(k);
            };
            surface.Children.Insert(0,graph);transformed.LayoutTransform=new ScaleTransform(clockZoom,clockZoom);PlaceInline();
            reset.Content=clockZoom.ToString("0%");minus.IsEnabled=clockZoom>.6;plus.IsEnabled=clockZoom<2;
        }
        string? EditorId(string key)=>key switch
        {
            "CPU"=>"EspClockCpuMHz","RTC_SLOW"=>"EspClockRtcSource","RTC_FAST"=>"EspClockRtcFastSource","XTAL"=>"EspClockXtalMHz",
            "FlashCLK"=>"EspClockSdk"+EspClockSdkCatalog.Flash,"PSRAMCLK"=>"EspClockSdk"+EspClockSdkCatalog.Ram,
            _ when key.StartsWith("I2S",StringComparison.Ordinal)&&key.EndsWith(".MCLK",StringComparison.Ordinal)=>"EspClockExtra"+key[..^5]+".MclkTargetHz",
            _ when key.StartsWith("I2S",StringComparison.Ordinal)&&key.EndsWith(".BCLK",StringComparison.Ordinal)=>"EspClockExtra"+key[..^5]+".Bits",
            _ when key.StartsWith("I2S",StringComparison.Ordinal)&&key.EndsWith(".WS",StringComparison.Ordinal)=>"EspClock"+key[..^3]+"Rate",
            _ when key.StartsWith('@')=>clockFields.ContainsKey("EspClock"+key[1..]+"Rate")?"EspClock"+key[1..]+"Rate":"EspClock"+key[1..]+"Source",
            _=>null
        };
        void Zoom(double value){clockZoom=Math.Clamp(Math.Round(value,2),.6,2);cjt();}
        minus.Click+=(_,_)=>Zoom(clockZoom-.2);plus.Click+=(_,_)=>Zoom(clockZoom+.2);reset.Click+=(_,_)=>Zoom(1);
        qiehuanXiang.IsCheckedChanged+=(_,_)=>{allClockNodes=qiehuanXiang.IsChecked==true;cjt();};
        gen.Children.Add(new Border{BorderBrush=Ui.Edge,BorderThickness=new Thickness(1),CornerRadius=new CornerRadius(6),Child=viewport});
        // Inspector controls were created before registering chart events.
        var hangWenben=new Grid{ColumnDefinitions=new("*,Auto"),ColumnSpacing=12};Grid.SetColumn(edit,1);hangWenben.Children.Add(xiangqing);hangWenben.Children.Add(edit);
        gen.Children.Add(new Border{Background=Ui.Subtle,Child=hangWenben,Padding=new Thickness(10),CornerRadius=new CornerRadius(4)});
        void xsxxxx()
        {
            if(!jiedianJi.TryGetValue(selectedClockNode,out var jiedian))return;
            var yijianXiang=new HashSet<string>(StringComparer.Ordinal);var chain=new List<string>();ClockNode? up=jiedian;
            while(up!=null&&yijianXiang.Add(up.Name)){chain.Add(up.Name.TrimStart('@'));up=jiedianJi.GetValueOrDefault(up.Parent);}
            chain.Reverse();
            var consumers=jiedianJi.Values.Where(n=>n.Parent==jiedian.Name).Select(n=>n.Name.TrimStart('@')).OrderBy(n=>n,StringComparer.Ordinal).ToArray();
            bool canEdit=EditorId(jiedian.Name) is {} id && clockFields.ContainsKey(id);
            var fenzhi=jiedian.Name.StartsWith('@')?model.Branches.FirstOrDefault(b=>ClockDiagram.BranchId(b.Peripheral.Instance)==jiedian.Name):null;
            string zhuangtaiXinxi=fenzhi!=null?fenzhi.Rate+"  ·  "+fenzhi.Divider:jiedian.Rate+"  ·  "+jiedian.Relation;
            if(fenzhi==null)zhuangtaiXinxi+=jiedian.Approximate?"（标称估算，非实测）":jiedian.Hertz==null?"（待 SDK 或硬件确定）":"（配置推导，非实测）";
            string yuanyin=canEdit?"可配置 · 点击图框可直接填写":jiedian.Name=="XTAL"?"只读：此目标的晶振固定或由硬件检测":jiedian.Parent.Length==0?"只读：硬件或 SDK 管理的时钟源":"只读：跟随上游与驱动配置";
            xiangqing.Text=string.Join(" → ",chain)+"  ·  "+zhuangtaiXinxi+"\n"+yuanyin+(consumers.Length==0?"":"   |   下游："+string.Join("、",consumers));
            edit.IsEnabled=canEdit;if(diagram!=null){diagram.SelectedNode=jiedian.Name;diagram.InvalidateVisual();}
        }
        viewport.SizeChanged+=(_,_)=>{if(diagram!=null){double kuandu=NaturalWidth();if(Math.Abs(diagram.Width-kuandu)>1){diagram.Width=kuandu;PlaceInline();}}};
        jiedianXuanzeqi.SelectionChanged+=(_,_)=>{
            if(jiedianXuanzeqi.SelectedItem is not string s)return;
            selectedClockNode=jiedianJi.ContainsKey(s)?s:ClockDiagram.BranchId(s);
            if(!allClockNodes&&diagram?.IsInProjection(selectedClockNode)==false)qiehuanXiang.IsChecked=true;
            xsxxxx();var dangqianZhi=diagram;string jian=selectedClockNode;
            if(!selectingOnCanvas)Dispatcher.UIThread.Post(()=>{if(ReferenceEquals(dangqianZhi,diagram))dangqianZhi?.Reveal(jian);},DispatcherPriority.Loaded);
        };
        edit.Click+=(_,_)=>{if(EditorId(selectedClockNode) is {} id&&clockFields.TryGetValue(id,out var f)){f.Input.BringIntoView();f.Input.Focus();f.Input.SelectAll();}};
        // Build after the details controls exist; avoid event handlers observing a partially constructed page.
        clockPreviewChart=(next,preview)=>{
            model=next;var refreshed=ClockDiagram.AllNodes(next);
            if(!jiedianJi.Keys.ToHashSet(StringComparer.Ordinal).SetEquals(refreshed.Keys)){
                string saved=selectedClockNode;jiedianJi=refreshed;
                jiedianXuanzeqi.ItemsSource=jiedianJi.Keys.OrderBy(k=>k.StartsWith('@')?1:0).ThenBy(k=>k,StringComparer.Ordinal).Select(k=>k.TrimStart('@')).ToArray();
                selectedClockNode=jiedianJi.ContainsKey(saved)?saved:"CPU";jiedianXuanzeqi.SelectedItem=selectedClockNode.TrimStart('@');
            }else jiedianJi=refreshed;
            var pianyi=viewport.Offset;cjt();viewport.Offset=pianyi;xsxxxx();
            shuomingWenzi.Children.OfType<TextBlock>().Last().Text=ChipCatalog.Get(project.Target).Name+(preview?"  /  实时预览 · 尚未应用":"  /  启动 · 总线 · 外设");
        };
        gen.Children.Add(BuildEspClockComparison());
        cjt();xsxxxx();return gen;
    }
}
