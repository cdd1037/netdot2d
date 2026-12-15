namespace Godot;

public class MarginContainer : Container
{
    private int _left, _top, _right, _bottom;
    internal override Vector2 Intrinsic => Layout2D.MeasureLargestChild(this) + MarginSize;
    internal Vector2 MarginSize => new(MarginLeft + MarginRight, MarginTop + MarginBottom);
    public int MarginLeft { get => FindThemeConstant("margin_left") ?? _left; set { _left = value; InvalidateLayout(); } }
    public int MarginTop { get => FindThemeConstant("margin_top") ?? _top; set { _top = value; InvalidateLayout(); } }
    public int MarginRight { get => FindThemeConstant("margin_right") ?? _right; set { _right = value; InvalidateLayout(); } }
    public int MarginBottom { get => FindThemeConstant("margin_bottom") ?? _bottom; set { _bottom = value; InvalidateLayout(); } }
}
public class CenterContainer : Container
{
    private bool _useTopLeft;
    public bool UseTopLeft { get => _useTopLeft; set { if (_useTopLeft != value) { _useTopLeft = value; InvalidateLayout(); } } }
    internal override Vector2 Intrinsic => UseTopLeft ? default : Layout2D.MeasureLargestChild(this);
}
public class GridContainer : Container
{
    internal override Vector2 Intrinsic => Layout2D.MeasureGrid(this);
    private int _columns = 1;
    public int Columns { get => _columns; set { int n = Math.Clamp(value, 1, 1024); if (n != _columns) { _columns = n; InvalidateLayout(); } } }
    private int _hSeparation = 4, _vSeparation = 4;
    public int HSeparation { get => FindThemeConstant("h_separation") ?? _hSeparation; set { _hSeparation = value; InvalidateLayout(); } }
    public int VSeparation { get => FindThemeConstant("v_separation") ?? _vSeparation; set { _vSeparation = value; InvalidateLayout(); } }
}
