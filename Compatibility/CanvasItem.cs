namespace Godot;

public readonly record struct Rect2(Vector2 Position,Vector2 Size)
{
    public Rect2(float x,float y,float width,float height):this(new(x,y),new(width,height)){}
    public Vector2 End=>Position+Size;
    public bool HasPoint(Vector2 point)=>point.X>=Position.X&&point.Y>=Position.Y&&point.X<End.X&&point.Y<End.Y;
    public bool HasArea()=>Size.X>0&&Size.Y>0;
}

public class CanvasItem:Node
{
    public readonly record struct Rectangle(Rect2 Rect,Color Color,bool Filled,float Width,Texture2D? Texture=null,Rect2? Source=null,bool FilterClip=false);
    private bool _dirty=true,_drawing;
    private List<Rectangle>? _rectangles;
    private int _z;
    public int ZIndex {get=>_z;set{if(_z==value)return;_z=value;Tree?.Changed();}}
    public enum TextureFilterEnum { ParentNode,Nearest,Linear,NearestWithMipmaps,LinearWithMipmaps,NearestWithMipmapsAnisotropic,LinearWithMipmapsAnisotropic }
    public TextureFilterEnum TextureFilter {get;set;}
    public bool UsesLinearTextureFilter()
    {
        for(CanvasItem? p=this;p is not null;p=p.Parent as CanvasItem)
            if(p.TextureFilter!=TextureFilterEnum.ParentNode)return p.TextureFilter is TextureFilterEnum.Linear or TextureFilterEnum.LinearWithMipmaps or TextureFilterEnum.LinearWithMipmapsAnisotropic;
        return false;
    }
    public Rect2 GetViewportRect()=>GetViewport()?.GetVisibleRect()??default;
    public Vector2 GetGlobalMousePosition()=> (this is Control||HasCanvasLayer()?Transform2D.Identity:Tree?.CanvasTransform??Transform2D.Identity)
        .AffineInverse()*(GetViewport()?.GetMousePosition()??default);
    public bool HasCanvasLayer()
    {
        for(var n=Parent;n is not null;n=n.Parent)
            if(n is CanvasLayer)return true;
        return false;
    }
    public virtual void _Draw(){}
    public void QueueRedraw()=>_dirty=true;
    public void DrawRect(Rect2 rect,Color color,bool filled=true,float width=-1,bool antialiased=false)
    {
        if(!_drawing)throw new InvalidOperationException("DrawRect is only available from _Draw");
        if(antialiased||!filled&&width< -1)throw new NotSupportedException("antialiased/custom-width outside the canvas profile");
        if(rect.HasArea())(_rectangles??=[]).Add(new(rect,color,filled,width<0?1:width));
    }
    public void DrawTexture(Texture2D texture,Vector2 position,Color? modulate=null)=>
        DrawTextureRect(texture,new Rect2(position,texture.GetSize()),false,modulate);
    public void DrawTextureRect(Texture2D texture,Rect2 rect,bool tile,Color? modulate=null,bool transpose=false)
    {
        if(!_drawing)throw new InvalidOperationException("DrawTextureRect is only available from _Draw");
        if(tile||transpose)throw new NotSupportedException("tiled or transposed DrawTextureRect");
        RecordTexture(texture,rect,null,modulate,false);
    }
    public void DrawTextureRectRegion(Texture2D texture,Rect2 rect,Rect2 srcRect,Color? modulate=null,bool transpose=false,bool clipUv=true)
    {
        if(!_drawing)throw new InvalidOperationException("DrawTextureRectRegion is only available from _Draw");
        if(transpose)throw new NotSupportedException("transposed DrawTextureRectRegion");
        RecordTexture(texture,rect,srcRect,modulate,clipUv);
    }
    private void RecordTexture(Texture2D texture,Rect2 rect,Rect2? source,Color? modulate,bool clip)
    {
        // Late atlases only become visible when the owning canvas does another _Draw.
        if(TextureRegions.Resolve(texture,rect,source,clip,out var image,out var dest,out var region,out bool filterClip))
            (_rectangles??=[]).Add(new(dest,modulate??Colors.White,true,0,image,region,filterClip));
    }
    public IReadOnlyList<Rectangle> DrawList()
    {
        if(!_dirty)return (IReadOnlyList<Rectangle>?)_rectangles??Array.Empty<Rectangle>();
        _dirty=false;_rectangles?.Clear();_drawing=true;
        try{_Draw();}finally{_drawing=false;}
        return (IReadOnlyList<Rectangle>?)_rectangles??Array.Empty<Rectangle>();
    }
}
