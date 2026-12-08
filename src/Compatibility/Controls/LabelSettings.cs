namespace Godot;

public sealed class LabelSettings : GodotObject,IDisposable
{
    private Font? _font;
    private int _size=16;
    private float _spacing=3;
    private int _outline;
    [System.Diagnostics.CodeAnalysis.AllowNull]
    public Font Font {get=>_font!;set{if(_font!=value){_font=value;Control.InvalidateLayout();}}}
    public int FontSize {get=>_size;set{if(_size!=value){_size=value;Control.InvalidateLayout();}}}
    public float LineSpacing {get=>_spacing;set{if(_spacing!=value){_spacing=value;Control.InvalidateLayout();}}}
    public Color FontColor {get;set;}=Colors.White;
    public int OutlineSize {get=>_outline;set{if(_outline!=value){_outline=value;Control.InvalidateLayout();}}}
    public Color OutlineColor {get;set;}=Colors.White;
    public int ShadowSize {get;set;}=1;
    public Vector2 ShadowOffset {get;set;}=Vector2.One;
    public Color ShadowColor {get;set;}=Colors.Transparent;
    public LabelSettings Duplicate(bool subresources=false)=>new()
    {
        Font=Font,FontSize=FontSize,LineSpacing=LineSpacing,FontColor=FontColor,
        OutlineSize=OutlineSize,OutlineColor=OutlineColor,ShadowSize=ShadowSize,ShadowOffset=ShadowOffset,ShadowColor=ShadowColor
    };
    public void Dispose(){} // Managed state can outlive its caller while a Label still holds it.
}
