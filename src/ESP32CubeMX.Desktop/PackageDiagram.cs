using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using ESP32CubeMX.Core;

namespace ESP32CubeMX.Desktop;

/// <summary>Physical top-view drawing. All pads derive from the selected package database.</summary>
public sealed class PackageDiagram : Control
{
    private static readonly IBrush CanvasColor=Brush.Parse("#F5F7F8"), GridDot=Brush.Parse("#DDE4E7");
    private static readonly IBrush Graphite=Brush.Parse("#263845"), GraphiteLight=Brush.Parse("#364C58");
    private static readonly IBrush Ink=Brush.Parse("#2D4452"), Muted=Brush.Parse("#5A6A75"), Accent=Brush.Parse("#22758D");
    private static readonly IBrush Available=Brush.Parse("#AFBDC6"), Selected=Brush.Parse("#15768D");
    private readonly List<(Rect Bounds,PhysicalPin Pin)> hits=[];
    private ProjectConfig? project;
    private DevicePackage? package;
    private PhysicalPin? selected,hovered;
    private string search="";
    private double scale=1;
    private readonly Stm32PackageCamera _camera = new();
    private readonly PackagePointerGesture _gesture = new();
    private IPointer? _pointer;
    private PhysicalPin? _pressedPin;
    private readonly Cursor _arrow = new(StandardCursorType.Arrow), _hand = new(StandardCursorType.Hand);
    private double unitsPerMm=1;
    private double labelSide=186,labelTop=150,labelBottom=158;
    private Point origin;
    private readonly bool previewOnly;
    public event Action<PhysicalPin>? PinSelected;
    public event Action<PhysicalPin>? PinMenuRequested;
    public event Action<double>? ZoomChanged;

    public PackageDiagram(bool previewOnly=false)
    {
        this.previewOnly=previewOnly;
        Focusable=!previewOnly;
        IsHitTestVisible=!previewOnly;
        ClipToBounds=true;
        MinHeight=previewOnly?150:280;
        Cursor=new Cursor(StandardCursorType.Arrow);
    }

    public void SetProject(ProjectConfig config,PhysicalPin? selection,string filter)
    {
        project=config;
        var xiayiXiang=PackageCatalog.ForProject(config);
        if(package?.Id!=xiayiXiang.Id){package=xiayiXiang;_camera.UseDevice(xiayiXiang.Id);ZoomChanged?.Invoke(_camera.Zoom);}
        selected=selection;search=filter.Trim();
        InvalidateVisual();
    }

    public double ZoomFactor => _camera.Zoom;
    public Vector PanOffset => _camera.Pan;
    public void ResetView(){_camera.Reset();ZoomChanged?.Invoke(_camera.Zoom);InvalidateVisual();}
    public void ZoomBy(double factor) => ZoomAt(factor, new Point(Bounds.Width / 2, Bounds.Height / 2));
    private void ZoomAt(double factor, Point anchor)
    {
        _camera.ZoomAt(_camera.Zoom * factor, anchor, Bounds.Size);
        ZoomChanged?.Invoke(_camera.Zoom); InvalidateVisual();
    }

