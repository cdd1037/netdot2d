namespace Godot;

public class TextureButton:BaseButton
{
    public enum StretchModeEnum { Scale,Tile,Keep,KeepCentered,KeepAspect,KeepAspectCentered,KeepAspectCovered }
    private Texture2D? _normal,_pressed,_hover;
    private bool _ignore;
    public Texture2D? TextureNormal {get=>_normal;set{if(_normal!=value){_normal=value;InvalidateLayout();}}}
    public Texture2D? TexturePressed {get=>_pressed;set{if(_pressed!=value){_pressed=value;InvalidateLayout();}}}
    public Texture2D? TextureHover {get=>_hover;set{if(_hover!=value){_hover=value;InvalidateLayout();}}}
    public Texture2D? TextureDisabled {get;set;}
    public Texture2D? TextureFocused {get;set;}
    public bool IgnoreTextureSize {get=>_ignore;set{if(_ignore!=value){_ignore=value;InvalidateLayout();}}}
    public StretchModeEnum StretchMode {get;set;}=StretchModeEnum.Keep;
    public bool FlipH {get;set;}
    public bool FlipV {get;set;}
    internal override Vector2 Intrinsic=>_ignore?default:(_normal??_pressed??_hover)?.GetSize()??default;
    public Texture2D? TextureFor(string state)=>state switch
    {
        "disabled"=>TextureDisabled??TextureNormal,
        "pressed" or "hover_pressed"=>TexturePressed??TextureHover??TextureNormal,
        "hover"=>TextureHover??(IsPressed()?TexturePressed:null)??TextureNormal,
        _=>TextureNormal
    };
}
