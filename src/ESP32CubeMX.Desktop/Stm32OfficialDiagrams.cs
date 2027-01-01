using System.Globalization;
using System.Text.RegularExpressions;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using Avalonia.Media;
using ESP32CubeMX.Core;

namespace ESP32CubeMX.Desktop;

/// <summary>
/// Physical top-view package drawing built only from the official descriptor pin positions.
/// No pin mapping is guessed: every pad/ball label comes from <see cref="Stm32OfficialPin.Position"/>.
/// </summary>
internal sealed class Stm32OfficialPackageView : UserControl
{
    private const double PadSize = 14;
    private const double PadGap = 6;
    private const double BodyMargin = 26;
    private const double LabelWidth = 168;
    private const double LabelHeight = 18;

    private static readonly Regex NumberedPackageRegex = new(
        "(QFP|QFN|UFQFPN|VFQFPN|UQFN)",
        RegexOptions.Compiled | RegexOptions.CultureInvariant | RegexOptions.IgnoreCase);

    private static readonly Regex TwoSidePackageRegex = new(
        "(SO|SSOP|TSSOP|MSOP|DFN)",
        RegexOptions.Compiled | RegexOptions.CultureInvariant | RegexOptions.IgnoreCase);

    private static readonly Regex BallRegex = new(
        "^([A-Za-z]+)([0-9]+)$",
        RegexOptions.Compiled | RegexOptions.CultureInvariant);

    private static readonly Regex NumberRegex = new(
        "^[0-9]+$",
        RegexOptions.Compiled | RegexOptions.CultureInvariant);

    private readonly Stm32OfficialDevice _device;
    private IReadOnlyDictionary<string, string> _fenpeiJi;
    private readonly Action<Stm32OfficialPin> _select;
    private Stm32OfficialPin? _xuanzhongYinjiao;
    private readonly Stm32PackageCamera _camera;
    private readonly Action<Stm32OfficialPin, Control>? _shangxiawen;
    private readonly Canvas _viewport;
    private readonly MatrixTransform _transform = new();
    private readonly PackagePointerGesture _gesture = new();
    private readonly Cursor _hand = new(StandardCursorType.Hand);
    private Size _wuliDaxiao;
    private IPointer? _pointer;
    private Control? _pressedAnchor;
    private readonly Canvas _huabu;
    private readonly TextBlock _suofangBiaoqian;

    public Stm32OfficialPackageView(
        Stm32OfficialDevice device,
        IReadOnlyDictionary<string, string> assignments,
        string? selected,
        Action<Stm32OfficialPin> select,
        Stm32PackageCamera? camera = null,
        Action<Stm32OfficialPin, Control>? context = null,
        string? selectedPosition = null)
    {
        _device = device ?? throw new ArgumentNullException(nameof(device));
        _fenpeiJi = assignments ?? new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        _select = select ?? throw new ArgumentNullException(nameof(select));
        sywlwz();
        szxz(selected, selectedPosition);

        _camera = camera ?? new Stm32PackageCamera();
        _camera.UseDevice(device.Entry.Id);
        _shangxiawen = context;
        _viewport = new Canvas { Background = Ui.Subtle, ClipToBounds = true, MinHeight = 220 };
        Avalonia.Automation.AutomationProperties.SetAutomationId(_viewport, "stm32-pin-viewport");
        _huabu = new Canvas
        {
            Background = Brushes.Transparent,
            RenderTransformOrigin = new RelativePoint(0, 0, RelativeUnit.Absolute),
            RenderTransform = _transform
        };
        _viewport.Children.Add(_huabu);

        _suofangBiaoqian = new TextBlock
        {
            VerticalAlignment = VerticalAlignment.Center,
            Foreground = Ui.Muted,
            FontSize = 12,
            Margin = new Thickness(8, 0, 0, 0)
        };

        var gongjulan = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 6,
            Margin = new Thickness(0, 0, 0, 6)
        };
        gongjulan.Children.Add(cjsfan("缩小", "缩小封装视图", () => ZoomAt(_camera.Zoom / 1.2, Center)));
        gongjulan.Children.Add(cjsfan("放大", "放大封装视图", () => ZoomAt(_camera.Zoom * 1.2, Center)));
        gongjulan.Children.Add(cjsfan("适应", "缩放并居中显示整个芯片", () => { _camera.Reset(); fzht(); }));
        gongjulan.Children.Add(_suofangBiaoqian);
        gongjulan.Children.Add(new TextBlock { Text = "左/右键拖动 · 滚轮缩放", FontSize = 11, Foreground = Ui.Muted, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(6, 0, 0, 0) });

