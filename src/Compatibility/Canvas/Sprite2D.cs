namespace Godot;

public class Sprite2D : Node2D
{
    public Texture2D? Texture {get;set;}
    public bool Centered {get;set;}=true;
    public Vector2 Offset {get;set;}
    private int _horizontal=1,_vertical=1,_frame;
    public int Hframes {get=>_horizontal;set{_horizontal=Math.Clamp(value,1,1024);_frame=Math.Min(_frame,_horizontal*_vertical-1);}}
    public int Vframes {get=>_vertical;set{_vertical=Math.Clamp(value,1,1024);_frame=Math.Min(_frame,_horizontal*_vertical-1);}}
    public int Frame {get=>_frame;set=>_frame=Math.Clamp(value,0,_horizontal*_vertical-1);}
    public Rect2? GetFrameRegion()
    {
        if(Texture is not {} asset||_horizontal==1&&_vertical==1)return null;
        var size=asset.GetSize()/new Vector2(_horizontal,_vertical);
        return new(new Vector2(_frame%_horizontal,_frame/_horizontal)*size,size);
    }
}