    public override void Render(DrawingContext context)
    {
        base.Render(context);
        var viewport=new Rect(Bounds.Size);
        context.DrawRectangle(CanvasColor,null,viewport);
        for(double y=16;y<Bounds.Height;y+=28)
            for(double x=16;x<Bounds.Width;x+=28)
                context.DrawEllipse(GridDot,null,new Point(x,y),.6,.6);
        hits.Clear();
        if(project is null||package is null||Bounds.Width<1||Bounds.Height<1)return;
        if(!package.HasVerifiedGeometry)
        {
            Text(context,"物理封装资料待核实",Bounds.Width/2,Bounds.Height/2-16,16,Muted,true,Align.Center);
            return;
        }

        int[] sides=package.SideCounts;
        PackageGeometry geometry=package.Geometry;
        unitsPerMm=23/geometry.PitchMm;
        double zhutiKuandu=geometry.WidthMm*unitsPerMm;
        double zhutiGaodu=geometry.HeightMm*unitsPerMm;
        double antennaHeight=geometry.AntennaMm*unitsPerMm;
        int LabelLength(PhysicalPin pin)=>pin.Number.ToString().Length+2+(project.Pins.FirstOrDefault(a=>a.Pin==pin.Gpio) is { } yipeizhiXiang?$"IO{pin.Gpio} {yipeizhiXiang.Function}".Length:pin.Name.Length);
        labelSide=previewOnly?20:Math.Max(186,package.Pins.Where(p=>p.Side is 0 or 2).Select(LabelLength).DefaultIfEmpty(0).Max()*7.2+28);
        labelTop=previewOnly?20:sides[3]>0?Math.Max(150,package.Pins.Where(p=>p.Side==3).Select(LabelLength).DefaultIfEmpty(0).Max()*7.2+27):32;
        labelBottom=previewOnly?20:sides[1]>0?Math.Max(158,package.Pins.Where(p=>p.Side==1).Select(LabelLength).DefaultIfEmpty(0).Max()*7.2+27):34;
        double sideMargin=labelSide,topMargin=labelTop,bottomMargin=labelBottom;
        double totalWidth=zhutiKuandu+sideMargin*2,totalHeight=zhutiGaodu+topMargin+bottomMargin;
        (scale, origin) = _camera.Placement(Bounds.Size, new Size(totalWidth, totalHeight));
        using var transform=context.PushTransform(Matrix.CreateScale(scale,scale)*Matrix.CreateTranslation(origin.X,origin.Y));
        Rect zhuti=new(sideMargin,topMargin,zhutiKuandu,zhutiGaodu);
        hzzt(context,zhuti,antennaHeight);
        foreach(var pin in package.Pins.Where(p=>p.Side<4))
            hzyj(context,zhuti,pin);
        foreach(var pin in package.Pins.Where(p=>p.Side==5))
        {
            var fenpei=project.Pins.FirstOrDefault(a=>a.Pin==pin.Gpio);
            foreach(var land in pin.Lands??[package.GetPadGeometry(pin)])
            {
                var pad=new Rect(zhuti.X+(land.Xmm-land.WidthMm/2)*unitsPerMm,zhuti.Y+(land.Ymm-land.HeightMm/2)*unitsPerMm,land.WidthMm*unitsPerMm,land.HeightMm*unitsPerMm);
                context.DrawRectangle(PinColor(pin,fenpei,false,false),new Pen(selected?.Number==pin.Number?Selected:Graphite,selected?.Number==pin.Number?2:0.7),pad,1,1);
                if(!previewOnly&&pad.Width>14&&pad.Height>12)Text(context,pin.Number.ToString(),pad.Center.X,pad.Center.Y-6,9,Ink,true,Align.Center);
                hits.Add((pad,pin));
            }
        }
        var center=package.Pins.FirstOrDefault(p=>p.Side==4);
        if(center is not null&&!previewOnly)
        {
            var pad=new Rect(zhuti.Center.X-53,zhuti.Bottom-39,106,24);
            context.DrawRectangle(Brush.Parse("#455D69"),new Pen(Brush.Parse("#81909C"),1),pad,3,3);
            Text(context,$"EP {center.Number} · {center.Name}",pad.Center.X,pad.Top+5,11,Brushes.White,true,Align.Center);
            hits.Add((pad,center));
        }
    }