        var gen = new DockPanel { Margin = new Thickness(0) };
        DockPanel.SetDock(gongjulan, Dock.Top);
        gen.Children.Add(gongjulan);
        gen.Children.Add(_viewport);
        Content = gen;
        zbsr();
        Rebuild();
    }

    private Button cjsfan(string text, string accessibleName, Action action)
    {
        var anniu = new Button
        {
            Content = text,
            Padding = new Thickness(10, 4),
            FontSize = 12,
            Background = Ui.Panel,
            Foreground = Ui.Ink,
            BorderBrush = Ui.Edge,
            BorderThickness = new Thickness(1)
        };
        anniu.Click += (_, _) => action();
        Avalonia.Automation.AutomationProperties.SetName(anniu, accessibleName);
        return anniu;
    }

    public double ZoomFactor => _camera.Zoom;
    public Vector PanOffset => _camera.Pan;
    public void UpdatePins(IReadOnlyDictionary<string, string> assignments, string? selected, string? selectedPosition = null)
    {
        _fenpeiJi = assignments;
        szxz(selected, selectedPosition);
        Rebuild();
    }

    private Point Center => new(_viewport.Bounds.Width / 2, _viewport.Bounds.Height / 2);
    private void ZoomAt(double zoom, Point anchor)
    {
        _camera.ZoomAt(zoom, anchor, _viewport.Bounds.Size);
        fzht();
    }

    private void fzht()
    {
        _suofangBiaoqian.Text = $"{Math.Round(_camera.Zoom * 100)}%";
        if (_viewport.Bounds.Width <= 0 || _viewport.Bounds.Height <= 0 || _wuliDaxiao.Width <= 0) return;
        var (suofang, origin) = _camera.Placement(_viewport.Bounds.Size, _wuliDaxiao);
        _transform.Matrix = new Matrix(suofang, 0, 0, suofang, origin.X, origin.Y);
    }

    private void zbsr()
    {
        _viewport.AddHandler(PointerPressedEvent, ViewportPressed, RoutingStrategies.Tunnel, handledEventsToo: true);
        _viewport.AddHandler(PointerMovedEvent, ViewportMoved, RoutingStrategies.Tunnel, handledEventsToo: true);
        _viewport.AddHandler(PointerReleasedEvent, ViewportReleased, RoutingStrategies.Tunnel, handledEventsToo: true);
        _viewport.AddHandler(PointerWheelChangedEvent, ViewportWheel, RoutingStrategies.Tunnel, handledEventsToo: true);
        _viewport.PointerCaptureLost += (_, e) =>
        {
            if (e.Pointer == _pointer && e.Pointer.Captured != _viewport) wczz();
        };
        _viewport.SizeChanged += (_, _) => fzht();
    }

    private void ViewportPressed(object? sender, PointerPressedEventArgs e)
    {
        if (e.Pointer.Type != PointerType.Mouse) return; // preserve native touch/pen button activation
        var properties = e.GetCurrentPoint(_viewport).Properties;
        var mouseButton = properties.PointerUpdateKind switch
        {
            PointerUpdateKind.LeftButtonPressed => MouseButton.Left,
            PointerUpdateKind.RightButtonPressed => MouseButton.Right,
            _ => MouseButton.None
        };
        if (mouseButton == MouseButton.None) return;
        if (_pointer != null) { e.Handled = true; return; }
        if (!_gesture.Begin(e.GetPosition(_viewport), mouseButton)) return;
        _pressedAnchor = null;
        for (Visual? visual = e.Source as Visual; visual != null && visual != _viewport; visual = visual.GetVisualParent())
        {
            if (visual is Control { Tag: Stm32OfficialPin } anchor) { _pressedAnchor = anchor; break; }
        }
        _pointer = e.Pointer;
        _pointer.Capture(_viewport);
        e.Handled = true;
    }

    private void ydstxj(Point here)
    {
        var delta = _gesture.Move(here);
        if (!_gesture.Dragging) return;
        _camera.PanBy(delta);
        _viewport.Cursor = _hand;
        fzht();
    }

    private void ViewportMoved(object? sender, PointerEventArgs e)
    {
        if (e.Pointer != _pointer) return;
        ydstxj(e.GetPosition(_viewport));
        e.Handled = true;
    }

    private void ViewportReleased(object? sender, PointerReleasedEventArgs e)
    {
        if (e.Pointer != _pointer) return;
        e.Handled = true;
        if (e.InitialPressMouseButton != _gesture.Button) return;
        ydstxj(e.GetPosition(_viewport)); // handle release without a final move event
        var anniu = _gesture.Button;
        var hit = _gesture.Dragging ? null : _pressedAnchor;
        if (hit != null && (hit.GetVisualRoot() == null || !new Rect(hit.Bounds.Size).Contains(e.GetPosition(hit)))) hit = null;
        wczz();
        if (e.Pointer.Captured == _viewport) e.Pointer.Capture(null);
        if (hit is not { Tag: Stm32OfficialPin yinjiao }) return;
        if (anniu == MouseButton.Left) { if (hit is Button b) b.Focus(); _select(yinjiao); }
        else if (anniu == MouseButton.Right) _shangxiawen?.Invoke(yinjiao, hit);
    }

    private void ViewportWheel(object? sender, PointerWheelEventArgs e)
    {
        if (e.Delta.Y == 0) return;
        ZoomAt(_camera.Zoom * Stm32PackageCamera.WheelFactor(e.Delta.Y), e.GetPosition(_viewport));
        e.Handled = true;
    }

    private void wczz()
    {
        _pointer = null;
        _pressedAnchor = null;
        _gesture.Clear();
        _viewport.Cursor = null;
    }

    // A position identifies a pad; an I/O name does not. Some packages multiplex several
    // official I/O identities onto one numbered lead or ball, while VDD/VSS occur at many pads.
    private readonly List<List<Stm32OfficialPin>> _wuliFenzujihe = [];
    private readonly Dictionary<string, List<Stm32OfficialPin>> _byPosition = new(StringComparer.Ordinal);
    private readonly HashSet<string> _repeatedNames = new(StringComparer.OrdinalIgnoreCase);

    private static string? PositionKey(string? position)
    {
        string wenben = (position ?? "").Trim().ToUpperInvariant();
        if (wenben is "" or "?" or "-" or "N/A") return null; // unknown positions are independent records
        if (int.TryParse(wenben, NumberStyles.None, CultureInfo.InvariantCulture, out int n))
            return n.ToString(CultureInfo.InvariantCulture);
        var ball = BallRegex.Match(wenben);
        return ball.Success && int.TryParse(ball.Groups[2].Value, NumberStyles.None, CultureInfo.InvariantCulture, out n)
            ? ball.Groups[1].Value + n.ToString(CultureInfo.InvariantCulture)
            : wenben;
    }

    internal static bool SamePhysicalPosition(string? left, string? right) =>
        PositionKey(left) is string jian && string.Equals(jian, PositionKey(right), StringComparison.Ordinal);

    private void sywlwz()
    {
        foreach (var yinjiao in _device.Pins.Where(p => !p.IsVirtual))
        {
            var jian = PositionKey(yinjiao.Position);
            if (jian is not null && _byPosition.TryGetValue(jian, out var group))
            {
                group.Add(yinjiao);
                continue;
            }
            var singleton = new List<Stm32OfficialPin> { yinjiao };
            _wuliFenzujihe.Add(singleton);
            if (jian is not null) _byPosition.Add(jian, singleton);
        }
        var yijianXiang = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var group in _wuliFenzujihe)
            foreach (var mingcheng in group.Select(p => p.Name).Distinct(StringComparer.OrdinalIgnoreCase))
                if (!yijianXiang.Add(mingcheng)) _repeatedNames.Add(mingcheng);
    }

    private void szxz(string? name, string? position)
    {
        var sameName = _device.Pins.Where(p => string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase));
        _xuanzhongYinjiao = sameName.FirstOrDefault(p => SamePhysicalPosition(p.Position, position)) ?? sameName.FirstOrDefault();
    }

    private Stm32OfficialPin Representative(List<Stm32OfficialPin> aliases) =>
        aliases.FirstOrDefault(p => ReferenceEquals(_xuanzhongYinjiao, p))
        ?? aliases.FirstOrDefault(p => _fenpeiJi.TryGetValue(p.Name, out var zhi) && !string.IsNullOrWhiteSpace(zhi))
        ?? aliases[0];

    private string PinTip(Stm32OfficialPin pin, string? assignment)
    {
        string tip = $"{pin.Name} ({pin.Position}) {pin.Type}" + (!string.IsNullOrWhiteSpace(assignment) ? $" → {assignment}" : "");
        if (PositionKey(pin.Position) is string k && _byPosition.TryGetValue(k, out var fenzu) && fenzu.Count > 1)
            tip += "\n同一物理焊盘的官方名称：" + string.Join(" / ", fenzu.Select(p => p.Name).Distinct(StringComparer.OrdinalIgnoreCase));
        return tip;
    }

    private void djyj(Control control, Stm32OfficialPin pin)
    {
        control.Tag = pin;
        Avalonia.Automation.AutomationProperties.SetAutomationId(control, "stm32-pin-" + pin.Name
            + (_repeatedNames.Contains(pin.Name) ? "-" + (PositionKey(pin.Position) ?? pin.Position) : ""));
    }

    private void Rebuild()
    {
        _huabu.Children.Clear();

        var wuliXiang = _wuliFenzujihe.Select(Representative).ToList();
        var virtualPins = _device.Pins.Where(p => p.IsVirtual).ToList();

        var fengzhuangMingcheng = _device.Entry.Package ?? "";
        var numbered = wuliXiang.Where(p => NumberRegex.IsMatch(p.Position.Trim())).ToList();
        var balls = wuliXiang.Where(p => BallRegex.IsMatch(p.Position.Trim())).ToList();

        bool isNumberedPackage = NumberedPackageRegex.IsMatch(fengzhuangMingcheng) && numbered.Count > 0;
        bool isTwoSide = TwoSidePackageRegex.IsMatch(fengzhuangMingcheng) && numbered.Count > 0;
        bool isBallPackage = (fengzhuangMingcheng.Contains("BGA", StringComparison.OrdinalIgnoreCase)
            || fengzhuangMingcheng.Contains("WLCSP", StringComparison.OrdinalIgnoreCase)
            || fengzhuangMingcheng.Contains("CSP", StringComparison.OrdinalIgnoreCase))
            && balls.Count > 0;

        if (isBallPackage)
        {
            gjqs(balls);
        }
        else if (isTwoSide)
        {
            gjlbfz(numbered);
        }
        else if (isNumberedPackage)
        {
            gjsbfz(numbered);
        }
        else
        {
            gjhplb(wuliXiang);
        }

        _wuliDaxiao = new Size(_huabu.Width, _huabu.Height);
        // Preserve physical EP/other named pads with no perimeter ordinal or ball coordinate.
        var supplemental = isBallPackage ? wuliXiang.Except(balls).ToList()
            : isTwoSide || isNumberedPackage ? wuliXiang.Except(numbered).ToList() : [];
        if (supplemental.Count > 0) zjyjlb(supplemental, "其他官方焊盘");
        if (virtualPins.Count > 0) zjyjlb(virtualPins, "虚拟引脚");
        fzht();
    }

    private static List<Stm32OfficialPin> pxbhyj(List<Stm32OfficialPin> pins) => pins
        .OrderBy(p => int.TryParse(p.Position.Trim(), out var n) ? n : int.MaxValue)
        .ToList();

    // The two- and four-edge drawings share the same body, pin-1 mark and caption.
    // Only pad geometry and the corner radius are package-dependent.
    private void hzbhfzbt(double bodyX, double bodyY, double bodyWidth, double bodyHeight,
        int count, double cornerRadius)
    {
        var zhuti = new Border
        {
            Width = bodyWidth,
            Height = bodyHeight,
            Background = Ui.Ink,
            BorderBrush = Ui.Muted,
            BorderThickness = new Thickness(1.5),
            CornerRadius = new CornerRadius(cornerRadius)
        };
        Canvas.SetLeft(zhuti, bodyX);
        Canvas.SetTop(zhuti, bodyY);
        _huabu.Children.Add(zhuti);

        var pin1 = new Border
        {
            Width = 8,
            Height = 8,
            Background = Ui.BrandYellow,
            CornerRadius = new CornerRadius(4)
        };
        Canvas.SetLeft(pin1, bodyX + 8);
        Canvas.SetTop(pin1, bodyY + 8);
        _huabu.Children.Add(pin1);

        var biaoti = new TextBlock
        {
            Text = $"{_device.Entry.Package} · {count} 引脚",
            Foreground = Brushes.White,
            FontSize = 12,
            FontWeight = FontWeight.SemiBold,
            TextAlignment = TextAlignment.Center,
            Width = bodyWidth - 16
        };
        Canvas.SetLeft(biaoti, bodyX + 8);
        Canvas.SetTop(biaoti, bodyY + bodyHeight / 2 - 10);
        _huabu.Children.Add(biaoti);
    }

    private void gjsbfz(List<Stm32OfficialPin> pins)
    {
        var ordered = pxbhyj(pins);

        int shuliang = ordered.Count;
        int perSide = (int)Math.Ceiling(shuliang / 4.0);
        double bodySide = perSide * (PadSize + PadGap) + PadGap;
        double labelBand = LabelWidth + PadSize + 12;
        double totalWidth = bodySide + 2 * (BodyMargin + LabelWidth);
        double totalHeight = bodySide + 2 * labelBand;

        double bodyX = BodyMargin + LabelWidth;
        double bodyY = labelBand;

        hzbhfzbt(bodyX, bodyY, bodySide, bodySide, shuliang, 6);

        for (int xunhuanSuoyin = 0; xunhuanSuoyin < shuliang; xunhuanSuoyin++)
        {
            var yinjiao = ordered[xunhuanSuoyin];
            int side = xunhuanSuoyin / perSide;
            int suoyin = xunhuanSuoyin % perSide;
            double pianyi = PadGap + suoyin * (PadSize + PadGap);

            double padX, padY;
            double labelX, labelY;
            double labelRotation = 0;
            switch (side)
            {
                case 0: // left, top to bottom
                    padX = bodyX - PadSize - 2;
                    padY = bodyY + pianyi;
                    labelX = padX - LabelWidth - 4;
                    labelY = padY + (PadSize - LabelHeight) / 2;
                    break;
                case 1: // bottom, left to right
                    padX = bodyX + pianyi;
                    padY = bodyY + bodySide + 2;
                    labelX = padX + PadSize / 2 - LabelWidth / 2;
                    labelY = padY + PadSize + 6 + LabelWidth / 2 - LabelHeight / 2;
                    labelRotation = -90;
                    break;
                case 2: // right, bottom to top
                    padX = bodyX + bodySide + 2;
                    padY = bodyY + bodySide - pianyi - PadSize;
                    labelX = padX + PadSize + 4;
                    labelY = padY + (PadSize - LabelHeight) / 2;
                    break;
                default: // top, right to left
                    padX = bodyX + bodySide - pianyi - PadSize;
                    padY = bodyY - PadSize - 2;
                    labelX = padX + PadSize / 2 - LabelWidth / 2;
                    labelY = padY - 6 - LabelWidth / 2 - LabelHeight / 2;
                    labelRotation = 90;
                    break;
            }

            tjyj(yinjiao, padX, padY, labelX, labelY, LabelWidth, labelRotation);
        }

        _huabu.Width = totalWidth;
        _huabu.Height = totalHeight;
    }

    private void gjlbfz(List<Stm32OfficialPin> pins)
    {
        var ordered = pxbhyj(pins);

        int shuliang = ordered.Count;
        // Only apply the conventional two-edge geometry to complete 1..N lead sets.
        // A gap, odd count or numbered exposed pad is not evidence of its physical location.
        if (shuliang == 0 || shuliang % 2 != 0 || ordered.Where((pin, i) =>
                !int.TryParse(pin.Position.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out var n) || n != i + 1).Any())
        {
            gjhplb(ordered);
            return;
        }

        int perSide = shuliang / 2;
        double zhutiKuandu = 136;
        double zhutiGaodu = perSide * (PadSize + PadGap) + PadGap;
        double totalWidth = zhutiKuandu + 2 * (BodyMargin + LabelWidth);
        double totalHeight = zhutiGaodu + 2 * BodyMargin;

        double bodyX = BodyMargin + LabelWidth;
        double bodyY = BodyMargin;

        hzbhfzbt(bodyX, bodyY, zhutiKuandu, zhutiGaodu, shuliang, 4);

        for (int xunhuanSuoyin = 0; xunhuanSuoyin < shuliang; xunhuanSuoyin++)
        {
            var yinjiao = ordered[xunhuanSuoyin];
            // Top view (ST DS12992, figures 3 and 5): pin 1 at upper left;
            // left edge counts down, right edge counts up. Opposite leads sum to N + 1.
            bool youce = xunhuanSuoyin >= perSide;
            int hang = youce ? shuliang - 1 - xunhuanSuoyin : xunhuanSuoyin;
            double padX = youce ? bodyX + zhutiKuandu + 2 : bodyX - PadSize - 2;
            double padY = bodyY + PadGap + hang * (PadSize + PadGap);
            double labelX = youce ? padX + PadSize + 4 : padX - LabelWidth - 4;
            double labelY = padY + (PadSize - LabelHeight) / 2;
            tjyj(yinjiao, padX, padY, labelX, labelY, LabelWidth);
        }

        _huabu.Width = totalWidth;
        _huabu.Height = totalHeight;
    }

    private void gjqs(List<Stm32OfficialPin> pins)
    {
        var jiexiJieguo = new List<(Stm32OfficialPin Pin, string Row, int Column)>();
        foreach (var pin in pins)
        {
            var match = BallRegex.Match(pin.Position.Trim());
            if (!match.Success) continue;
            if (!int.TryParse(match.Groups[2].Value, out var column)) continue;
            jiexiJieguo.Add((pin, match.Groups[1].Value.ToUpperInvariant(), column));
        }

        if (jiexiJieguo.Count == 0)
        {
            gjhplb(pins);
            return;
        }

        var hangJi = jiexiJieguo.Select(p => p.Row).Distinct().OrderBy(r => r.Length).ThenBy(r => r, StringComparer.Ordinal).ToList();
        var columns = jiexiJieguo.Select(p => p.Column).Distinct().OrderBy(c => c).ToList();
        var hangSuoyin = hangJi.Select((row, i) => (row, i)).ToDictionary(x => x.row, x => x.i, StringComparer.Ordinal);
        var lieSuoyin = columns.Select((column, i) => (column, i)).ToDictionary(x => x.column, x => x.i);

        static string ShortName(string name)
        {
            int cut = name.IndexOfAny(['-', '(', ' ']);
            if (cut > 0) name = name[..cut];
            if (name.Length > 7)
            {
                int underscore = name.IndexOf('_');
                if (underscore > 0) name = name[..underscore];
            }
            return name;
        }

        int zuidaMingcheng = jiexiJieguo.Max(p => ShortName(p.Pin.Name).Length);
        const double danyuangeKuandu = 42;
        const double danyuangeGaodu = 42;
        const double cellGap = 6;
        double strideX = danyuangeKuandu + cellGap;
        double strideY = danyuangeGaodu + cellGap;
        const double leftHeader = 30;
        const double topHeader = 20;
        const double margin = 12;
        double gridX = leftHeader + margin;
        double gridY = topHeader + margin;
        double wanggeKuandu = columns.Count * strideX - cellGap;
        double wanggeGaodu = hangJi.Count * strideY - cellGap;

        var zhuti = new Border
        {
            Width = wanggeKuandu + 16,
            Height = wanggeGaodu + 16,
            Background = Ui.Ink,
            BorderBrush = Ui.Muted,
            BorderThickness = new Thickness(1.5),
            CornerRadius = new CornerRadius(6)
        };
        Canvas.SetLeft(zhuti, gridX - 8);
        Canvas.SetTop(zhuti, gridY - 8);
        _huabu.Children.Add(zhuti);

        // BGA/WLCSP ball labels are displayed inside their own cells.  The
        // previous implementation put a 168px label under every 20px ball,
        // causing labels to overlap over the whole package.
        for (int c = 0; c < columns.Count; c++)
        {
            var label = new TextBlock { Text = columns[c].ToString(), FontSize = 10, Foreground = Ui.Muted, Width = danyuangeKuandu, TextAlignment = TextAlignment.Center };
            Canvas.SetLeft(label, gridX + c * strideX);
            Canvas.SetTop(label, 2);
            _huabu.Children.Add(label);
        }
        for (int r = 0; r < hangJi.Count; r++)
        {
            var label = new TextBlock { Text = hangJi[r], FontSize = 10, Foreground = Ui.Muted, Width = leftHeader - 4, TextAlignment = TextAlignment.Right };
            Canvas.SetLeft(label, 0);
            Canvas.SetTop(label, gridY + r * strideY + 6);
            _huabu.Children.Add(label);
        }

        foreach (var (pin, hang, column) in jiexiJieguo)
        {
            int r = hangSuoyin[hang];
            int c = lieSuoyin[column];
            bool yiXuanxiang = ReferenceEquals(_xuanzhongYinjiao, pin);
            bool yifenpeiXiang = _fenpeiJi.TryGetValue(pin.Name, out var fenpei) && !string.IsNullOrWhiteSpace(fenpei);
            bool power = IsPowerOrGround(pin);
            IBrush fill = yiXuanxiang ? Ui.Accent : power ? Brush.Parse("#9AA7B2") : yifenpeiXiang ? Brush.Parse("#2E9E8F") : Brush.Parse("#DCE4EA");
            IBrush ink = yiXuanxiang || yifenpeiXiang ? Brushes.White : Ui.Ink;
            var anniu = new Button
            {
                Width = danyuangeKuandu, Height = danyuangeGaodu, Padding = new Thickness(0), CornerRadius = new CornerRadius(21),
                Background = fill, BorderBrush = yiXuanxiang ? Ui.BrandYellow : Ui.Muted,
                BorderThickness = new Thickness(yiXuanxiang ? 2 : 1),
                HorizontalContentAlignment = HorizontalAlignment.Center, VerticalContentAlignment = VerticalAlignment.Center,
                Content = new TextBlock { Text = ShortName(pin.Name), FontSize = zuidaMingcheng > 5 ? 7.8 : zuidaMingcheng > 4 ? 9 : 10.2, Foreground = ink, TextTrimming = TextTrimming.CharacterEllipsis }
            };
            string accessible = $"引脚 {pin.Name}，位置 {pin.Position}" + (yifenpeiXiang ? $"，已分配 {fenpei}" : "");
            Avalonia.Automation.AutomationProperties.SetName(anniu, accessible);
            ToolTip.SetTip(anniu, PinTip(pin, fenpei));
            djyj(anniu, pin);
            anniu.Click += (_, _) => _select(pin);
            Canvas.SetLeft(anniu, gridX + c * strideX);
            Canvas.SetTop(anniu, gridY + r * strideY);
            _huabu.Children.Add(anniu);
        }

        _huabu.Width = (gridX + wanggeKuandu + margin + 8);
        _huabu.Height = (gridY + wanggeGaodu + margin + 8);
    }
    private void gjhplb(List<Stm32OfficialPin> pins)
    {
        var mianban = new StackPanel { Spacing = 4, Margin = new Thickness(8) };
        mianban.Children.Add(new TextBlock
        {
            Text = "未识别的封装类型：以下为官方描述符中的真实焊盘/引脚列表",
            Foreground = Ui.Muted,
            FontSize = 12,
            Margin = new Thickness(0, 0, 0, 6)
        });

        foreach (var yinjiao in pins)
        {
            mianban.Children.Add(cjyjan(yinjiao, $"{yinjiao.Name} · {yinjiao.Position} · {yinjiao.Type}"));
        }

        _huabu.Children.Add(mianban);
        _huabu.Width = 520;
        _huabu.Height = Math.Max(200, mianban.Children.Count * 30);
    }

    private void zjyjlb(List<Stm32OfficialPin> pins, string title)
    {
        var mianban = new StackPanel { Spacing = 4, Margin = new Thickness(8) };
        mianban.Children.Add(new TextBlock
        {
            Text = title,
            Foreground = Ui.Muted,
            FontSize = 12,
            FontWeight = FontWeight.SemiBold,
            Margin = new Thickness(0, 0, 0, 4)
        });

        foreach (var yinjiao in pins)
        {
            mianban.Children.Add(cjyjan(yinjiao, $"{yinjiao.Name} · {yinjiao.Position}"));
        }

        Canvas.SetLeft(mianban, 8);
        Canvas.SetTop(mianban, _huabu.Height + 12);
        _huabu.Children.Add(mianban);
        _huabu.Height += Math.Max(60, mianban.Children.Count * 30);
    }

    private void tjyj(Stm32OfficialPin pin, double padX, double padY, double labelX, double labelY, double labelWidth, double labelRotation = 0)
    {
        bool shifouXuanzhong = ReferenceEquals(_xuanzhongYinjiao, pin);
        bool yifenpeiXiang = _fenpeiJi.TryGetValue(pin.Name, out var fenpei) && !string.IsNullOrWhiteSpace(fenpei);
        bool power = IsPowerOrGround(pin);

        IBrush fill = shifouXuanzhong
            ? Ui.Accent
            : power
                ? Brush.Parse("#9AA7B2")
                : yifenpeiXiang
                    ? Brush.Parse("#2E9E8F")
                    : Brush.Parse("#DCE4EA");

        IBrush border = shifouXuanzhong ? Ui.BrandYellow : Ui.Muted;

        var hanpan = new Button
        {
            Width = PadSize,
            Height = PadSize,
            Padding = new Thickness(0),
            Background = fill,
            BorderBrush = border,
            BorderThickness = new Thickness(shifouXuanzhong ? 2 : 1),
            CornerRadius = new CornerRadius(3),
            Content = null
        };
        string accessible = $"引脚 {pin.Name}，位置 {pin.Position}" + (yifenpeiXiang ? $"，已分配 {fenpei}" : "");
        Avalonia.Automation.AutomationProperties.SetName(hanpan, accessible);
        ToolTip.SetTip(hanpan, PinTip(pin, fenpei));
        djyj(hanpan, pin);
        hanpan.Click += (_, _) => _select(pin);

        Canvas.SetLeft(hanpan, padX);
        Canvas.SetTop(hanpan, padY);
        _huabu.Children.Add(hanpan);

        string biaoqianWenzi = yifenpeiXiang ? $"{pin.Name} · {fenpei}" : pin.Name;
        var biaoqian = new TextBlock
        {
            Text = biaoqianWenzi,
            Width = labelWidth,
            Height = LabelHeight,
            FontSize = 10,
            Foreground = shifouXuanzhong ? Ui.Accent : Ui.Ink,
            FontWeight = shifouXuanzhong ? FontWeight.SemiBold : FontWeight.Normal,
            TextTrimming = TextTrimming.CharacterEllipsis,
            VerticalAlignment = VerticalAlignment.Center
        };
        biaoqian.Tag = pin; // label and pad point at the same pin; only the pad owns its automation ID
        if (labelRotation != 0)
        {
            biaoqian.RenderTransformOrigin = new RelativePoint(0.5, 0.5, RelativeUnit.Relative);
            biaoqian.RenderTransform = new RotateTransform(labelRotation);
        }
        ToolTip.SetTip(biaoqian, PinTip(pin, fenpei));
        Canvas.SetLeft(biaoqian, labelX);
        Canvas.SetTop(biaoqian, labelY);
        _huabu.Children.Add(biaoqian);
    }

    private Button cjyjan(Stm32OfficialPin pin, string text)
    {
        bool shifouXuanzhong = ReferenceEquals(_xuanzhongYinjiao, pin);
        bool yifenpeiXiang = _fenpeiJi.TryGetValue(pin.Name, out var fenpei) && !string.IsNullOrWhiteSpace(fenpei);
        var anniu = new Button
        {
            Content = text + (yifenpeiXiang ? $" → {fenpei}" : ""),
            HorizontalAlignment = HorizontalAlignment.Stretch,
            HorizontalContentAlignment = HorizontalAlignment.Left,
            Padding = new Thickness(8, 4),
            FontSize = 12,
            Background = shifouXuanzhong ? Ui.Accent : yifenpeiXiang ? Brush.Parse("#E3F4F1") : Ui.Panel,
            Foreground = shifouXuanzhong ? Brushes.White : Ui.Ink,
            BorderBrush = Ui.Edge,
            BorderThickness = new Thickness(1)
        };
        Avalonia.Automation.AutomationProperties.SetName(anniu, $"引脚 {pin.Name}，位置 {pin.Position}");
        djyj(anniu, pin);
        ToolTip.SetTip(anniu, PinTip(pin, fenpei));
        anniu.Click += (_, _) => _select(pin);
        return anniu;
    }

    private static bool IsPowerOrGround(Stm32OfficialPin pin)
    {
        if (pin.Type.Contains("POWER", StringComparison.OrdinalIgnoreCase)) return true;
        if (pin.Type.Contains("GROUND", StringComparison.OrdinalIgnoreCase)) return true;
        if (pin.Name.StartsWith("VDD", StringComparison.OrdinalIgnoreCase)) return true;
        if (pin.Name.StartsWith("VSS", StringComparison.OrdinalIgnoreCase)) return true;
        if (pin.Name.StartsWith("VDDA", StringComparison.OrdinalIgnoreCase)) return true;
        if (pin.Name.StartsWith("VSSA", StringComparison.OrdinalIgnoreCase)) return true;
        if (pin.Name.StartsWith("VBAT", StringComparison.OrdinalIgnoreCase)) return true;
        if (pin.Name.StartsWith("VREF", StringComparison.OrdinalIgnoreCase)) return true;
        return false;
    }
}

/// <summary>
/// Clock tree view built from the official clock graph. Nodes are arranged in dependency columns,
/// edges are drawn only for exact named sources, and values come from the current ioc snapshot.
/// </summary>
