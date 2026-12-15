namespace Godot;

public class Slider : Range
{
    public bool Vertical { get; }

    public Slider(bool vertical)
    {
        Vertical = vertical;
        FocusMode = FocusModeEnum.All;
        if (vertical) HorizontalFlags = 0;
        else VerticalFlags = 0;
    }

    public Slider() : this(false) { }

    public bool Editable { get; set; } = true;
    public bool Scrollable { get; set; } = true;
    public enum TickPosition { BottomRight, TopLeft, Both, Center }
    public TickPosition TicksPosition { get; set; }
    public int TickCount { get; set; }
    public bool TicksOnBorders { get; set; }
    private bool _centerGrabber;
    public bool CenterGrabber { get => FindThemeConstant("center_grabber") is { } center ? center != 0 : _centerGrabber; set => _centerGrabber = value; }
    public float GrabberSpan
    {
        get;
        set
        {
            if (value == field || !float.IsFinite(value) || value < 0) return;
            field = value;
            InvalidateLayout();
            QueueRedraw();
        }
    } = 16;
    internal static Vector2 TrackMinimum(StyleBox? track) => track?.GetMinimumSize() ?? new Vector2(8, 8);
    internal (float Start, float Travel) GrabberTravel(float length, float grabber)
    {
        float inset = CenterGrabber ? 0 : grabber / 2;
        return (inset, Math.Max(0, length - inset * 2));
    }

    internal bool GrabberHighlighted => Editable && (IsHovered() || HasVisibleFocus());
    internal Texture2D? GrabberIcon(bool highlighted) => FindThemeIcon(!Editable ? "grabber_disabled" :
        highlighted ? "grabber_highlight" : "grabber") ?? FindThemeIcon("grabber");
    internal Vector2 GrabberSize(Texture2D? icon) => icon is not null ?
        FitThemeIcon(icon, GetThemeConstant("grabber_max_size")) :
        new(GrabberSpan, GrabberSpan);
    internal float GrabberAxis(Texture2D? icon)
    {
        var size = GrabberSize(icon);
        return Vertical ? size.Y : size.X;
    }
    internal static Vector2 FitThemeIcon(Texture2D icon, int max)
    {
        var size = icon.GetSize();
        float extent = MathF.Max(size.X, size.Y);
        if (max > 0 && extent > max) size *= max / extent;
        return new(MathF.Round(size.X, MidpointRounding.AwayFromZero), MathF.Round(size.Y, MidpointRounding.AwayFromZero));
    }
    internal override Vector2 Intrinsic
    {
        get
        {
            var track = TrackMinimum(FindStyleBox("slider"));
            var grab = GrabberSize(FindThemeIcon("grabber"));
            return Vertical ? new(MathF.Max(track.X, grab.X), track.Y) : new(track.X, MathF.Max(track.Y, grab.Y));
        }
    }
    public event Action? DragStarted;
    public event Action<bool>? DragEnded;
    private double _startRatio, _dragRatio;
    private float _pressAt;
    private float Span => Vertical ? Size.Y : Size.X;
    private float _travel;
    private float Pointer(float x, float y)
    {
        var point = CanvasToLocal(new(x, y));
        return Vertical ? point.Y : point.X;
    }
    public void BeginDrag(float x, float y)
    {
        _startRatio = Ratio; _pressAt = Pointer(x, y); DragStarted?.Invoke();
        var (start, travel) = GrabberTravel(Span, GrabberAxis(GrabberIcon(GrabberHighlighted)));
        _travel = Math.Max(1, travel);
        double position = (_pressAt - start) / _travel;
        double before = Value;
        Ratio = Vertical ? 1 - position : position; _dragRatio = Ratio;
        if (before == Value) NotifyValueChanged();
    }
    public void MoveDrag(float x, float y) => Ratio = _dragRatio + (Pointer(x, y) - _pressAt) / _travel * (Vertical ? -1 : 1);
    public void EndDrag() => DragEnded?.Invoke(Math.Abs(_startRatio - Ratio) > 1e-6);
}
public class HSlider() : Slider(false);
public class VSlider() : Slider(true);
