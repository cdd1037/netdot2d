namespace Godot;

public class TextureButton:BaseButton
{
    public enum StretchModeEnum { Scale,Tile,Keep,KeepCentered,KeepAspect,KeepAspectCentered,KeepAspectCovered }
    private Texture2D? _normal,_pressed,_hover;
    private bool _ignore;
    private Bitmap? _mask;
    public Bitmap? TextureClickMask {get=>_mask;set{_mask=value;InvalidateLayout();}}
    public Texture2D? TextureNormal {get=>_normal;set{if(_normal!=value){_normal=value;InvalidateLayout();}}}
    public Texture2D? TexturePressed {get=>_pressed;set{if(_pressed!=value){_pressed=value;InvalidateLayout();}}}
    public Texture2D? TextureHover {get=>_hover;set{if(_hover!=value){_hover=value;InvalidateLayout();}}}
    public Texture2D? TextureDisabled {get;set;}
    public Texture2D? TextureFocused {get;set;}
    public bool IgnoreTextureSize {get=>_ignore;set{if(_ignore!=value){_ignore=value;InvalidateLayout();}}}
    public StretchModeEnum StretchMode {get;set;}=StretchModeEnum.Keep;
    public bool FlipH {get;set;}
    public bool FlipV {get;set;}
    internal override Vector2 Intrinsic=>_ignore?default:(_normal??_pressed??_hover)?.GetSize()??MaskSize;
    private Vector2 MaskSize=>_mask?.GetSize() is {} mask?new(mask.X,mask.Y):default;
    public override bool _HasPoint(Vector2 point)
    {
        if(_mask is not {} bitmap)return base._HasPoint(point);
        var source=(_normal??_pressed??_hover??TextureDisabled??TextureFocused)?.GetSize()??MaskSize;
        if(source.X<=0||source.Y<=0)return false;
        Vector2 pos=default,extent=source,sourcePos=default,sourceSpan=source;
        switch(StretchMode)
        {
            case StretchModeEnum.Scale:extent=Size;break;
            case StretchModeEnum.KeepCentered:pos=(Size-source)/2;break;
            case StretchModeEnum.KeepAspect:
            case StretchModeEnum.KeepAspectCentered:
                extent=source*MathF.Min(Size.X/source.X,Size.Y/source.Y);
                if(StretchMode==StretchModeEnum.KeepAspectCentered)pos=(Size-extent)/2;break;
            case StretchModeEnum.KeepAspectCovered:
                extent=Size;
                float cover=MathF.Max(Size.X/source.X,Size.Y/source.Y);
                if(cover<=0)return false;
                sourceSpan=Size/cover;sourcePos=(source-sourceSpan)/2;break;
            case StretchModeEnum.Tile:extent=Size;break;
        }
        if(!new Rect2(pos,extent).HasPoint(point))return false;
        point-=pos;
        float x=StretchMode==StretchModeEnum.Tile?point.X%source.X:sourcePos.X+point.X/extent.X*sourceSpan.X;
        float y=StretchMode==StretchModeEnum.Tile?point.Y%source.Y:sourcePos.Y+point.Y/extent.Y*sourceSpan.Y;
        int px=(int)x,py=(int)y;
        if(FlipH)px=(int)source.X-1-px;
        if(FlipV)py=(int)source.Y-1-py;
        return bitmap.GetBit(px,py);
    }
    public Texture2D? TextureFor(string state)=>state switch
    {
        "disabled"=>TextureDisabled??TextureNormal,
        "pressed" or "hover_pressed"=>TexturePressed??TextureHover??TextureNormal,
        "hover"=>TextureHover??(IsPressed()?TexturePressed:null)??TextureNormal,
        _=>TextureNormal
    };
}