    private void hzzt(DrawingContext ctx,Rect body,double antennaHeight)
    {
        bool module=package!.IsModule;
        ctx.DrawRectangle(Brush.Parse("#D8E0EA"),null,new Rect(body.X+7,body.Y+9,body.Width,body.Height),13,13);
        ctx.DrawRectangle(module?Brush.Parse("#185D56"):Graphite,new Pen(module?Brush.Parse("#0D4942"):Brush.Parse("#152132"),2),body,10,10);
        if(module&&antennaHeight>0)
        {
            var antenna=new Rect(body.X+5,body.Y+5,body.Width-10,Math.Max(12,antennaHeight-5));
            ctx.DrawRectangle(Brush.Parse("#246F64"),new Pen(Brush.Parse("#6DACA0"),1),antenna,3,3);
            using(ctx.PushClip(antenna))
                for(double x=antenna.X-antenna.Height;x<antenna.Right;x+=13)
                    ctx.DrawLine(new Pen(Brush.Parse("#529689"),.8),new Point(x,antenna.Bottom),new Point(x+antenna.Height,antenna.Top));
            Text(ctx,"RF ANTENNA AREA",antenna.Center.X,antenna.Center.Y-7,11,Brush.Parse("#E4F0EA"),true,Align.Center);
            var shield=new Rect(body.X+12,body.Y+antennaHeight,body.Width-24,body.Height-antennaHeight-13);
            ctx.DrawRectangle(Brush.Parse("#4A6570"),new Pen(Brush.Parse("#71959A"),1),shield,6,6);
        }
        else
        {
            var inner=new Rect(body.X+5,body.Y+5,body.Width-10,body.Height-10);
            ctx.DrawRectangle(GraphiteLight,new Pen(Brush.Parse("#647781"),1),inner,5,5);
            if(package.Geometry.ExposedPadMm>0)
            {
                double ep=package.Geometry.ExposedPadMm*unitsPerMm;
                var epOutline=new Rect(body.Center.X-ep/2,body.Center.Y-ep/2,ep,ep);
                ctx.DrawRectangle(null,new Pen(Brush.Parse("#6B7F87"),.7,dashStyle:DashStyle.Dash),epOutline,3,3);
            }
        }
        ctx.DrawEllipse(Brush.Parse("#A9BACB"),null,new Point(body.X+16,body.Y+(module?antennaHeight+17:16)),4,4);
        double middle=body.Center.Y+antennaHeight/2;
        if(module&&package.Pins.Any(pin=>pin.Side==5))middle=body.Top+antennaHeight+Math.Min(60,(body.Height-antennaHeight)*.21);
        string biaoti=package.Name;
        double biaotiDaxiao=Math.Min(biaoti.Length>20?17:25,body.Width/Math.Max(1,biaoti.Length*.65));
        Text(ctx,biaoti,body.Center.X,middle-35,biaotiDaxiao,Brush.Parse("#F1F5FA"),true,Align.Center);
        Text(ctx,module?"RF MODULE":package.PackageType,body.Center.X,middle-1,13,Brush.Parse("#C3D0DD"),false,Align.Center);
        Text(ctx,$"{package.Geometry.WidthMm:0.##} × {package.Geometry.HeightMm:0.##} mm",body.Center.X,middle+21,11,Brush.Parse("#B5C4CC"),false,Align.Center);
    }

