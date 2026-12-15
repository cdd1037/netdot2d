namespace Godot;

public class ColorRect : Control { public Color Color { get; set; } = Colors.White; }
public class Panel : Control
{
    public Color Background { get; set; } = new(.18f, .18f, .18f);
    internal virtual StyleBox? PanelStyle => FindStyleBox("panel");
}
public class TextureRect : Control
{
    public enum ExpandModeEnum { KeepSize, IgnoreSize, FitWidth, FitWidthProportional, FitHeight, FitHeightProportional }
    public enum StretchModeEnum { Scale, Tile, Keep, KeepCentered, KeepAspect, KeepAspectCentered, KeepAspectCovered }
    private Texture2D? _texture;
    public Texture2D? Texture { get => _texture; set { if (_texture != value) { _texture = value; InvalidateLayout(); } } }
    private ExpandModeEnum _expand;
    public ExpandModeEnum ExpandMode { get => _expand; set { if (_expand != value) { _expand = value; InvalidateLayout(); } } }
    public StretchModeEnum StretchMode { get; set; }
    public bool FlipH { get; set; }
    public bool FlipV { get; set; }
    internal override Vector2 Intrinsic => ExpandMode == ExpandModeEnum.KeepSize && Texture is { } t ? new(t.GetWidth(), t.GetHeight()) : default;
}
