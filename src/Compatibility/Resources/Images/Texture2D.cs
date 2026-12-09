namespace Godot;

public class Texture2D(string asset,int width,int height,string resourcePath=""):Resource(resourcePath)
{
    public string Asset {get;}=asset;
    public Vector2 GetSize()=>new(GetWidth(),GetHeight());
    public virtual int GetWidth()=>width;
    public virtual int GetHeight()=>height;
    public virtual Image.Format GetFormat()=>Image.Format.Rgba8;
    public virtual Image? GetImage()=>null;
    public void Draw(Rid canvasItem,Vector2 position,Color? modulate=null,bool transpose=false)=>
        canvasItem.RequireCanvas().DrawTextureRect(this,new(position,GetSize()),false,modulate,transpose);
    public void DrawRectRegion(Rid canvasItem,Rect2 rect,Rect2 srcRect,Color? modulate=null,bool transpose=false,bool clipUv=true)
    {
        if(transpose)throw new NotSupportedException("transposed Texture2D.DrawRectRegion");
        if(rect.HasArea()&&srcRect.HasArea()&&GetWidth()>0&&GetHeight()>0)
            canvasItem.DrawRegion(this,rect,srcRect,modulate??Colors.White,clipUv);
    }
}