    private void hzyj(DrawingContext ctx,Rect body,PhysicalPin pin)
    {
        var yipeizhiXiang=pin.Gpio.HasValue?project!.Pins.FirstOrDefault(p=>p.Pin==pin.Gpio):null;
        var capability=pin.Gpio.HasValue?ChipCatalog.Get(project!.Target).Pins.FirstOrDefault(p=>p.Number==pin.Gpio):null;
        bool reserved=capability?.Reserved==true||(pin.Gpio.HasValue&&ConfigValidator.IsMemoryReserved(project!,pin.Gpio.Value));
        bool conflict=yipeizhiXiang is not null&&(reserved||!pin.IsExposedGpio||capability?.Functions.Contains(yipeizhiXiang.Function)!=true);
        bool pipeiJieguo=search.Length==0||pin.Name.Contains(search,StringComparison.OrdinalIgnoreCase)||$"GPIO{pin.Gpio}".Contains(search,StringComparison.OrdinalIgnoreCase)||
            yipeizhiXiang?.Function.Contains(search,StringComparison.OrdinalIgnoreCase)==true||yipeizhiXiang?.Label.Contains(search,StringComparison.OrdinalIgnoreCase)==true||pin.Number.ToString()==search;
        IBrush yanse=PinColor(pin,yipeizhiXiang,reserved,conflict);
        if(!pipeiJieguo)yanse=Brush.Parse("#DCE4EB");
        IBrush textColor=pipeiJieguo?(yipeizhiXiang is not null?Ink:Muted):Brush.Parse("#B6C2D0");
        bool huodongXiang=selected?.Number==pin.Number,hot=hovered?.Number==pin.Number;
        string mingcheng=pin.Gpio.HasValue&&pin.Name!=$"GPIO{pin.Gpio}"&&pin.Category=="GPIO"&&pin.Side is 0 or 2?$"IO{pin.Gpio} · {pin.Name}":pin.Name.Replace("GPIO","IO");
        if(yipeizhiXiang is not null)mingcheng=$"IO{pin.Gpio}  {yipeizhiXiang.Function}";
        string biaoqian=$"{pin.Number}  {mingcheng}";
        PadGeometry land=package!.GetPadGeometry(pin);
        double x=body.X+land.Xmm*unitsPerMm,y=body.Y+land.Ymm*unitsPerMm;
        double kuandu=land.WidthMm*unitsPerMm,gaodu=land.HeightMm*unitsPerMm;
        Rect pad=new(x-kuandu/2,y-gaodu/2,kuandu,gaodu),hit;
        if(previewOnly){ctx.DrawRectangle(yanse,new Pen(Brush.Parse("#8D9CAA"),.7),pad,1.5,1.5);return;}
        double biaoqianDaxiao=12;
        var pen=new Pen(huodongXiang?Selected:hot?Accent:Brush.Parse("#8D9CAA"),huodongXiang?2.1:0.7);
        switch(pin.Side)
        {
            case 0:
                hit=new Rect(body.Left-labelSide+4,y-10,labelSide-4+Math.Max(5,pad.Right-body.Left),20);
                if(huodongXiang||hot)ctx.DrawRectangle(Brush.Parse("#DDEFF2"),null,hit,3,3);
                ctx.DrawRectangle(yanse,pen,pad,1.5,1.5);Text(ctx,biaoqian,pad.Left-6,y-7,biaoqianDaxiao,textColor,huodongXiang,Align.Right);break;
            case 2:
                hit=new Rect(pad.Left,y-10,body.Right+labelSide-4-pad.Left,20);
                if(huodongXiang||hot)ctx.DrawRectangle(Brush.Parse("#DDEFF2"),null,hit,3,3);
                ctx.DrawRectangle(yanse,pen,pad,1.5,1.5);Text(ctx,biaoqian,pad.Right+6,y-7,biaoqianDaxiao,textColor,huodongXiang,Align.Left);break;
            case 1:
                hit=new Rect(x-10,pad.Top,20,body.Bottom+labelBottom-2-pad.Top);
                if(huodongXiang||hot)ctx.DrawRectangle(Brush.Parse("#DDEFF2"),null,hit,3,3);
                ctx.DrawRectangle(yanse,pen,pad,1.5,1.5);
                var anchor=new Point(x+6,pad.Bottom+6);
                using(ctx.PushTransform(Matrix.CreateRotation(Math.PI/2,anchor)))Text(ctx,biaoqian,anchor.X,anchor.Y,biaoqianDaxiao,textColor,huodongXiang,Align.Left);
                break;
            default:
                hit=new Rect(x-10,body.Top-labelTop+2,20,pad.Bottom-body.Top+labelTop-2);
                if(huodongXiang||hot)ctx.DrawRectangle(Brush.Parse("#DDEFF2"),null,hit,3,3);
                ctx.DrawRectangle(yanse,pen,pad,1.5,1.5);
                var top=new Point(x-6,pad.Top-6);
                using(ctx.PushTransform(Matrix.CreateRotation(-Math.PI/2,top)))Text(ctx,biaoqian,top.X,top.Y,biaoqianDaxiao,textColor,huodongXiang,Align.Left);
                break;
        }
        hits.Add((hit,pin));hits.Add((pad,pin));
    }

    private IBrush PinColor(PhysicalPin pin,PinAssignment? assignment,bool reserved,bool conflict)
    {
        if(conflict)return Brush.Parse("#F16C79");
        if(reserved)return Brush.Parse("#B79A70");
        if(pin.Category=="Power")return Brush.Parse("#E9C574");
        if(pin.Category=="RF")return Brush.Parse("#CB8FCA");
        if(pin.Category is "Enable" or "Dedicated" or "Unknown")return Brush.Parse("#8D9AB0");
        if(pin.Category=="NC")return Brush.Parse("#D2D7DD");
        if(assignment is null)return Available;
        return Brush.Parse(PinRouting.Describe(project!,assignment.Pin,assignment.Function).Kind switch
        {PinRouteKind.Fixed=>"#9D80D9",PinRouteKind.Gpio=>"#55B8A2",PinRouteKind.Native=>"#467CD8",PinRouteKind.Matrix=>"#A35DB9",PinRouteKind.Invalid=>"#F16C79",_=>"#7798EC"});
    }

    private enum Align{Left,Center,Right}
    private static void Text(DrawingContext ctx,string text,double x,double y,double size,IBrush brush,bool bold,Align alignment)
    {
        var formatted=new FormattedText(text,CultureInfo.InvariantCulture,FlowDirection.LeftToRight,
            new Typeface(new FontFamily("Cascadia Mono, Consolas, Segoe UI"),weight:bold?FontWeight.SemiBold:FontWeight.Normal),size,brush);
        double kuandu=formatted.Width;
        if(alignment==Align.Right)x-=kuandu;else if(alignment==Align.Center)x-=kuandu/2;
        ctx.DrawText(formatted,new Point(x,y));
    }

    private PhysicalPin? Hit(Point point)
    {
        var local=new Point((point.X-origin.X)/scale,(point.Y-origin.Y)/scale);
        return hits.LastOrDefault(hit=>hit.Bounds.Contains(local)).Pin;
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        if (previewOnly) return;
        var mouse = e.GetCurrentPoint(this).Properties;
        var anniu = mouse.PointerUpdateKind switch
        {
            PointerUpdateKind.LeftButtonPressed => MouseButton.Left,
            PointerUpdateKind.RightButtonPressed => MouseButton.Right,
            _ when e.Pointer.Type != PointerType.Mouse => MouseButton.Left,
            _ => MouseButton.None
        };
        var dian = e.GetPosition(this);
        if (!_gesture.Begin(dian, anniu)) return;
        _pressedPin = Hit(dian); _pointer = e.Pointer;
        Focus(); e.Pointer.Capture(this); e.Handled = true;
    }
    private void ydfz(Point point)
    {
        var delta = _gesture.Move(point);
        if (!_gesture.Dragging) return;
        _camera.PanBy(delta); Cursor = _hand; InvalidateVisual();
    }
    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        var dian=e.GetPosition(this);
        if(e.Pointer == _pointer) { ydfz(dian); e.Handled=true; return; }
        var yinjiao=Hit(dian);
        if(yinjiao?.Number==hovered?.Number)return;
        hovered=yinjiao;Cursor=yinjiao is null?_arrow:_hand;
        ToolTip.SetTip(this,yinjiao is null?null:$"Pad {yinjiao.Number} · {yinjiao.Name}"+(yinjiao.Gpio.HasValue?$" · GPIO{yinjiao.Gpio}":" · "+yinjiao.Category));
        InvalidateVisual();
    }
    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        if (e.Pointer != _pointer) return;
        e.Handled = true;
        if (e.Pointer.Type == PointerType.Mouse && e.InitialPressMouseButton != _gesture.Button) return;
        var dian = e.GetPosition(this);
        ydfz(dian);
        var yinjiao = _gesture.Dragging ? null : _pressedPin;
        var anniu = _gesture.Button;
        ClearPressed();
        if (e.Pointer.Captured == this) e.Pointer.Capture(null);
        if (yinjiao is null || Hit(dian)?.Number != yinjiao.Number) return;
        selected=yinjiao; PinSelected?.Invoke(yinjiao); InvalidateVisual();
        if (anniu == MouseButton.Right) PinMenuRequested?.Invoke(yinjiao);
    }
    private void ClearPressed()
    {
        _pointer=null; _pressedPin=null; _gesture.Clear(); Cursor=_arrow;
    }
    protected override void OnPointerCaptureLost(PointerCaptureLostEventArgs e)
    {
        base.OnPointerCaptureLost(e);
        if (e.Pointer == _pointer && e.Pointer.Captured != this) ClearPressed();
    }
    protected override void OnPointerExited(PointerEventArgs e){base.OnPointerExited(e);hovered=null;InvalidateVisual();}
    protected override void OnPointerWheelChanged(PointerWheelEventArgs e)
    {
        base.OnPointerWheelChanged(e);
        if (previewOnly || e.Delta.Y == 0) return;
        ZoomAt(Stm32PackageCamera.WheelFactor(e.Delta.Y), e.GetPosition(this));
        e.Handled=true;
    }
    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if(e.Key==Key.Escape){ResetView();e.Handled=true;return;}
        if(package is null||e.Key is not(Key.Left or Key.Right or Key.Up or Key.Down))return;
        int buzhou=e.Key is Key.Right or Key.Down?1:-1;
        int suoyin=package.Pins.ToList().FindIndex(p=>p.Number==selected?.Number);
        selected=package.Pins[(suoyin+buzhou+package.Pins.Count)%package.Pins.Count];PinSelected?.Invoke(selected);InvalidateVisual();e.Handled=true;
    }
}
